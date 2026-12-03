using NetieSpace.Helpers;

namespace NetieSpace.Tests;

/// <summary>SP-HK: which key-down opens peek, and the per-user Preview:Hotkey setting.</summary>
public class PreviewHotkeyTests : IDisposable
{
    private const uint Space = 0x20;
    private const uint KeyA = 0x41;

    private readonly string _dir = IoPath.Combine(IoPath.GetTempPath(), "netie-hk-" + Guid.NewGuid().ToString("N"));
    private string Prefs => IoPath.Combine(_dir, "prefs.env");

    public void Dispose()
    {
        if (IoDirectory.Exists(_dir))
            IoDirectory.Delete(_dir, true);
    }

    [Theory]
    [InlineData(PreviewHotkeySetting.Space, HotkeyModifiers.None, true)]
    [InlineData(PreviewHotkeySetting.Space, HotkeyModifiers.Ctrl, false)]
    [InlineData(PreviewHotkeySetting.Space, HotkeyModifiers.Win, false)]
    [InlineData(PreviewHotkeySetting.CtrlSpace, HotkeyModifiers.Ctrl, true)]
    [InlineData(PreviewHotkeySetting.CtrlSpace, HotkeyModifiers.None, false)]
    [InlineData(PreviewHotkeySetting.CtrlSpace, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, false)]
    [InlineData(PreviewHotkeySetting.AltSpace, HotkeyModifiers.Alt, true)]
    [InlineData(PreviewHotkeySetting.AltSpace, HotkeyModifiers.Ctrl, false)]
    [InlineData(PreviewHotkeySetting.ShiftSpace, HotkeyModifiers.Shift, true)]
    [InlineData(PreviewHotkeySetting.ShiftSpace, HotkeyModifiers.None, false)]
    [InlineData(PreviewHotkeySetting.Off, HotkeyModifiers.None, false)]
    [InlineData(PreviewHotkeySetting.Off, HotkeyModifiers.Ctrl, false)]
    public void Space_chord_matches_only_the_chosen_setting(PreviewHotkeySetting setting, HotkeyModifiers mods, bool expected)
    {
        Assert.Equal(expected, PreviewHotkey.IsPreviewHotkey(Space, mods, setting));
    }

    [Fact]
    public void Other_keys_are_never_the_preview_hotkey()
    {
        foreach (var s in PreviewHotkey.All)
        {
            Assert.False(PreviewHotkey.IsPreviewHotkey(KeyA, HotkeyModifiers.None, s));
            Assert.False(PreviewHotkey.IsPreviewHotkey(KeyA, HotkeyModifiers.Ctrl, s));
        }
    }

    [Fact]
    public void Five_values_in_tray_order_with_space_default()
    {
        Assert.Equal(
            new[] { "Space", "Ctrl+Space", "Alt+Space", "Shift+Space", "Off" },
            PreviewHotkey.All.Select(PreviewHotkey.Label).ToArray());
        Assert.Equal(PreviewHotkeySetting.Space, PreviewHotkey.Default);
    }

    [Theory]
    [InlineData("Space", PreviewHotkeySetting.Space)]
    [InlineData("ctrl+space", PreviewHotkeySetting.CtrlSpace)]
    [InlineData("Alt + Space", PreviewHotkeySetting.AltSpace)]
    [InlineData("SHIFT+SPACE", PreviewHotkeySetting.ShiftSpace)]
    [InlineData("off", PreviewHotkeySetting.Off)]
    public void Parse_accepts_stored_labels(string raw, PreviewHotkeySetting expected)
    {
        Assert.True(PreviewHotkey.TryParse(raw, out var s));
        Assert.Equal(expected, s);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Win+Space")]
    [InlineData("F12")]
    public void Parse_rejects_unknown_values(string? raw)
    {
        Assert.False(PreviewHotkey.TryParse(raw, out var s));
        Assert.Equal(PreviewHotkeySetting.Space, s);
    }

    [Fact]
    public void Only_off_removes_the_hook()
    {
        Assert.False(PreviewHotkey.NeedsHook(PreviewHotkeySetting.Off));
        foreach (var s in PreviewHotkey.All.Where(s => s != PreviewHotkeySetting.Off))
            Assert.True(PreviewHotkey.NeedsHook(s));
    }

    [Fact]
    public void Ctrl_space_warns_only_while_powertoys_peek_runs()
    {
        var withPeek = new[] { "explorer", "PowerToys.Peek.UI" };
        var without = new[] { "explorer", "PowerToys" };

        Assert.NotNull(PreviewHotkey.ClashWarning(PreviewHotkeySetting.CtrlSpace, withPeek));
        Assert.Null(PreviewHotkey.ClashWarning(PreviewHotkeySetting.CtrlSpace, without));
        Assert.Null(PreviewHotkey.ClashWarning(PreviewHotkeySetting.Space, withPeek));
        Assert.Null(PreviewHotkey.ClashWarning(PreviewHotkeySetting.AltSpace, withPeek));
    }

    [Fact]
    public void Missing_prefs_file_loads_space()
    {
        Assert.Equal(PreviewHotkeySetting.Space, UserPrefs.LoadPreviewHotkey(Prefs));
    }

    [Fact]
    public void Every_value_round_trips_through_prefs_env()
    {
        foreach (var s in PreviewHotkey.All)
        {
            UserPrefs.SavePreviewHotkey(Prefs, s);
            Assert.Equal(s, UserPrefs.LoadPreviewHotkey(Prefs));
        }

        Assert.Contains("Preview:Hotkey=Off", IoFile.ReadAllLines(Prefs));
    }

    [Fact]
    public void Saving_keeps_the_users_other_prefs()
    {
        UserPrefs.WriteTo(Prefs, "SummaryBarEnabled", "0");
        UserPrefs.SavePreviewHotkey(Prefs, PreviewHotkeySetting.CtrlSpace);

        Assert.Equal("0", UserPrefs.ReadFrom(Prefs, "SummaryBarEnabled"));
        Assert.Equal(PreviewHotkeySetting.CtrlSpace, UserPrefs.LoadPreviewHotkey(Prefs));
    }

    [Fact]
    public void Unknown_stored_value_falls_back_to_space()
    {
        UserPrefs.WriteTo(Prefs, PreviewHotkey.PrefKey, "Hyper+Space");
        Assert.Equal(PreviewHotkeySetting.Space, UserPrefs.LoadPreviewHotkey(Prefs));
    }
}
