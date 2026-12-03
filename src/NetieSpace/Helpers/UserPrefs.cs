namespace NetieSpace.Helpers;

/// <summary>Lightweight UI prefs under %LocalAppData%\NetieSpace\prefs.env</summary>
public static class UserPrefs
{
    private static readonly object Gate = new();
    private static string PrefsPath => IoPath.Combine(EnvLoader.UserDataDirectory, "prefs.env");

    /// <summary>Peek stays above other windows. Off lets it sit behind.</summary>
    public static bool PeekAlwaysOnTop
    {
        get => ReadBool("PeekAlwaysOnTop", defaultValue: false);
        set => Write("PeekAlwaysOnTop", value ? "1" : "0");
    }

    /// <summary>Virtual-key code that opens peek. Space (0x20) until changed in the tray.</summary>
    public static int PeekHotkeyVk
    {
        get
        {
            if (_peekHotkeyVk >= 0)
                return _peekHotkeyVk;
            var raw = Read("PeekHotkeyVk");
            _peekHotkeyVk = int.TryParse(raw, out var n) && n is >= 8 and <= 254 ? n : 0x20;
            return _peekHotkeyVk;
        }
        set
        {
            var n = value is >= 8 and <= 254 ? value : 0x20;
            _peekHotkeyVk = n;
            Write("PeekHotkeyVk", n.ToString());
        }
    }

    private static int _peekHotkeyVk = -1;

    public static bool SummaryBarEnabled
    {
        get => ReadBool("SummaryBarEnabled", defaultValue: true);
        set => Write("SummaryBarEnabled", value ? "1" : "0");
    }

    /// <summary>Summary strip hidden by the collapse handle — purely visual, AI calls continue.</summary>
    public static bool SummaryCollapsed
    {
        get => ReadBool("SummaryCollapsed", defaultValue: false);
        set => Write("SummaryCollapsed", value ? "1" : "0");
    }

    /// <summary>Summary pulled into the left rail instead of the top strip.</summary>
    public static bool SummaryDocked
    {
        get => ReadBool("SummaryDocked", defaultValue: false);
        set => Write("SummaryDocked", value ? "1" : "0");
    }

    public static bool StartupHudSeen
    {
        get => ReadBool("StartupHudSeen", defaultValue: false);
        set => Write("StartupHudSeen", value ? "1" : "0");
    }

    /// <summary>Last PDF viewer zoom percent. 0 = Fit mode.</summary>
    public static int PdfZoomPercent
    {
        get
        {
            var raw = Read("PdfZoomPercent");
            if (string.IsNullOrWhiteSpace(raw) || !int.TryParse(raw, out var n))
                return 0;
            return Math.Clamp(n, 0, 400);
        }
        set => Write("PdfZoomPercent", Math.Clamp(value, 0, 400).ToString());
    }

    /// <summary>User opted in to proprietary local dual-brain embeddings (never uploaded).</summary>
    public static bool EmbeddingConsentAccepted
    {
        get => ReadBool("EmbeddingConsentAccepted", defaultValue: false);
        set => Write("EmbeddingConsentAccepted", value ? "1" : "0");
    }

    /// <summary>Consent dialog already shown once (accepted or declined).</summary>
    public static bool EmbeddingConsentPrompted
    {
        get => ReadBool("EmbeddingConsentPrompted", defaultValue: false);
        set => Write("EmbeddingConsentPrompted", value ? "1" : "0");
    }

    /// <summary>User answered "Never ask" to the Save-time Autofill harvest. Default is to ask.</summary>
    public static bool ProfileHarvestOptOut
    {
        get => ReadBool("ProfileHarvestOptOut", defaultValue: false);
        set => Write("ProfileHarvestOptOut", value ? "1" : "0");
    }

    /// <summary>User allowed chat/summary text to leave this PC (SEC-01 disclose).</summary>
    public static bool CloudPathAcknowledged
    {
        get => ReadBool("CloudPathAcknowledged", defaultValue: false);
        set => Write("CloudPathAcknowledged", value ? "1" : "0");
    }

    /// <summary>Cloud-path dialog already shown once (allow or keep-local).</summary>
    public static bool CloudPathPrompted
    {
        get => ReadBool("CloudPathPrompted", defaultValue: false);
        set => Write("CloudPathPrompted", value ? "1" : "0");
    }

    /// <summary>Preview hotkey (SP-HK): Space, Ctrl+Space, Alt+Space, Shift+Space or Off.</summary>
    public static PreviewHotkeySetting PreviewHotkeyChoice
    {
        get => LoadPreviewHotkey(PrefsPath);
        set => SavePreviewHotkey(PrefsPath, value);
    }

    /// <summary>Reads <c>Preview:Hotkey</c> from a prefs file. Missing = Space; unreadable = Space, logged.</summary>
    public static PreviewHotkeySetting LoadPreviewHotkey(string prefsPath)
    {
        var raw = ReadFrom(prefsPath, PreviewHotkey.PrefKey);
        if (raw is null)
            return PreviewHotkey.Default;
        if (PreviewHotkey.TryParse(raw, out var setting))
            return setting;
        AppLogger.Warn($"{PreviewHotkey.PrefKey}='{raw}' is not a known value; using {PreviewHotkey.Label(PreviewHotkey.Default)}");
        return PreviewHotkey.Default;
    }

    public static void SavePreviewHotkey(string prefsPath, PreviewHotkeySetting setting) =>
        WriteTo(prefsPath, PreviewHotkey.PrefKey, PreviewHotkey.Label(setting));

    /// <summary>SP-TOP: peek stays above other windows (default on). See <see cref="PeekTopmostPolicy"/>.</summary>
    public static bool PreviewAlwaysOnTop
    {
        get => PeekTopmostPolicy.Parse(Read(PeekTopmostPolicy.PrefKey));
        set => Write(PeekTopmostPolicy.PrefKey, PeekTopmostPolicy.Format(value));
    }

    public static bool ReadBool(string key, bool defaultValue)
    {
        var raw = Read(key);
        if (string.IsNullOrWhiteSpace(raw))
            return defaultValue;
        return raw is "1" or "true" or "yes" or "on";
    }

    public static string? Read(string key) => ReadFrom(PrefsPath, key);

    public static string? ReadFrom(string prefsPath, string key)
    {
        lock (Gate)
        {
            if (!IoFile.Exists(prefsPath))
                return null;
            foreach (var line in IoFile.ReadAllLines(prefsPath))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                    continue;
                var eq = trimmed.IndexOf('=');
                if (eq <= 0)
                    continue;
                if (!trimmed[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    continue;
                return trimmed[(eq + 1)..].Trim().Trim('"').Trim('\'');
            }
        }

        return null;
    }

    public static void Write(string key, string value) => WriteTo(PrefsPath, key, value);

    public static void WriteTo(string prefsPath, string key, string value)
    {
        lock (Gate)
        {
            var dir = IoPath.GetDirectoryName(prefsPath);
            if (!string.IsNullOrEmpty(dir))
                IoDirectory.CreateDirectory(dir);
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (IoFile.Exists(prefsPath))
            {
                foreach (var line in IoFile.ReadAllLines(prefsPath))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith('#'))
                        continue;
                    var eq = trimmed.IndexOf('=');
                    if (eq <= 0)
                        continue;
                    map[trimmed[..eq].Trim()] = trimmed[(eq + 1)..].Trim();
                }
            }

            map[key] = value;
            var lines = new List<string> { "# Netie Space UI prefs" };
            foreach (var kv in map.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                lines.Add($"{kv.Key}={kv.Value}");
            IoFile.WriteAllLines(prefsPath, lines);
        }
    }
}
