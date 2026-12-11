using CodeWalker.GameFiles;

namespace Installer;

/// <summary>
/// Thin wrapper over CodeWalker.Core for reading and editing RPF archives.
/// </summary>
public static class Rpf
{
    /// <summary>Opens an RPF and scans its structure. Throws on failure.</summary>
    public static RpfFile Open(string path)
    {
        var rpf = new RpfFile(path, Path.GetFileName(path));
        rpf.ScanStructure(_ => { }, e => throw new IOException("RPF scan error: " + e));
        return rpf;
    }

    public static RpfFileEntry? FindEntry(RpfFile rpf, string fileName)
        => FindEntry(rpf.Root, fileName);

    private static RpfFileEntry? FindEntry(RpfDirectoryEntry dir, string fileName)
    {
        foreach (var f in dir.Files)
            if (f.NameLower == fileName)
                return f;
        foreach (var sub in dir.Directories)
        {
            var r = FindEntry(sub, fileName);
            if (r != null) return r;
        }
        return null;
    }

    public static List<RpfFileEntry> FindAllEntries(RpfFile rpf, string fileName)
    {
        var result = new List<RpfFileEntry>();
        void Find(RpfDirectoryEntry dir)
        {
            foreach (var f in dir.Files)
                if (f.NameLower == fileName)
                    result.Add(f);
            foreach (var sub in dir.Directories)
                Find(sub);
        }
        Find(rpf.Root);
        return result;
    }

    /// <summary>Extracts an entry as plain bytes (binary entries are decrypted and decompressed).</summary>
    public static byte[] Extract(RpfFile rpf, RpfFileEntry entry)
    {
        var data = rpf.ExtractFile(entry) ?? throw new IOException($"Could not extract {entry.Name} from {rpf.FilePath}");
        // resource entries keep the 16-byte RSC7 header - strip it to get the raw file content
        if (entry is RpfResourceFileEntry && data.Length >= 16)
            return data[16..];
        return data;
    }

    /// <summary>
    /// Writes data into the RPF (e.g. "common/data/dlclist.xml"),
    /// creating directories as needed and overwriting an existing file.
    /// CodeWalker persists the change to disk immediately.
    /// </summary>
    public static RpfFileEntry WriteFile(RpfFile rpf, string pathInRpf, byte[] data)
    {
        var parts = pathInRpf.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var dir = rpf.Root;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            var existing = dir.Directories.FirstOrDefault(d => d.NameLower == parts[i].ToLowerInvariant());
            if (existing == null)
                existing = RpfFile.CreateDirectory(dir, parts[i]);
            dir = existing;
        }

        return RpfFile.CreateFile(dir, parts[^1], data);
    }
}
