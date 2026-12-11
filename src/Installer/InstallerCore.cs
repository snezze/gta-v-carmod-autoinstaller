using System.Text;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace Installer;

public static class InstallerCore
{
    private const string DlclistPath = "common/data/dlclist.xml";
    private const string DlclistPrefix = "dlcpacks:/";

    // ---------------------------------------------------------------- INSTALL

    public static int Install(string[] inputs, bool force, bool assumeYes)
    {
        if (!PrepareGame()) return 1;

        var tempDirs = new List<string>();
        try
        {
            // 1. collect every dlc.rpf from the given packages
            var rpfPaths = new List<(string Path, string Source)>();
            foreach (var input in inputs)
            {
                var found = CollectRpfs(input, tempDirs);
                foreach (var f in found) rpfPaths.Add((f, Path.GetFileName(input)));
            }

            if (rpfPaths.Count == 0)
            {
                Ui.Err("No dlc.rpf found in the given package(s).");
                return 1;
            }

            // 2. classify
            Ui.Title("Package analysis");
            var accepted = new List<Packages.DlcInfo>();
            var rejected = new List<Packages.DlcInfo>();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (path, source) in rpfPaths)
            {
                var info = Packages.Inspect(path);
                string name = Packages.SanitizeName(info.Name);
                if (name.Length == 0)
                    name = Packages.SanitizeName(Path.GetFileNameWithoutExtension(source));
                if (name.Length == 0)
                    name = "addon_" + Math.Abs(path.GetHashCode() % 10000);

                // avoid name collisions inside one batch
                string unique = name;
                int n = 2;
                while (usedNames.Contains(unique)) unique = name + "_" + n++;
                usedNames.Add(unique);

                info = info with { Name = unique };

                if (!info.IsAddOn)
                {
                    rejected.Add(info);
                    Ui.Warn($"Rejected: {Path.GetFileName(info.Path)} - {info.Reason}");
                    continue;
                }

                accepted.Add(info);
                string models = info.Models.Count > 0 ? string.Join(", ", info.Models.Take(6)) : "?";
                if (info.Models.Count > 6) models += $" (+{info.Models.Count - 6})";
                Ui.Ok($"Add-on: {info.Name}  [{Ui.Human(info.Size)}]  models: {models}");
            }

            if (rejected.Count > 0)
                Ui.Info("Replace-type mods cannot be installed as an add-on - skipping them.");

            if (accepted.Count == 0)
            {
                Ui.Err("No add-on packages to install.");
                return 1;
            }

            // 3. plan
            Ui.Title("Install plan");
            foreach (var a in accepted)
            {
                string target = Path.Combine(Paths.DlcPacksDir, a.Name, "dlc.rpf");
                string state = File.Exists(target) ? (force ? "will overwrite" : "already exists - skipping copy") : "new";
                Ui.Line($"{a.Name} -> dlcpacks\\{a.Name}\\dlc.rpf   ({state})");
            }
            Ui.Line("dlclist.xml: will add entries for new packages");

            if (!assumeYes && !Ui.Confirm("Continue?", true))
            {
                Ui.Info("Cancelled.");
                return 1;
            }

            // 4. copy files
            Ui.Title("Copying");
            var installed = new List<Packages.DlcInfo>();
            foreach (var a in accepted)
            {
                string targetDir = Path.Combine(Paths.DlcPacksDir, a.Name);
                string target = Path.Combine(targetDir, "dlc.rpf");

                if (File.Exists(target) && !force)
                {
                    Ui.Warn($"{a.Name}: dlc.rpf already exists in mods - skipping copy (use --force to overwrite).");
                    // the file is there, so make sure the dlclist entry exists anyway
                    installed.Add(a with { Path = target });
                    continue;
                }

                try
                {
                    Directory.CreateDirectory(targetDir);
                    CopyWithProgress(a.Path, target);
                    Ui.Ok($"{a.Name}: copied ({Ui.Human(new FileInfo(target).Length)}).");
                    installed.Add(a with { Path = target });
                }
                catch (Exception ex)
                {
                    Ui.Err($"{a.Name}: copy failed - {ex.Message}");
                }
            }

            if (installed.Count == 0)
            {
                Ui.Warn("Nothing was copied - dlclist.xml is left unchanged.");
                return 1;
            }

            // 5. dlclist.xml
            Ui.Title("Updating dlclist.xml");
            var names = installed.Select(i => i.Name).ToList();
            if (!UpdateDlclist(names, out int added, out string dlcError))
            {
                Ui.Err("Could not update dlclist.xml: " + dlcError);
                Ui.Line("The dlc.rpf files were copied, but the game will not load them without a dlclist entry.");
                return 1;
            }

            Ui.Ok(added > 0
                ? $"Added {added} entr{(added == 1 ? "y" : "ies")} to common\\data\\dlclist.xml in mods\\update\\update.rpf."
                : "Entries already existed - dlclist.xml unchanged.");

            // 6. verification
            Ui.Title("Verification");
            bool ok = Verify(names, installed);

            // 7. done
            Ui.Title("Done");
            if (ok)
                Ui.Ok("Install finished. Start the game and open AddonSpawner (default ikt / F5).");
            else
                Ui.Warn("Install completed, but verification reported problems - see the messages above.");

            Ui.Blank();
            Ui.Warn("With many add-ons (dozens of cars) GTA may crash on startup.");
            Ui.Line("You then need a custom gameconfig.xml (higher limits) and Packfile Limit Adjuster.");

            return ok ? 0 : 2;
        }
        finally
        {
            foreach (var d in tempDirs)
            {
                try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
            }
        }
    }

    private static List<string> CollectRpfs(string input, List<string> tempDirs)
    {
        var result = new List<string>();

        if (!File.Exists(input) && !Directory.Exists(input))
        {
            Ui.Err("Not found: " + input);
            return result;
        }

        if (Directory.Exists(input))
        {
            result.AddRange(Packages.FindDlcRpfs(input));
            if (result.Count == 0) Ui.Warn("No dlc.rpf in this folder: " + input);
            return result;
        }

        string ext = Path.GetExtension(input).ToLowerInvariant();

        if (ext == ".rpf")
        {
            result.Add(input);
            return result;
        }

        if (ext == ".oiv")
        {
            Ui.Warn($"{Path.GetFileName(input)}: .oiv packages are not supported - use a zip/rar/7z or a dlc.rpf.");
            return result;
        }

        if (!Packages.IsArchive(input))
        {
            Ui.Warn($"{Path.GetFileName(input)}: unsupported format (supported: zip, rar, 7z, dlc.rpf).");
            return result;
        }

        string temp = Path.Combine(Path.GetTempPath(), "gta-addon-" + Guid.NewGuid().ToString("N")[..8]);
        tempDirs.Add(temp);

        try
        {
            Ui.Step($"Extracting {Path.GetFileName(input)}...");
            int count = Packages.ExtractArchive(input, temp);
            Ui.Ok($"Extracted {count} files.");
        }
        catch (Exception ex)
        {
            Ui.Err($"Could not extract {Path.GetFileName(input)}: {ex.Message}");
            return result;
        }

        result.AddRange(Packages.FindDlcRpfs(temp));
        if (result.Count == 0)
            Ui.Warn($"{Path.GetFileName(input)}: the archive contains no dlc.rpf.");
        else if (result.Count > 1)
            Ui.Info($"{Path.GetFileName(input)}: found {result.Count} dlc.rpf files.");

        return result;
    }

    private static void CopyWithProgress(string src, string dst)
    {
        const int bufSize = 4 * 1024 * 1024;
        using var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, bufSize);
        using var output = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None, bufSize);
        var buffer = new byte[bufSize];
        long total = input.Length, done = 0;
        int lastPercent = -1;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            output.Write(buffer, 0, read);
            done += read;
            int percent = (int)(done * 100 / Math.Max(total, 1));
            if (percent != lastPercent)
            {
                lastPercent = percent;
                Console.Write($"\r       {Path.GetFileName(dst)}... {percent,3}%  ({Ui.Human(done)} / {Ui.Human(total)})   ");
            }
        }
        Console.WriteLine();
    }

    // ------------------------------------------------------------- DLCLIST

    /// <summary>
    /// A modified archive must be in the OPEN format - only then CodeWalker can write
    /// the table of contents without the NG encryption tables.
    /// </summary>
    private static bool EnsureOpenEncryption(RpfFile rpf, out string error)
    {
        error = "";
        if (rpf.Encryption == RpfEncryption.OPEN) return true;

        try
        {
            Ui.Step($"Converting {Path.GetFileName(rpf.FilePath)} to the OPEN format (needed for writing)...");
            // confirm => true: convert without asking
            if (!RpfFile.EnsureValidEncryption(rpf, _ => true))
            {
                error = "the conversion to OPEN was rejected";
                return false;
            }
            Ui.Ok($"OPEN format written ({Path.GetFileName(rpf.FilePath)}).");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool UpdateDlclist(List<string> names, out int added, out string error)
    {
        added = 0;
        error = "";
        try
        {
            var rpf = Rpf.Open(Paths.ModsUpdateRpf);
            var entry = Rpf.FindEntry(rpf, "dlclist.xml");
            if (entry == null)
            {
                error = @"mods\update\update.rpf has no common\data\dlclist.xml";
                return false;
            }

            if (!EnsureOpenEncryption(rpf, out error))
                return false;

            var raw = Rpf.Extract(rpf, entry);
            string text = DecodeText(raw, out bool bom, out bool crlf);
            var existing = ParseItems(text);

            string updated = text;
            foreach (var name in names)
            {
                string normalized = NormalizeItem(name);
                if (existing.Contains(normalized, StringComparer.OrdinalIgnoreCase)) continue;

                updated = InsertItem(updated, name, crlf);
                existing.Add(normalized);
                added++;
            }

            if (added == 0) return true;

            var bytes = EncodeText(updated, bom);
            Rpf.WriteFile(rpf, DlclistPath, bytes);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string NormalizeItem(string name)
    {
        string n = name.Trim().ToLowerInvariant();
        return DlclistPrefix + n.Trim('/') + "/";
    }

    private static string DecodeText(byte[] bytes, out bool bom, out bool crlf)
    {
        bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        int offset = bom ? 3 : 0;
        string text = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
        crlf = text.Contains("\r\n");
        return text;
    }

    private static byte[] EncodeText(string text, bool bom)
    {
        var body = Encoding.UTF8.GetBytes(text);
        if (!bom) return body;
        var result = new byte[body.Length + 3];
        result[0] = 0xEF; result[1] = 0xBB; result[2] = 0xBF;
        body.CopyTo(result, 3);
        return result;
    }

    /// <summary>Returns normalized dlcpacks:/X/ entries (platform:/... entries are ignored).</summary>
    private static List<string> ParseItems(string text) =>
        Regex.Matches(text, @"<Item>\s*([^<]+?)\s*</Item>", RegexOptions.IgnoreCase)
            .Select(m => m.Groups[1].Value.Trim())
            .Where(v => v.StartsWith(DlclistPrefix, StringComparison.OrdinalIgnoreCase))
            .Select(v => DlclistPrefix + v[DlclistPrefix.Length..].Trim('/') + "/")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string InsertItem(string text, string name, bool crlf)
    {
        string nl = crlf ? "\r\n" : "\n";
        string item = $"<Item>{DlclistPrefix}{name}/</Item>";

        // take the indentation from the last existing <Item>
        string indent = "";
        var lastItem = text.LastIndexOf("<Item>", StringComparison.OrdinalIgnoreCase);
        if (lastItem >= 0)
        {
            int lineStart = text.LastIndexOf('\n', Math.Max(lastItem - 1, 0)) + 1;
            indent = text[lineStart..lastItem];
            if (indent.Any(c => !char.IsWhiteSpace(c))) indent = "";
        }

        int close = text.LastIndexOf("</paths>", StringComparison.OrdinalIgnoreCase);
        if (close < 0)
            return text + nl + item + nl;

        int closeLineStart = text.LastIndexOf('\n', Math.Max(close - 1, 0)) + 1;
        bool closeOnOwnLine = text[closeLineStart..close].All(char.IsWhiteSpace);
        if (closeOnOwnLine)
            return text[..closeLineStart] + indent + item + nl + text[closeLineStart..];

        return text[..close] + nl + item + nl + text[close..];
    }

    private static string RemoveItem(string text, string name)
    {
        string normalized = NormalizeItem(name);
        var lines = text.Split('\n').ToList();
        lines.RemoveAll(l =>
        {
            var m = Regex.Match(l, @"<Item>\s*([^<]+?)\s*</Item>", RegexOptions.IgnoreCase);
            return m.Success && NormalizeItem(m.Groups[1].Value.Replace(DlclistPrefix, "").Trim('/')) == normalized;
        });
        return string.Join('\n', lines);
    }

    // ------------------------------------------------------------ VERIFY

    private static bool Verify(List<string> names, List<Packages.DlcInfo> installed)
    {
        bool ok = true;

        // a) reopen update.rpf and check the entries
        try
        {
            var rpf = Rpf.Open(Paths.ModsUpdateRpf);
            var entry = Rpf.FindEntry(rpf, "dlclist.xml");
            if (entry == null)
            {
                Ui.Err(@"After the write there is no common\data\dlclist.xml in update.rpf!");
                return false;
            }

            string text = Encoding.UTF8.GetString(Rpf.Extract(rpf, entry));
            var items = ParseItems(text);
            foreach (var name in names)
            {
                if (items.Contains(NormalizeItem(name), StringComparer.OrdinalIgnoreCase))
                    Ui.Ok($"dlclist.xml contains: {DlclistPrefix}{name}/");
                else
                {
                    Ui.Err($"dlclist.xml does NOT contain an entry for: {name}");
                    ok = false;
                }
            }
        }
        catch (Exception ex)
        {
            Ui.Err("Could not reopen update.rpf: " + ex.Message);
            return false;
        }

        // b) reopen every dlc.rpf and read the model names
        foreach (var d in installed)
        {
            if (!File.Exists(d.Path))
            {
                Ui.Err($"{d.Name}: missing file {d.Path}");
                ok = false;
                continue;
            }

            var again = Packages.Inspect(d.Path);
            if (!again.IsAddOn)
            {
                Ui.Err($"{d.Name}: the file does not look like an add-on ({again.Reason})");
                ok = false;
            }
            else if (again.Models.Count == 0)
            {
                Ui.Warn($"{d.Name}: could not read modelName from vehicles.meta.");
            }
            else
            {
                Ui.Ok($"{d.Name}: modelName -> {string.Join(", ", again.Models)}");
            }
        }

        return ok;
    }

    // -------------------------------------------------------------- LIST

    public static int List()
    {
        if (!PrepareGame(requireComponents: false)) return 1;

        if (!File.Exists(Paths.ModsUpdateRpf))
        {
            Ui.Err(@"No mods\update\update.rpf - run an install first (it creates the mods folder).");
            return 1;
        }

        List<string> itemNames;
        try
        {
            var rpf = Rpf.Open(Paths.ModsUpdateRpf);
            var entry = Rpf.FindEntry(rpf, "dlclist.xml")
                        ?? throw new IOException("no dlclist.xml");
            itemNames = ParseItems(Encoding.UTF8.GetString(Rpf.Extract(rpf, entry)));
        }
        catch (Exception ex)
        {
            Ui.Err("Could not read dlclist.xml: " + ex.Message);
            return 1;
        }

        Ui.Title("Installed add-ons (mods\\update\\x64\\dlcpacks)");

        var foldersOnDisk = Directory.Exists(Paths.DlcPacksDir)
            ? Directory.GetDirectories(Paths.DlcPacksDir).Select(Path.GetFileName).Where(x => x != null).Cast<string>().ToList()
            : new List<string>();

        int shown = 0;
        foreach (var item in itemNames)
        {
            string name = item[DlclistPrefix.Length..].Trim('/');
            string file = Path.Combine(Paths.DlcPacksDir, name, "dlc.rpf");

            if (!File.Exists(file))
            {
                Ui.Line($"{name,-28} - dlclist entry, but no file (vanilla or leftover)");
                continue;
            }

            var info = Packages.Inspect(file);
            string models = info.Models.Count > 0 ? string.Join(", ", info.Models.Take(5)) : "(meta unreadable)";
            if (info.Models.Count > 5) models += $" (+{info.Models.Count - 5})";
            Ui.Ok($"{name,-28} {Ui.Human(info.Size),9}  {models}");
            shown++;
        }

        var orphans = foldersOnDisk
            .Where(f => !itemNames.Contains(NormalizeItem(f), StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (orphans.Count > 0)
        {
            Ui.Blank();
            Ui.Warn("Folders without a dlclist entry (the game will not load them):");
            foreach (var o in orphans) Ui.Line(o);
        }

        Ui.Blank();
        Ui.Info($"Add-ons installed through mods: {shown}");
        return 0;
    }

    // ---------------------------------------------------------- UNINSTALL

    public static int Uninstall(string? name, bool all, bool assumeYes)
    {
        if (!PrepareGame(requireComponents: false)) return 1;

        if (!File.Exists(Paths.ModsUpdateRpf))
        {
            Ui.Err(@"No mods\update\update.rpf - nothing to uninstall.");
            return 1;
        }

        var targets = new List<string>();

        if (all)
        {
            if (!Directory.Exists(Paths.DlcPacksDir))
            {
                Ui.Info("The dlcpacks folder is empty - nothing to remove.");
                return 0;
            }
            targets.AddRange(Directory.GetDirectories(Paths.DlcPacksDir).Select(d => Path.GetFileName(d)!));
        }
        else
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                Ui.Err("Provide the add-on name to remove (or --all).");
                return 1;
            }
            targets.Add(Packages.SanitizeName(name!) is { Length: > 0 } s ? s : name!);
        }

        targets = targets.Where(t => Directory.Exists(Path.Combine(Paths.DlcPacksDir, t))).ToList();

        if (targets.Count == 0)
        {
            Ui.Err("No such add-on in mods\\update\\x64\\dlcpacks.");
            return 1;
        }

        Ui.Title("To be removed");
        foreach (var t in targets) Ui.Line(t);

        if (!assumeYes && !Ui.Confirm("Remove the files and the dlclist entries?", false))
        {
            Ui.Info("Cancelled.");
            return 1;
        }

        // 1. remove the dlclist entries
        try
        {
            var rpf = Rpf.Open(Paths.ModsUpdateRpf);
            var entry = Rpf.FindEntry(rpf, "dlclist.xml");
            if (entry != null)
            {
                if (!EnsureOpenEncryption(rpf, out string encError))
                {
                    Ui.Err("Could not change dlclist.xml: " + encError);
                    Ui.Line("Not deleting any files, so the game is not left in an inconsistent state.");
                    return 1;
                }
                var raw = Rpf.Extract(rpf, entry);
                string text = DecodeText(raw, out bool bom, out _);
                string updated = text;
                foreach (var t in targets) updated = RemoveItem(updated, t);

                if (updated != text)
                {
                    Rpf.WriteFile(rpf, DlclistPath, EncodeText(updated, bom));
                    Ui.Ok("Removed the entries from dlclist.xml.");
                }
                else Ui.Info("dlclist.xml had no entries for these packages.");
            }
        }
        catch (Exception ex)
        {
            Ui.Err("Could not change dlclist.xml: " + ex.Message);
            Ui.Line("Not deleting any files, so the game is not left in an inconsistent state.");
            return 1;
        }

        // 2. delete the folders
        foreach (var t in targets)
        {
            string dir = Path.Combine(Paths.DlcPacksDir, t);
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                    Ui.Ok($"Removed folder {t}.");
                }
            }
            catch (Exception ex)
            {
                Ui.Err($"Could not remove folder {t}: {ex.Message}");
            }
        }

        Ui.Blank();
        Ui.Ok("Uninstalled. Restart the game to see the change.");
        return 0;
    }

    // ------------------------------------------------------------ COMMON

    private static bool PrepareGame(bool requireComponents = true)
    {
        Ui.Title("Environment check");
        Ui.Info("Game folder: " + Paths.GameDir);

        if (!Game.GameFolderLooksValid(Paths.GameDir))
        {
            Ui.Err(@"This folder has no GTA5.exe / PlayGTAV.exe.");
            Ui.Line(@"Set the correct path: GTA-Addon-Installer.exe --game ""D:\...\Grand Theft Auto V""");
            return false;
        }

        var running = Game.RunningGameProcesses();
        if (running.Count > 0)
        {
            Ui.Err("The game is running (" + string.Join(", ", running) + "). Close GTA V and try again.");
            return false;
        }

        if (!Keys.EnsureLoaded())
        {
            Ui.Warn(@"Could not read keys from GTA5.exe. If mods\update\update.rpf is encrypted (NG/AES), reading and writing will fail.");
            Ui.Line("Continuing - OPEN-format archives work without keys.");
        }

        var check = Game.CheckComponents(verbose: true);
        Game.PrintCheckResult(check);

        if (requireComponents && check.Problems.Count > 0 && !Directory.Exists(Paths.ModsDir))
        {
            Ui.Warn("Modding components are missing - the add-on will still be installed,");
            Ui.Line("but it will not show up in game until you add the files listed above.");
        }

        if (!Game.EnsureModsFolder())
            return false;

        return true;
    }
}
