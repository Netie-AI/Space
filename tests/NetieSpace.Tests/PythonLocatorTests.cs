using NetieSpace.Helpers;
using Xunit;

namespace NetieSpace.Tests;

/// <summary>
/// DR-0003: an installed build runs its own python\ folder and never PATH python (the Microsoft Store
/// alias on a stock PC); a source checkout keeps its venvs and PATH as before.
/// </summary>
public sealed class PythonLocatorTests : IDisposable
{
    private readonly string _root = IoPath.Combine(IoPath.GetTempPath(), "netie-pyloc-" + Guid.NewGuid().ToString("N"));

    public PythonLocatorTests() => IoDirectory.CreateDirectory(_root);

    public void Dispose()
    {
        try { IoDirectory.Delete(_root, recursive: true); } catch { /* temp */ }
    }

    private string Dir(params string[] parts)
    {
        var dir = IoPath.Combine(new[] { _root }.Concat(parts).ToArray());
        IoDirectory.CreateDirectory(dir);
        return dir;
    }

    private static void Touch(string path, string text = "x")
    {
        IoDirectory.CreateDirectory(IoPath.GetDirectoryName(path)!);
        IoFile.WriteAllText(path, text);
    }

    private string Bundled(string app)
    {
        var py = Dir(app, "python");
        Touch(IoPath.Combine(py, "python.exe"));
        Touch(IoPath.Combine(py, "python314._pth"), "python314.zip\n.\nLib\\site-packages\nimport site\n");
        return IoPath.Combine(py, "python.exe");
    }

    [Fact]
    public void Installed_build_uses_its_bundled_python()
    {
        var app = Dir("app");
        var exe = Bundled("app");
        Assert.Equal(exe, PythonLocator.FindFor(app, app));
    }

    [Fact]
    public void Installed_build_without_python_folder_never_falls_back_to_path()
    {
        var app = Dir("app");
        Assert.Null(PythonLocator.FindFor(app, app));
    }

    [Fact]
    public void Python_folder_without_pth_file_is_not_the_bundled_runtime()
    {
        var app = Dir("app");
        Touch(IoPath.Combine(app, "python", "python.exe"));
        Assert.False(PythonLocator.IsBundled(IoPath.Combine(app, "python")));
        Assert.Null(PythonLocator.FindFor(app, app));
    }

    [Fact]
    public void Bundled_python_wins_over_a_repo_venv()
    {
        var app = Dir("app");
        var exe = Bundled("app");
        Touch(IoPath.Combine(app, ".venv313", "Scripts", "python.exe"));
        Assert.Equal(exe, PythonLocator.FindFor(app, app));
    }

    [Fact]
    public void Source_checkout_uses_a_usable_venv_and_skips_one_whose_base_is_gone()
    {
        var repo = Dir("repo");
        Touch(IoPath.Combine(repo, "NetieSpace.sln"));
        var bin = Dir("repo", "bin");
        Touch(IoPath.Combine(repo, ".venv", "Scripts", "python.exe"));
        Touch(IoPath.Combine(repo, ".venv", "pyvenv.cfg"), "home = Z:\\no-such-python-here\n");
        Touch(IoPath.Combine(repo, ".venv313", "Scripts", "python.exe"));
        Assert.Equal(IoPath.Combine(repo, ".venv313", "Scripts", "python.exe"), PythonLocator.FindFor(bin, repo));
    }

    [Fact]
    public void Source_checkout_without_venv_falls_back_to_path_python()
    {
        var repo = Dir("repo");
        Touch(IoPath.Combine(repo, "NetieSpace.sln"));
        var bin = Dir("repo", "src", "bin");
        Assert.True(PythonLocator.IsSourceCheckout(bin));
        Assert.Equal("python", PythonLocator.FindFor(bin, bin));
    }
}
