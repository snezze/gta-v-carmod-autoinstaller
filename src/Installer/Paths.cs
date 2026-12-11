using System.Diagnostics;
using System.Text;

namespace Installer;

public static class Paths
{
    public const string DefaultGameDir = @"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V";

    public static string GameDir = DefaultGameDir;
    public static string ModsDir => Path.Combine(GameDir, "mods");
    public static string ModsUpdateRpf => Path.Combine(ModsDir, "update", "update.rpf");
    public static string OrigUpdateRpf => Path.Combine(GameDir, "update", "update.rpf");
    public static string DlcPacksDir => Path.Combine(ModsDir, "update", "x64", "dlcpacks");

    public static string[] RequiredDlls =
    {
        "ScriptHookV.dll",
        "dinput8.dll",
        "OpenIV.asi",
    };
    public static string[] RequiredFiles =
    {
        "AddonSpawner.asi",
    };
    public static string[] RequiredFolders =
    {
        "AddonSpawner",
    };
}
