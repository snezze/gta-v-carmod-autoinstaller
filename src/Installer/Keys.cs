using CodeWalker.GameFiles;

namespace Installer;

/// <summary>
/// Keys for READING encrypted RPF archives (NG / AES types).
/// CodeWalker extracts the AES key from GTA5.exe and uses its built-in NG data,
/// so no external files or internet access are needed.
/// Writing: modified archives (mods\update\update.rpf) are converted to OPEN
/// (RpfFile.EnsureValidEncryption), so the NG encryption tables are not required.
/// </summary>
public static class Keys
{
    private static bool _loaded;

    public static bool EnsureLoaded()
    {
        if (_loaded) return true;
        try
        {
            GTA5Keys.LoadFromPath(Paths.GameDir);
            _loaded = true;
            return true;
        }
        catch (Exception ex)
        {
            Ui.Err("Could not read the encryption keys from GTA5.exe: " + ex.Message);
            return false;
        }
    }
}
