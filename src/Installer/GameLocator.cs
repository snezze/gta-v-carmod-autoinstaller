using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace Installer;

/// <summary>
/// Tries to find a GTA V Legacy installation on this machine.
/// Everything here is best-effort: if nothing is found the user is asked for the path.
/// </summary>
public static partial class GameLocator
{
    private const string FolderName = "Grand Theft Auto V";

    /// <summary>Returns the first existing candidate folder, or null.</summary>
    public static string? AutoDetect()
    {
        foreach (var candidate in Candidates())
        {
            if (Directory.Exists(candidate) && Game.GameFolderLooksValid(candidate))
                return candidate;
        }
        return null;
    }

    public static IEnumerable<string> Candidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var c in KnownPaths().Concat(SteamLibraries()).Concat(EpicInstalls()).Concat(RockstarRegistry()))
        {
            var cleaned = Clean(c);
            if (cleaned.Length > 0 && seen.Add(cleaned))
                yield return cleaned;
        }
    }

    private static string Clean(string path)
    {
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"').TrimEnd('\\', '/'));
        }
        catch
        {
            return "";
        }
    }

    private static IEnumerable<string> KnownPaths()
    {
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var roots = new[] { pf86, pf }.Where(r => !string.IsNullOrEmpty(r)).Distinct();

        foreach (var root in roots)
        {
            // Steam default library
            yield return Path.Combine(root, @"Steam\steamapps\common", FolderName);
            yield return Path.Combine(root, @"SteamLibrary\steamapps\common", FolderName);
            // Epic Games
            yield return Path.Combine(root, @"Epic Games\GTAV");
            // Rockstar Games Launcher
            yield return Path.Combine(root, @"Rockstar Games", FolderName);
        }

        // the Steam default path on 64-bit Windows used to live under Program Files (x86)
        yield return Paths.DefaultGameDir;
    }

    /// <summary>All Steam libraries listed in libraryfolders.vdf, plus the Steam install folder.</summary>
    private static IEnumerable<string> SteamLibraries()
    {
        var steamRoots = new List<string>();

        foreach (var (hive, view) in new[]
                 {
                     (RegistryHive.CurrentUser, RegistryView.Default),
                     (RegistryHive.LocalMachine, RegistryView.Registry32),
                     (RegistryHive.LocalMachine, RegistryView.Registry64),
                 })
        {
            try
            {
                using var key = RegistryKey.OpenBaseKey(hive, view)
                    .OpenSubKey(@"SOFTWARE\Valve\Steam");
                var p = key?.GetValue("SteamPath") as string ?? key?.GetValue("InstallPath") as string;
                if (!string.IsNullOrWhiteSpace(p)) steamRoots.Add(p!);
            }
            catch { /* registry not available */ }
        }

        foreach (var steam in steamRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            yield return Path.Combine(steam, @"steamapps\common", FolderName);

            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            string[] lines;
            try
            {
                if (!File.Exists(vdf)) continue;
                lines = File.ReadAllLines(vdf);
            }
            catch { continue; }

            foreach (var line in lines)
            {
                var m = LibraryPathRegex().Match(line);
                if (!m.Success) continue;
                var lib = m.Groups[1].Value.Replace(@"\\", @"\");
                yield return Path.Combine(lib, @"steamapps\common", FolderName);
            }
        }
    }

    /// <summary>Epic Games Launcher manifests contain "InstallLocation".</summary>
    private static IEnumerable<string> EpicInstalls()
    {
        string manifests = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Epic\EpicGamesLauncher\Data\Manifests");

        if (!Directory.Exists(manifests)) yield break;

        string[] files;
        try { files = Directory.GetFiles(manifests, "*.item"); }
        catch { yield break; }

        foreach (var file in files)
        {
            string text;
            try { text = File.ReadAllText(file); }
            catch { continue; }

            if (!text.Contains(FolderName, StringComparison.OrdinalIgnoreCase)) continue;

            var m = InstallLocationRegex().Match(text);
            if (m.Success) yield return m.Groups[1].Value.Replace(@"\\", @"\");
        }
    }

    /// <summary>Rockstar Games Launcher stores the install folder in the registry.</summary>
    private static IEnumerable<string> RockstarRegistry()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            string? folder = null;
            try
            {
                using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view)
                    .OpenSubKey(@"SOFTWARE\Rockstar Games\" + FolderName);
                folder = key?.GetValue("InstallFolder") as string;
            }
            catch { /* ignore */ }

            if (!string.IsNullOrWhiteSpace(folder)) yield return folder!;
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPathRegex();

    [GeneratedRegex("\"InstallLocation\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex InstallLocationRegex();
}
