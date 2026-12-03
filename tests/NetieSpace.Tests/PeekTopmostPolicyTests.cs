using System.Text.RegularExpressions;
using NetieSpace.Helpers;

namespace NetieSpace.Tests;

/// <summary>
/// SP-TOP: Preview:AlwaysOnTop (default on). On = topmost + guard; off = normal z-order,
/// guard off, peek raised once without activation. The workbench is never topmost.
/// </summary>
public class PeekTopmostPolicyTests
{
    private static string Repo(params string[] parts) =>
        Path.Combine(new[] { ProjectRoot.Find() }.Concat(parts).ToArray());

    [Fact]
    public void Default_is_on_and_key_is_the_brief_name()
    {
        Assert.True(PeekTopmostPolicy.DefaultAlwaysOnTop);
        Assert.Equal("Preview:AlwaysOnTop", PeekTopmostPolicy.PrefKey);
        Assert.True(PeekTopmostPolicy.Parse(null));
        Assert.True(PeekTopmostPolicy.Parse(""));
        Assert.True(PeekTopmostPolicy.Parse("   "));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("true", true)]
    [InlineData(" ON ", true)]
    [InlineData("yes", true)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData("Off", false)]
    [InlineData("no", false)]
    [InlineData("garbage", true)] // unknown text keeps the default, never silently turns it off
    public void Parse_reads_on_and_off_words(string raw, bool expected) =>
        Assert.Equal(expected, PeekTopmostPolicy.Parse(raw));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Format_then_Parse_round_trips(bool value) =>
        Assert.Equal(value, PeekTopmostPolicy.Parse(PeekTopmostPolicy.Format(value)));

    [Fact]
    public void Setting_toggles_the_guard()
    {
        Assert.True(PeekTopmostPolicy.GuardActive(alwaysOnTop: true, workbench: false));
        Assert.False(PeekTopmostPolicy.GuardActive(alwaysOnTop: false, workbench: false));
    }

    [Theory]
    [InlineData(true, false, true, false)]  // on: topmost, guard keeps it, no extra raise
    [InlineData(false, false, false, true)] // off: normal z-order, raised once on peek
    [InlineData(true, true, false, false)]  // workbench unchanged: never topmost
    [InlineData(false, true, false, false)]
    public void Topmost_and_raise_follow_setting_and_workbench(bool onTop, bool workbench, bool topmost, bool raise)
    {
        Assert.Equal(topmost, PeekTopmostPolicy.WantTopmost(onTop, workbench));
        Assert.Equal(topmost, PeekTopmostPolicy.GuardActive(onTop, workbench));
        Assert.Equal(raise, PeekTopmostPolicy.RaiseOnPeek(onTop, workbench));
    }

    [Fact]
    public void PreviewWindow_guard_and_shell_go_through_the_policy()
    {
        var cs = File.ReadAllText(Repo("src", "NetieSpace", "Views", "PreviewWindow.xaml.cs"));

        var ensure = Regex.Match(cs, @"public void EnsureTopmostNoActivate\(\)\s*\{(?<body>.*?)\n    \}", RegexOptions.Singleline);
        Assert.True(ensure.Success, "EnsureTopmostNoActivate not found");
        Assert.Contains("PeekTopmostPolicy.GuardActive(_alwaysOnTop, _pdfSpaceMode)", ensure.Groups["body"].Value);

        Assert.Contains("TopmostGuardHook", cs);
        Assert.DoesNotContain("Topmost = true;", cs); // leaving the workbench must respect the setting
        Assert.Contains("Topmost = PeekTopmostPolicy.WantTopmost(", cs);
        Assert.Contains("RaiseIfNotTopmost();", cs);

        var app = File.ReadAllText(Repo("src", "NetieSpace", "App.xaml.cs"));
        Assert.Contains("BuildAlwaysOnTopItem()", app);
        Assert.Contains("ApplyAlwaysOnTop(want)", app);
    }
}
