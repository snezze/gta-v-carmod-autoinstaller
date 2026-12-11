using System.Text;
using System.Text.RegularExpressions;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace Installer;

public static partial class Packages
{
    public static readonly string[] ArchiveExtensions = { ".zip", ".rar", ".7z", ".001", ".gz" };

    public static bool IsArchive(string path) =>
        ArchiveExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Extracts an archive into the given (empty) directory. Returns the number of files.</summary>
    public static int ExtractArchive(string archivePath, string destDir)
    {
        Directory.CreateDirectory(destDir);
        int count = 0;

        using var archive = ArchiveFactory.OpenArchive(new FileInfo(archivePath));
        foreach (var entry in archive.Entries)
        {
            if (entry.IsDirectory) continue;

            var key = (entry.Key ?? "").Replace('\\', '/');
            if (key.Length == 0) continue;

            // path traversal guard
            var parts = key.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Any(p => p == "..") || Path.IsPathRooted(key)) continue;

            var target = Path.Combine(destDir, Path.Combine(parts));
            var targetDir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(targetDir)) Directory.CreateDirectory(targetDir);

            using (var input = entry.OpenEntryStream())
            using (var output = File.Create(target))
                input.CopyTo(output);

            count++;
            if (count % 25 == 0) Console.Write($"\r       extracted {count} files...   ");
        }

        if (count >= 25) Console.WriteLine();
        return count;
    }

    /// <summary>Finds dlc.rpf files in a directory tree.</summary>
    public static List<string> FindDlcRpfs(string rootDir)
    {
        var found = new List<string>();
        foreach (var f in Directory.EnumerateFiles(rootDir, "*.rpf", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(f).ToLowerInvariant();
            if (name == "dlc.rpf")
                found.Add(f);
        }
        return found.OrderBy(f => f.Length).ToList();
    }

    public sealed record DlcInfo(
        string Path,
        string Name,
        bool IsAddOn,
        string Reason,
        List<string> Models,
        long Size);

    /// <summary>Opens dlc.rpf and checks whether it is an add-on (has vehicles.meta).</summary>
    public static DlcInfo Inspect(string rpfPath)
    {
        long size = new FileInfo(rpfPath).Length;
        string name = Directory.GetParent(rpfPath)?.Name ?? Path.GetFileNameWithoutExtension(rpfPath);

        try
        {
            var rpf = Rpf.Open(rpfPath);
            var vehiclesMetas = Rpf.FindAllEntries(rpf, "vehicles.meta");

            if (vehiclesMetas.Count == 0)
            {
                bool hasContent = Rpf.FindEntry(rpf, "content.xml") != null;
                string reason = hasContent
                    ? "no vehicles.meta - this is a replace pack, not an add-on"
                    : "no vehicles.meta and no content.xml - this is not an add-on DLC";
                return new DlcInfo(rpfPath, name, false, reason, new List<string>(), size);
            }

            var models = new List<string>();
            foreach (var meta in vehiclesMetas)
            {
                try
                {
                    var data = Rpf.Extract(rpf, meta);
                    models.AddRange(ReadModelNames(data));
                }
                catch { /* a single unreadable file must not block the install */ }
            }

            return new DlcInfo(rpfPath, name, true, "", models.Distinct().ToList(), size);
        }
        catch (Exception ex)
        {
            return new DlcInfo(rpfPath, name, false, "cannot open the RPF file: " + ex.Message, new List<string>(), size);
        }
    }

    private static IEnumerable<string> ReadModelNames(byte[] metaBytes)
    {
        // vehicles.meta in add-ons is usually plain XML; binary meta (RSC) cannot be parsed here
        bool looksXml = metaBytes.Length > 1 && metaBytes[0] == '<';
        if (!looksXml) yield break;

        string xml = Encoding.UTF8.GetString(metaBytes);
        foreach (Match m in ModelNameRegex().Matches(xml))
            yield return m.Groups[1].Value.Trim();
    }

    [GeneratedRegex(@"<modelName>\s*([^<]+?)\s*</modelName>", RegexOptions.IgnoreCase)]
    private static partial Regex ModelNameRegex();

    /// <summary>Folder name for dlclist: lowercase, letters/digits/underscore only.</summary>
    public static string SanitizeName(string raw)
    {
        var sb = new StringBuilder();
        foreach (var ch in raw.Trim().ToLowerInvariant())
            sb.Append(char.IsAsciiLetterOrDigit(ch) ? ch : '_');

        string s = sb.ToString();
        while (s.Contains("__")) s = s.Replace("__", "_");
        s = s.Trim('_');

        if (s.Length == 0) s = "addon";
        if (s.Length > 40) s = s[..40].TrimEnd('_');

        if (s is "add_on" or "addon" or "dlc" or "mods" or "install" or "installer")
            return ""; // too generic - the caller falls back to the archive name

        return s;
    }
}
