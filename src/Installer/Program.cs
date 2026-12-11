namespace Installer;

public static class Program
{
    private static void PrintHelp()
    {
        Console.WriteLine("GTA-Addon-Installer - add-on car installer for GTA V Legacy (mods folder)");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  GTA-Addon-Installer.exe <package.zip|.rar|.7z> [more packages]");
        Console.WriteLine("  GTA-Addon-Installer.exe <dlc.rpf>");
        Console.WriteLine("      installs the add-on(s): copies to mods\\update\\x64\\dlcpacks");
        Console.WriteLine("      and adds the entry to dlclist.xml in mods\\update\\update.rpf");
        Console.WriteLine();
        Console.WriteLine("  GTA-Addon-Installer.exe --list");
        Console.WriteLine("      lists installed add-ons");
        Console.WriteLine();
        Console.WriteLine("  GTA-Addon-Installer.exe --uninstall <name>");
        Console.WriteLine("  GTA-Addon-Installer.exe --uninstall --all");
        Console.WriteLine("      removes add-on(s) from mods and deletes their dlclist entries");
        Console.WriteLine();
        Console.WriteLine("  GTA-Addon-Installer.exe --check");
        Console.WriteLine("      reports missing components (ScriptHookV, AddonSpawner, OpenIV.asi)");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --game \"<path>\"      game folder (default: GTA V on Steam, C:\\...)");
        Console.WriteLine("  --force             overwrite an existing dlc.rpf with the same name");
        Console.WriteLine("  --yes               no questions (use defaults)");
        Console.WriteLine("  --no-pause          do not wait for a key press at the end");
        Console.WriteLine();
        Console.WriteLine("Without arguments: interactive mode (drag a package onto the exe to install it).");
        Console.WriteLine();
        Console.WriteLine("On first run the installer looks for GTA V (Steam, Epic, Rockstar) and asks");
        Console.WriteLine(@"for the folder if it cannot find it. The path is stored in %APPDATA%\GTA-Addon-Installer\config.txt.");
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.Title = "GTA Addon Installer";

        Game.LoadSavedPath();

        var positional = new List<string>();
        bool list = false, uninstall = false, check = false, force = false, assumeYes = false, all = false;
        string? uninstallName = null;
        bool gamePathGiven = false;

        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i].ToLowerInvariant())
                {
                    case "--list":
                        list = true;
                        break;
                    case "--uninstall" or "--remove":
                        uninstall = true;
                        if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                            uninstallName = args[++i];
                        break;
                    case "--all":
                        all = true;
                        break;
                    case "--check":
                        check = true;
                        break;
                    case "--force" or "-f":
                        force = true;
                        break;
                    case "--yes" or "-y":
                        assumeYes = true;
                        break;
                    case "--no-pause":
                        break;
                    case "--game":
                        if (i + 1 >= args.Length)
                        {
                            Ui.Err("--game requires a path.");
                            return 1;
                        }
                        Paths.GameDir = args[++i].Trim('"');
                        gamePathGiven = true;
                        break;
                    case "--help" or "-h" or "/?":
                        PrintHelp();
                        return 0;
                    default:
                        positional.Add(args[i]);
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Ui.Err("Argument error: " + ex.Message);
            return 1;
        }

        if (gamePathGiven) Game.SavePath(Paths.GameDir);

        try
        {
            if (check)
            {
                if (!Game.SetupGamePath()) return 1;
                Ui.Title("Component check");
                Ui.Info("Game folder: " + Paths.GameDir);
                var r = Game.CheckComponents(verbose: true);
                Game.PrintCheckResult(r);
                return 0;
            }

            if (list || uninstall || positional.Count > 0)
            {
                if (!Game.SetupGamePath()) return 1;
            }

            if (list) return InstallerCore.List();
            if (uninstall) return InstallerCore.Uninstall(uninstallName, all, assumeYes);

            if (positional.Count == 0)
            {
                if (!Game.SetupGamePath()) return 1;
                return Interactive();
            }

            return InstallerCore.Install(positional.ToArray(), force, assumeYes);
        }
        catch (Exception ex)
        {
            Ui.Blank();
            Ui.Err("Unexpected error: " + ex.Message);
            Ui.Line(ex.StackTrace?.Split('\n').FirstOrDefault() ?? "");
            return 1;
        }
        finally
        {
            // when a file is dropped onto the exe the window closes instantly - let the user read the result
            if (args.Length > 0 && !args.Contains("--no-pause") && !Console.IsInputRedirected)
            {
                Console.WriteLine();
                Console.Write("Press any key to close...");
                Console.ReadKey(true);
                Console.WriteLine();
            }
        }
    }

    private static int Interactive()
    {
        Console.WriteLine("GTA-Addon-Installer - add-on car installer (GTA V Legacy, mods folder)");
        Console.WriteLine();
        Console.WriteLine("Drag a zip/rar/7z or dlc.rpf onto the exe to install an add-on.");
        Console.WriteLine("Keys: [1] list  [2] uninstall  [3] check components  [0] exit");
        Console.WriteLine();

        while (true)
        {
            Console.Write("Package path / key: ");
            var line = Console.ReadLine();
            if (line == null) return 0;
            line = line.Trim().Trim('"');

            if (line.Length == 0) continue;

            switch (line.ToLowerInvariant())
            {
                case "0" or "q" or "quit" or "exit":
                    return 0;
                case "1":
                    InstallerCore.List();
                    break;
                case "2":
                    Console.Write("Add-on name (empty = list, 'all' = everything): ");
                    var n = (Console.ReadLine() ?? "").Trim();
                    if (n.Length == 0) InstallerCore.List();
                    else InstallerCore.Uninstall(n, n.Equals("all", StringComparison.OrdinalIgnoreCase), false);
                    break;
                case "3":
                    var r = Game.CheckComponents(verbose: true);
                    Game.PrintCheckResult(r);
                    break;
                default:
                    InstallerCore.Install(new[] { line }, force: false, assumeYes: false);
                    break;
            }
            Console.WriteLine();
        }
    }
}
