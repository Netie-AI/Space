using NetieSpace.Apps.Bridge;
using NetieSpace.Services;

namespace NetieSpace.Tests;

public sealed class LocalAppPresenceTests
{
    [Fact]
    public void Missing_exe_is_not_installed()
    {
        Assert.Equal(
            "DropConvert is not installed on this PC.",
            LocalAppPresence.DropConvertDown("http://127.0.0.1:8790", _ => null, _ => false));
        Assert.Equal(
            "AirGPT is not installed on this PC.",
            LocalAppPresence.AirGptDown(8765, _ => null, _ => false));
    }

    [Fact]
    public void Present_exe_and_down_port_is_not_running()
    {
        const string dc = @"C:\Apps\DropConvert\DropConvert.exe";
        const string ag = @"C:\Apps\AirGPT\AirGPT.exe";
        bool Exists(string p) => p == dc || p == ag;
        string? Env(string k) => k == LocalAppPresence.DropConvertExeEnv ? dc
            : k == LocalAppPresence.AirGptExeEnv ? ag
            : null;

        Assert.Equal(
            "DropConvert is not running at http://127.0.0.1:1.",
            LocalAppPresence.DropConvertDown("http://127.0.0.1:1", Env, Exists));
        Assert.Equal(
            "AirGPT is not running on this PC at port 9.",
            LocalAppPresence.AirGptDown(9, Env, Exists));
        Assert.Equal(dc, LocalAppPresence.FindDropConvertExe(Env, Exists));
        Assert.Equal(ag, LocalAppPresence.FindAirGptExe(Env, Exists));
    }

    [Fact]
    public async Task Convert_down_without_install_says_not_installed()
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "x");
        var missingWatch = Path.Combine(Path.GetTempPath(), "no-dc-watch-" + Guid.NewGuid().ToString("N"));
        try
        {
            var client = new DropConvertClient("http://127.0.0.1:1", fileExists: p => p == file);
            var msg = await client.ConvertFileAsync(file, watchDir: missingWatch);
            Assert.Equal("DropConvert is not installed on this PC.", msg);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Convert_down_with_install_says_not_running()
    {
        var file = Path.GetTempFileName();
        var exe = Path.GetTempFileName();
        File.WriteAllText(file, "x");
        var missingWatch = Path.Combine(Path.GetTempPath(), "no-dc-watch-" + Guid.NewGuid().ToString("N"));
        try
        {
            var client = new DropConvertClient(
                "http://127.0.0.1:1",
                fileExists: p => p == file || p == exe,
                getEnv: k => k == LocalAppPresence.DropConvertExeEnv ? exe : null);
            var msg = await client.ConvertFileAsync(file, watchDir: missingWatch);
            Assert.Equal("DropConvert is not running at http://127.0.0.1:1.", msg);
        }
        finally
        {
            File.Delete(file);
            File.Delete(exe);
        }
    }

    [Fact]
    public async Task Ecosystem_status_is_not_installed_when_nothing_is_on_disk()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = await EcosystemCli.RunAsync(
            new[] { "--ecosystem-status" },
            stdout,
            stderr,
            k => k is DropConvertClient.UrlEnvName or "AIRGPT_URL" ? "http://127.0.0.1:1" : null,
            _ => false);
        Assert.Equal(0, code);
        Assert.Contains("dropconvert\tnot-installed", stdout.ToString());
        Assert.Contains("airgpt\tnot-installed", stdout.ToString());
    }
}
