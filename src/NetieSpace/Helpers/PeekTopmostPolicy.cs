namespace NetieSpace.Helpers;

/// <summary>
/// SP-TOP: the per-user <c>Preview:AlwaysOnTop</c> setting and what it means for the peek window.
/// Pure (no WPF, no Win32) so the Linux xunit job tests it.
/// On (default): peek is HWND_TOPMOST and the WM_WINDOWPOSCHANGED guard keeps it there.
/// Off: normal z-order, guard does nothing; each peek is raised once without activation.
/// The PDF workbench is never topmost, whatever the setting.
/// </summary>
public static class PeekTopmostPolicy
{
    /// <summary>Key in the user's prefs.env (%LocalAppData%\NetieSpace), not the repo appsettings.json.</summary>
    public const string PrefKey = "Preview:AlwaysOnTop";

    public const bool DefaultAlwaysOnTop = true;

    /// <summary>Blank or unknown text keeps the default; only explicit off words turn it off.</summary>
    public static bool Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return DefaultAlwaysOnTop;
        return raw.Trim().ToLowerInvariant() switch
        {
            "1" or "true" or "yes" or "on" => true,
            "0" or "false" or "no" or "off" => false,
            _ => DefaultAlwaysOnTop,
        };
    }

    public static string Format(bool alwaysOnTop) => alwaysOnTop ? "1" : "0";

    /// <summary>Value for <c>Window.Topmost</c>.</summary>
    public static bool WantTopmost(bool alwaysOnTop, bool workbench) => alwaysOnTop && !workbench;

    /// <summary>True when the topmost guard (TopmostGuardHook / EnsureTopmostNoActivate) may re-assert HWND_TOPMOST.</summary>
    public static bool GuardActive(bool alwaysOnTop, bool workbench) => WantTopmost(alwaysOnTop, workbench);

    /// <summary>True when a peek must be lifted above other windows once (no activation), because nothing keeps it on top.</summary>
    public static bool RaiseOnPeek(bool alwaysOnTop, bool workbench) => !alwaysOnTop && !workbench;
}
