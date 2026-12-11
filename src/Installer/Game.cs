using System.Diagnostics;

namespace Installer;

public static class Game
{
    private static string ConfigDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GTA-Addon-Installer");
    private static string ConfigPath => Path.Combine(ConfigDir, "config.txt");

    public static void LoadSavedPath()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var p = File.ReadAllText(ConfigPath).Trim().Trim('"');
                if (p.Length > 0 && Directory.Exists(p)) Paths.GameDir = p;
            }
        }
        catch { /* ignore - fall through to setup */ }
    }

    public static void SavePath(string dir)
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(ConfigPath, dir);
        }
        catch { /* no write permission - not critical */ }
    }

    /// <summary>
    /// Asks for the game folder if none is known yet.
    /// Tries auto-detection first (Steam / Epic / Rockstar), then prompts.
    /// </summary>
    public static bool SetupGamePath()
    {
        // already valid (from config or --game)?
        if (GameFolderLooksValid(Paths.GameDir)) return true;

        Ui.Title("Game folder setup");
        Ui.Info("Looking for a GTA V installation...");

        var found = GameLocator.AutoDetect();
        if (found != null)
        {
            Ui.Ok("Found: " + found);
            if (Ui.Confirm("Use this folder?", true))
            {
                Paths.GameDir = found;
                SavePath(found);
                return true;
            }
        }
        else
        {
            Ui.Warn("Could not find GTA V automatically.");
        }

        while (true)
        {
            Ui.Blank();
            Ui.Info("Examples:");
            Ui.Line(@"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V");
            Ui.Line(@"D:\Games\Rockstar Games\Grand Theft Auto V");
            Ui.Line("(or drag the folder onto this window and press Enter)");

            var input = Ui.Ask("Path to the GTA V folder");
            if (input.Length == 0) return false;

            // the path may arrive with quotes from "Copy as path"
            input = input.Trim('"');

            if (File.Exists(input) &&
                input.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(input).Equals("GTA5.exe", StringComparison.OrdinalIgnoreCase))
            {
                input = Path.GetDirectoryName(input)!; // a dropped GTA5.exe resolves to its folder
            }

            if (!GameFolderLooksValid(input))
            {
                Ui.Err(@"This folder has no GTA5.exe / PlayGTAV.exe: " + input);
                if (!Ui.Confirm("Try again?", true)) return false;
                continue;
            }

            Paths.GameDir = input;
            SavePath(input);
            Ui.Ok("Game folder saved: " + input);
            return true;
        }
    }

    public static bool GameFolderLooksValid(string dir) =>
        File.Exists(Path.Combine(dir, "GTA5.exe")) || File.Exists(Path.Combine(dir, "PlayGTAV.exe"));

    public static readonly string[] GameProcesses = { "GTA5", "PlayGTAV", "GTAVLauncher", "RagePluginHook" };

    public static List<string> RunningGameProcesses()
    {
        var running = new List<string>();
        foreach (var name in GameProcesses)
        {
            try
            {
                if (Process.GetProcessesByName(name).Length > 0)
                    running.Add(name);
            }
            catch { /* ignore */ }
        }
        return running;
    }

    public sealed record CheckResult(List<string> Problems, bool ModsReady);

    /// <summary>Checks which required components are missing. Downloads nothing.</summary>
    public static CheckResult CheckComponents(bool verbose)
    {
        var problems = new List<string>();

        void Check(bool exists, string what, string howToGet)
        {
            if (exists)
            {
                if (verbose) Ui.Ok(what);
            }
            else
            {
                problems.Add(what + " - " + howToGet);
                if (verbose) Ui.Missing(what);
            }
        }

        Check(File.Exists(Path.Combine(Paths.GameDir, "ScriptHookV.dll")), "ScriptHookV.dll",
            "ScriptHookV by Alexander Blade (dev-c.com/gta) - drop ScriptHookV.dll into the game folder");
        Check(File.Exists(Path.Combine(Paths.GameDir, "dinput8.dll")), "dinput8.dll (ASI Loader)",
            "ships with the ScriptHookV archive - copy dinput8.dll into the game folder");
        Check(File.Exists(Path.Combine(Paths.GameDir, "AddonSpawner.asi")), "AddonSpawner.asi",
            "AddonSpawner by ikt (gta5-mods.com) - copy AddonSpawner.asi and the AddonSpawner folder");
        Check(Directory.Exists(Path.Combine(Paths.GameDir, "AddonSpawner")), "AddonSpawner folder",
            "ships with AddonSpawner (contains the .ini files) - copy the whole folder into the game folder");

        bool openAsi = File.Exists(Path.Combine(Paths.GameDir, "OpenIV.asi")) ||
                       File.Exists(Path.Combine(Paths.GameDir, "OpenRPF.asi"));
        Check(openAsi, "OpenIV.asi / OpenRPF.asi (mods folder support)",
            "OpenIV 4.x: Tools -> ASI Manager -> install OpenIV.asi (or copy OpenRPF.asi)");

        return new CheckResult(problems, File.Exists(Paths.ModsUpdateRpf));
    }

    public static void PrintCheckResult(CheckResult r)
    {
        Ui.Blank();
        if (r.Problems.Count == 0)
            Ui.Ok("All required components are in place.");
        else
        {
            Ui.Warn($"Missing {r.Problems.Count} item(s). Get them manually (the installer downloads nothing):");
            foreach (var p in r.Problems)
                Ui.Line("- " + p);
        }
        Ui.Info(r.ModsReady
            ? @"The mods folder is ready: mods\update\update.rpf exists."
            : @"No mods\update\update.rpf yet - the installer will create it by copying update\update.rpf.");
    }

    /// <summary>Creates mods\update\update.rpf (by copying the original) and mods\update\x64\dlcpacks.</summary>
    public static bool EnsureModsFolder()
    {
        if (File.Exists(Paths.ModsUpdateRpf))
        {
            Directory.CreateDirectory(Paths.DlcPacksDir);
            return true;
        }

        if (!File.Exists(Paths.OrigUpdateRpf))
        {
            Ui.Err(@"update\update.rpf was not found in the game folder: " + Paths.OrigUpdateRpf);
            return false;
        }

        var size = new FileInfo(Paths.OrigUpdateRpf).Length;
        Ui.Step($"Copying update.rpf into the mods folder ({Ui.Human(size)}) - one-off operation, this takes a while...");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Paths.ModsUpdateRpf)!);
            CopyWithProgress(Paths.OrigUpdateRpf, Paths.ModsUpdateRpf);

            if (new FileInfo(Paths.ModsUpdateRpf).Length != size)
            {
                Ui.Err("The copied update.rpf has a wrong size - deleting it.");
                File.Delete(Paths.ModsUpdateRpf);
                return false;
            }

            Directory.CreateDirectory(Paths.DlcPacksDir);
            Ui.Ok(@"Created mods\update\update.rpf (" + Ui.Human(size) + ").");
            return true;
        }
        catch (Exception ex)
        {
            Ui.Err("Could not copy update.rpf: " + ex.Message);
            Ui.Line("Run the installer as administrator, or create the mods folder with OpenIV first.");
            return false;
        }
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
            int percent = (int)(done * 100 / total);
            if (percent != lastPercent)
            {
                lastPercent = percent;
                Console.Write($"\r       copying... {percent,3}%  ({Ui.Human(done)} / {Ui.Human(total)})   ");
            }
        }
        Console.WriteLine();
    }
}
