namespace NetieSpace.Helpers;

/// <summary>The key that opens and closes peek. Per-user (prefs.env key <c>Preview:Hotkey</c>).</summary>
public enum PreviewHotkeySetting
{
    Space,
    CtrlSpace,
    AltSpace,
    ShiftSpace,
    Off
}

/// <summary>Modifier keys held when a key goes down.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    Win = 8
}

/// <summary>
/// Pure rules for the configurable preview hotkey (SP-HK). No Win32, no WPF:
/// the Linux test job compiles and tests this file as is.
/// </summary>
public static class PreviewHotkey
{
    /// <summary>Key in the user's prefs.env. Never in the repo's appsettings.json.</summary>
    public const string PrefKey = "Preview:Hotkey";

    public const uint VkSpace = 0x20;

    public const PreviewHotkeySetting Default = PreviewHotkeySetting.Space;

    /// <summary>Tray radio order.</summary>
    public static readonly IReadOnlyList<PreviewHotkeySetting> All =
    [
        PreviewHotkeySetting.Space,
        PreviewHotkeySetting.CtrlSpace,
        PreviewHotkeySetting.AltSpace,
        PreviewHotkeySetting.ShiftSpace,
        PreviewHotkeySetting.Off
    ];

    /// <summary>Stored and shown value: <c>Space</c>, <c>Ctrl+Space</c>, <c>Alt+Space</c>, <c>Shift+Space</c>, <c>Off</c>.</summary>
    public static string Label(PreviewHotkeySetting setting) => setting switch
    {
        PreviewHotkeySetting.Space => "Space",
        PreviewHotkeySetting.CtrlSpace => "Ctrl+Space",
        PreviewHotkeySetting.AltSpace => "Alt+Space",
        PreviewHotkeySetting.ShiftSpace => "Shift+Space",
        PreviewHotkeySetting.Off => "Off",
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, null)
    };

    /// <summary>Parses a stored value. Case and spaces around '+' do not matter.</summary>
    public static bool TryParse(string? raw, out PreviewHotkeySetting setting)
    {
        setting = Default;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        var norm = raw.Replace(" ", "", StringComparison.Ordinal);
        foreach (var s in All)
        {
            if (string.Equals(Label(s), norm, StringComparison.OrdinalIgnoreCase))
            {
                setting = s;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when this key-down is the preview hotkey. Modifiers must match exactly, so
    /// Win+Space (input language) and Ctrl+Space under the plain Space setting pass through.
    /// </summary>
    public static bool IsPreviewHotkey(uint vk, HotkeyModifiers modifiers, PreviewHotkeySetting setting)
    {
        if (vk != VkSpace)
            return false;
        return setting switch
        {
            PreviewHotkeySetting.Space => modifiers == HotkeyModifiers.None,
            PreviewHotkeySetting.CtrlSpace => modifiers == HotkeyModifiers.Ctrl,
            PreviewHotkeySetting.AltSpace => modifiers == HotkeyModifiers.Alt,
            PreviewHotkeySetting.ShiftSpace => modifiers == HotkeyModifiers.Shift,
            _ => false
        };
    }

    /// <summary>Off means no keyboard hook at all; Open with and the tray still preview.</summary>
    public static bool NeedsHook(PreviewHotkeySetting setting) => setting != PreviewHotkeySetting.Off;

    /// <summary>
    /// One-line clash warning, or null. PowerToys Peek uses Ctrl+Space by default, so
    /// choosing Ctrl+Space while its process runs gets a warning.
    /// </summary>
    public static string? ClashWarning(PreviewHotkeySetting setting, IEnumerable<string> runningProcessNames)
    {
        if (setting != PreviewHotkeySetting.CtrlSpace)
            return null;
        foreach (var name in runningProcessNames)
        {
            if (name.StartsWith("PowerToys.Peek", StringComparison.OrdinalIgnoreCase))
                return "PowerToys Peek is running and also uses Ctrl+Space; change one of them.";
        }

        return null;
    }
}
