namespace NetieSpace.Helpers;

/// <summary>
/// Finds a Python that will actually start. A venv's python.exe is only a launcher for the interpreter
/// named by <c>home =</c> in pyvenv.cfg; a venv copied from another PC (or a portable drive moved between
/// PCs) keeps that path, and every conversion then failed with "did not find executable at ...".
/// So each candidate is checked, and per-machine venvs (.venv313, .venv312, ...) sit side by side.
/// </summary>
public static class PythonLocator
{
    /// <summary>Venv folder names tried in order under each root.</summary>
    private static readonly string[] VenvNames = { ".venv", ".venv314", ".venv313", ".venv312" };

    /// <summary>First usable venv python under the roots (then next to the exe), or null.</summary>
    public static string? FindVenvPython(params string[] roots)
    {
        foreach (var root in roots.Append(AppContext.BaseDirectory).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;
            foreach (var name in VenvNames)
            {
                var dir = IoPath.Combine(root, name);
                if (IsUsable(dir))
                    return IoPath.Combine(dir, "Scripts", "python.exe");
            }
        }
        return null;
    }

    /// <summary>Usable venv python, else "python" from PATH.</summary>
    public static string Resolve(params string[] roots) => FindVenvPython(roots) ?? "python";

    /// <summary>
    /// The venv's launcher exists and, when it is a venv (pyvenv.cfg present), its base interpreter exists
    /// on this PC. A bundled embeddable Python has no pyvenv.cfg and counts as usable.
    /// </summary>
    public static bool IsUsable(string venvDir)
    {
        var exe = IoPath.Combine(venvDir, "Scripts", "python.exe");
        if (!IoFile.Exists(exe))
            return false;
        var cfg = IoPath.Combine(venvDir, "pyvenv.cfg");
        if (!IoFile.Exists(cfg))
            return true;
        try
        {
            foreach (var line in IoFile.ReadLines(cfg))
            {
                var eq = line.IndexOf('=');
                if (eq <= 0 || !line[..eq].Trim().Equals("home", StringComparison.OrdinalIgnoreCase))
                    continue;
                var home = line[(eq + 1)..].Trim();
                return IoFile.Exists(IoPath.Combine(home, "python.exe")) || IoFile.Exists(IoPath.Combine(home, "python"));
            }
        }
        catch
        {
            return false;
        }
        return true;
    }
}
