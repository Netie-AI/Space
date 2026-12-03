namespace NetieSpace.Helpers;

/// <summary>
/// Finds a Python that will actually start, in this order (DR-0003):
/// 1. The package's own Python, <c>python\python.exe</c> next to NetieSpace.exe, built by
///    scripts/build-python-runtime.ps1. Its <c>python3*._pth</c> file puts it in isolated mode, so
///    PYTHONHOME, PYTHONPATH and the user's own site-packages cannot change what runs.
/// 2. A repo venv (dev). A venv's python.exe is only a launcher for the interpreter named by
///    <c>home =</c> in pyvenv.cfg; a venv copied from another PC keeps that path, so each is checked,
///    and per-machine venvs (.venv313, .venv312, ...) sit side by side.
/// 3. <c>python</c> from PATH, from a source checkout only. An installed build never uses it: on a
///    stock PC that is the Microsoft Store alias, which runs nothing.
/// </summary>
public static class PythonLocator
{
    /// <summary>Folder next to NetieSpace.exe that holds the bundled Python.</summary>
    public const string BundledFolder = "python";

    /// <summary>Venv folder names tried in order under each root.</summary>
    private static readonly string[] VenvNames = { ".venv", ".venv314", ".venv313", ".venv312" };

    /// <summary>Bundled Python, else a usable venv, else PATH <c>python</c> in a source checkout; null when none.</summary>
    public static string? Find(params string[] roots) => FindFor(AppContext.BaseDirectory, roots);

    /// <summary><see cref="Find"/> for an app whose exe sits in <paramref name="appDirectory"/>.</summary>
    public static string? FindFor(string appDirectory, params string[] roots) =>
        FindBundledIn(roots.Prepend(appDirectory))
        ?? FindVenvIn(roots.Append(appDirectory))
        ?? (IsSourceCheckoutIn(roots.Append(appDirectory)) ? "python" : null);

    /// <summary>The bundled Python next to the exe, then under each root; null when there is none.</summary>
    public static string? FindBundledPython(params string[] roots) => FindBundledIn(roots.Prepend(AppContext.BaseDirectory));

    /// <summary>First usable venv python under the roots (then next to the exe), or null.</summary>
    public static string? FindVenvPython(params string[] roots) => FindVenvIn(roots.Append(AppContext.BaseDirectory));

    /// <summary>A NetieSpace.sln at or above the exe or one of the roots: running from source, not installed.</summary>
    public static bool IsSourceCheckout(params string[] roots) => IsSourceCheckoutIn(roots.Append(AppContext.BaseDirectory));

    /// <summary>python.exe with its python3XX._pth beside it: an embeddable Python, not a stray folder.</summary>
    public static bool IsBundled(string dir)
    {
        try
        {
            return IoFile.Exists(IoPath.Combine(dir, "python.exe")) &&
                   IoDirectory.EnumerateFiles(dir, "python3*._pth").Any();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// The venv's launcher exists and, when it is a venv (pyvenv.cfg present), its base interpreter exists
    /// on this PC.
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

    private static IEnumerable<string> Distinct(IEnumerable<string> dirs) =>
        dirs.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase);

    private static string? FindBundledIn(IEnumerable<string> dirs)
    {
        foreach (var root in Distinct(dirs))
        {
            var dir = IoPath.Combine(root, BundledFolder);
            if (IsBundled(dir))
                return IoPath.Combine(dir, "python.exe");
        }
        return null;
    }

    private static string? FindVenvIn(IEnumerable<string> dirs)
    {
        foreach (var root in Distinct(dirs))
        {
            foreach (var name in VenvNames)
            {
                var dir = IoPath.Combine(root, name);
                if (IsUsable(dir))
                    return IoPath.Combine(dir, "Scripts", "python.exe");
            }
        }
        return null;
    }

    private static bool IsSourceCheckoutIn(IEnumerable<string> dirs)
    {
        foreach (var root in Distinct(dirs))
        {
            try
            {
                for (var dir = new System.IO.DirectoryInfo(root); dir is not null; dir = dir.Parent)
                {
                    if (IoFile.Exists(IoPath.Combine(dir.FullName, "NetieSpace.sln")))
                        return true;
                }
            }
            catch
            {
                // An unreadable or malformed root is not a checkout.
            }
        }
        return false;
    }
}
