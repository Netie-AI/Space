using NetieSpace.Helpers;
using NetieSpace.Models;

namespace NetieSpace.Services;

/// <summary>Whether peek asks the AI for a summary on its own. Off is the default.</summary>
public enum AutoSummaryMode
{
    Off,
    On
}

/// <summary>
/// AI summary rules with no WPF and no network, so xunit pins them on Linux.
/// PreviewWindow asks <see cref="ParseAutoSummary"/> before any AI call on peek;
/// AiService takes its system prompt from <see cref="BuildSystemPrompt"/>.
/// </summary>
public static class SummaryPolicy
{
    /// <summary>prefs.env key (per user, never the repo appsettings.json).</summary>
    public const string AutoSummaryKey = "Preview:AutoSummary";

    /// <summary>prefs.env key for the user's own summary prompt. Wins over appsettings and the default.</summary>
    public const string PromptOverrideKey = "Ai:SummaryPrompt";

    /// <summary>Founder text, word for word (Space SP-SUM).</summary>
    public const string DefaultPrompt =
        "List the concrete facts only: title, purpose in one line, key numbers, dates, names, model numbers, " +
        "and any decisions or actions required. No generic statements. Answer in the document's language.";

    /// <summary>Anything but an explicit on-word is Off: a typo never starts paid AI calls.</summary>
    public static AutoSummaryMode ParseAutoSummary(string? raw) =>
        (raw ?? "").Trim().ToLowerInvariant() is "on" or "1" or "true" or "yes"
            ? AutoSummaryMode.On
            : AutoSummaryMode.Off;

    public static string FormatAutoSummary(AutoSummaryMode mode) => mode == AutoSummaryMode.On ? "On" : "Off";

    /// <summary>
    /// True only when peek may call the AI as the file opens. Off (default) or a picture/clip:
    /// nothing is sent until the person presses Summarize.
    /// </summary>
    public static bool SummarizeOnOpen(PreviewKind kind, AutoSummaryMode mode) =>
        mode == AutoSummaryMode.On && PeekChromeRules.SummaryByDefault(kind);

    /// <summary>First non-blank of: user pref, appsettings value, <see cref="DefaultPrompt"/>.</summary>
    public static string ResolvePrompt(string? userOverride, string? settingsPrompt)
    {
        if (!string.IsNullOrWhiteSpace(userOverride))
            return userOverride.Trim();
        if (!string.IsNullOrWhiteSpace(settingsPrompt))
            return settingsPrompt.Trim();
        return DefaultPrompt;
    }

    /// <summary>
    /// System prompt for a summary. The instruction is the user's when they set one; the
    /// document language line is always added so even an override answers in that language.
    /// </summary>
    public static string BuildSystemPrompt(
        string? userOverride,
        string? settingsPrompt,
        string language,
        bool hasLocalMemory = false)
    {
        var lines = new List<string> { ResolvePrompt(userOverride, settingsPrompt) };
        lines.Add(string.IsNullOrWhiteSpace(language) || language == UnknownLanguage
            ? "Document language: not detected. Answer in the language the excerpt is written in."
            : $"Document language: {language}. Answer in {language}.");
        lines.Add("No JSON. No preamble.");
        if (hasLocalMemory)
            lines.Add("Prefer local dual-brain signals when present.");
        return string.Join("\n", lines);
    }

    public const string UnknownLanguage = "unknown";

    private static readonly (string Name, string[] Words)[] LatinLanguages =
    [
        ("English", ["the", "and", "of", "to", "is", "for", "with", "this", "that", "are"]),
        ("Malay", ["dan", "yang", "untuk", "dengan", "ini", "itu", "adalah", "dalam", "pada", "tidak"]),
        ("Spanish", ["el", "la", "los", "las", "de", "que", "y", "para", "con", "es"]),
        ("French", ["le", "la", "les", "des", "et", "est", "pour", "dans", "une", "que"]),
        ("German", ["der", "die", "das", "und", "ist", "nicht", "mit", "für", "ein", "zu"]),
        ("Portuguese", ["o", "os", "da", "do", "que", "não", "para", "com", "uma", "é"]),
    ];

    /// <summary>
    /// Cheap local guess: Unicode script first (CJK, Hangul, Thai, Arabic, Cyrillic, ...),
    /// then common-word counts for Latin text. Returns <see cref="UnknownLanguage"/> when unsure.
    /// </summary>
    public static string DetectLanguage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return UnknownLanguage;
        var sample = text.Length > 4000 ? text[..4000] : text;

        int han = 0, kana = 0, hangul = 0, thai = 0, arabic = 0, cyrillic = 0, devanagari = 0, latin = 0;
        foreach (var c in sample)
        {
            if (c is >= '一' and <= '鿿' or >= '㐀' and <= '䶿') han++;
            else if (c is >= '぀' and <= 'ヿ') kana++;
            else if (c is >= '가' and <= '힯' or >= 'ᄀ' and <= 'ᇿ') hangul++;
            else if (c is >= '฀' and <= '๿') thai++;
            else if (c is >= '؀' and <= 'ۿ') arabic++;
            else if (c is >= 'Ѐ' and <= 'ӿ') cyrillic++;
            else if (c is >= 'ऀ' and <= 'ॿ') devanagari++;
            else if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= 'À' and <= 'ɏ') latin++;
        }

        // Kana beside kanji means Japanese; kanji alone is Chinese.
        if (kana > 0 && kana + han >= latin / 4) return "Japanese";
        if (hangul > 0 && hangul >= latin / 4) return "Korean";
        if (han > 0 && han >= latin / 4) return "Chinese";
        var other = new[] { ("Thai", thai), ("Arabic", arabic), ("Russian", cyrillic), ("Hindi", devanagari) }
            .OrderByDescending(p => p.Item2).First();
        if (other.Item2 > 0 && other.Item2 >= latin / 2) return other.Item1;
        if (latin == 0) return UnknownLanguage;

        var words = sample.ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')', '[', ']'))
            .Where(w => w.Length > 0)
            .ToList();
        var best = LatinLanguages
            .Select(l => (l.Name, Hits: words.Count(w => l.Words.Contains(w))))
            .OrderByDescending(p => p.Hits)
            .First();
        // Fewer than 3 stop-words is a parts list or a table: do not guess.
        return best.Hits >= 3 ? best.Name : UnknownLanguage;
    }
}
