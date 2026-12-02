using System.Globalization;
using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Shell;

public enum OptionControl { ComboBox, NumberBox, CheckBox, TextBox, FileBrowse, GridCombo }

public sealed record OptionDescriptor(
    string Key,
    OptionControl Control,
    string Label,
    string Default,
    IReadOnlyList<string> Choices,
    int? Min,
    int? Max,
    string? ShowWhen = null,
    bool Compact = false);

public sealed record FilesCheck(bool Ok, string? Message);

/// <summary>
/// Every decision of the tool page, from a <see cref="RegisteredTool"/>. No WPF: the view only
/// instantiates controls from these descriptors and forwards clicks.
/// </summary>
public sealed class ToolPageModel
{
    public static readonly IReadOnlyList<string> GridChoices = new[]
    {
        "top-left", "top-center", "top-right",
        "middle-left", "middle-center", "middle-right",
        "bottom-left", "bottom-center", "bottom-right",
    };

    private readonly RegisteredTool _tool;

    public ToolPageModel(RegisteredTool tool)
    {
        _tool = tool;
        Options = tool.Entry.Options.Select(Describe).ToList();
    }

    public string ToolId => _tool.Entry.Id;
    public string Name => _tool.Entry.Name;
    /// <summary>The action button text: the entry's verb, verbatim.</summary>
    public string ActionLabel => _tool.Entry.Verb;
    public bool Available => _tool.Availability.Available && _tool.Runner is not null;
    public RegisteredTool Tool => _tool;
    public IReadOnlyList<OptionDescriptor> Options { get; }
    public bool AllowMultiple => _tool.Entry.MaxFiles > 1;
    public int MinFiles => _tool.Entry.MinFiles;
    public int MaxFiles => _tool.Entry.MaxFiles;

    /// <summary>The registry's reason, verbatim; null when the tool is available.</summary>
    public string? UnavailableLine => Available ? null : _tool.Availability.Text;

    /// <summary>Source and size of the confirm-to-install offer; only for an unavailable tool that has one.</summary>
    public string? InstallOfferLine =>
        Available || _tool.Entry.InstallOffer is not { } o
            ? null
            : $"{o.SourceUrl} ({FormatSize(o.SizeBytes)})";

    /// <summary>The action is live only for an available tool with a valid file list.</summary>
    public bool ActionEnabled(IReadOnlyList<string> files) => Available && ValidateFiles(files).Ok;

    /// <summary>Delegates to the runner's own validation so the page can never disagree with it.</summary>
    public FilesCheck ValidateFiles(IReadOnlyList<string> files)
    {
        var msg = ToolRunner.Validate(
            _tool.Entry,
            new ToolRequest(files, "out", new Dictionary<string, string>()),
            out _);
        return new FilesCheck(msg is null, msg);
    }

    /// <summary>OpenFileDialog filter: the accepted types, or every file.</summary>
    public string BrowseFilter()
    {
        var types = _tool.Entry.AcceptedTypes
            .Select(t => t.Trim().TrimStart('.').ToLowerInvariant())
            .Where(t => t.Length > 0)
            .ToList();
        return types.Count == 0
            ? "All files|*.*"
            : "Supported files|" + string.Join(";", types.Select(t => "*." + t));
    }

    /// <summary>True when the extension of <paramref name="path"/> is one the tool accepts.</summary>
    public bool Accepts(string path)
    {
        var accepted = _tool.Entry.AcceptedTypes;
        return accepted.Count == 0
            || accepted.Contains(IoPath.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Adds <paramref name="added"/> after <paramref name="current"/>, one row per path.</summary>
    public static IReadOnlyList<string> MergeFiles(IReadOnlyList<string> current, IEnumerable<string> added)
    {
        var list = current.ToList();
        foreach (var f in added)
            if (!string.IsNullOrWhiteSpace(f) && !list.Contains(f, StringComparer.OrdinalIgnoreCase))
                list.Add(f);
        return list;
    }

    /// <summary>Outputs go beside the first input.</summary>
    public static string DefaultOutDir(IReadOnlyList<string> files) =>
        files.Count > 0 ? IoPath.GetDirectoryName(IoPath.GetFullPath(files[0])) ?? "" : "";

    /// <summary>Blank values are left out so the entry's defaults apply; booleans are always sent.</summary>
    public ToolRequest BuildRequest(IReadOnlyList<string> files, string outDir, IReadOnlyDictionary<string, string> values)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var o in Options)
        {
            if (!values.TryGetValue(o.Key, out var v))
                continue;
            if (string.IsNullOrWhiteSpace(v) && o.Control != OptionControl.CheckBox)
                continue;
            options[o.Key] = v.Trim();
        }
        return new ToolRequest(files, outDir, options);
    }

    /// <summary>Success: where the output is. Failure: the runner's message, verbatim.</summary>
    public static string ResultLine(ToolResult r)
    {
        if (r.Ok)
        {
            if (r.Outputs.Count == 1)
                return "Done: " + r.Outputs[0];
            var dir = IoPath.GetDirectoryName(r.Outputs[0]) ?? "";
            return $"Done: {r.Outputs.Count} files in {dir}";
        }
        return r.Error ?? r.Reason ?? "failed";
    }

    public static string? PrimaryOutput(ToolResult r) => r.Ok && r.Outputs.Count > 0 ? r.Outputs[0] : null;

    /// <summary>Arguments for explorer.exe so the file is selected, not its folder opened.</summary>
    public static string ExplorerSelectArguments(string path) => $"/select,\"{path}\"";

    public static string FormatSize(long bytes)
    {
        var inv = CultureInfo.InvariantCulture;
        if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.#", inv) + " GB";
        if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0.#", inv) + " MB";
        if (bytes >= 1L << 10) return (bytes / (double)(1L << 10)).ToString("0.#", inv) + " KB";
        return bytes.ToString(inv) + " B";
    }

    private static OptionDescriptor Describe(ToolOption o)
    {
        var (control, choices) = o.Kind switch
        {
            ToolOptionKind.Choice => (OptionControl.ComboBox, o.Choices ?? Array.Empty<string>()),
            ToolOptionKind.Int => (OptionControl.NumberBox, Array.Empty<string>()),
            ToolOptionKind.Percent => (OptionControl.NumberBox, Array.Empty<string>()),
            ToolOptionKind.Bool => (OptionControl.CheckBox, Array.Empty<string>()),
            ToolOptionKind.File => (OptionControl.FileBrowse, Array.Empty<string>()),
            ToolOptionKind.Grid => (OptionControl.GridCombo, o.Choices is { Count: > 0 } ? o.Choices : GridChoices),
            _ => (OptionControl.TextBox, Array.Empty<string>()),
        };

        var min = o.Min;
        var max = o.Max;
        if (o.Kind == ToolOptionKind.Percent)
        {
            min ??= 0;
            max ??= 100;
        }

        var def = o.Default ?? o.Kind switch
        {
            ToolOptionKind.Bool => "false",
            ToolOptionKind.Choice or ToolOptionKind.Grid => choices.Count > 0 ? choices[0] : "",
            _ => "",
        };
        var compact = control == OptionControl.NumberBox || o.Kind == ToolOptionKind.Color;
        return new OptionDescriptor(o.Key, control, o.Label, def, choices, min, max, o.ShowWhen, compact);
    }

    /// <summary>True when <paramref name="showWhen"/> is empty or the named option currently matches.</summary>
    public static bool IsShown(string? showWhen, IReadOnlyDictionary<string, string> values)
    {
        if (string.IsNullOrEmpty(showWhen))
            return true;
        var eq = showWhen.IndexOf('=');
        if (eq <= 0)
            return true;
        var key = showWhen.Substring(0, eq);
        values.TryGetValue(key, out var current);
        var allowed = showWhen.Substring(eq + 1).Split('|');
        return allowed.Any(a => string.Equals(a, current, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Person-facing label for a stored choice. The value sent to the runner stays unchanged.</summary>
    public static string ChoiceLabel(string value)
    {
        if (value == "n") return "1, 2, 3";
        if (value == "page-n") return "Page 1";
        if (value == "n-of-total") return "1 of 5";
        if (value == "image") return "Picture";
        if (value.Length > 0 && value.All(char.IsDigit)) return value;
        var parts = value.Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? value : string.Join(" ", parts.Select(FormatChoiceToken));
    }

    /// <summary>Short line for a tile or an unavailable page. The registry text stays on the tooltip.</summary>
    public static string FriendlyReason(string registryText)
    {
        if (registryText.StartsWith(ToolAvailabilityRules.PrefixEngineMissing, StringComparison.Ordinal))
        {
            var detail = registryText.Substring(ToolAvailabilityRules.PrefixEngineMissing.Length).Trim();
            return "Needs " + PersonName(detail);
        }
        if (registryText.StartsWith(ToolAvailabilityRules.PrefixLicence, StringComparison.Ordinal))
            return "Not included";
        if (registryText == ToolAvailabilityRules.TextNotBuilt)
            return "Not in this version";
        if (registryText == ToolAvailabilityRules.TextNeedsDisclose)
            return "Not available yet";
        if (registryText == ToolAvailabilityRules.TextCloudOnly)
            return "Needs an internet service";
        return registryText;
    }

    private static string PersonName(string detail) => detail switch
    {
        "Word COM" => "Microsoft Word",
        "Excel COM" => "Microsoft Excel",
        "PowerPoint COM" => "Microsoft PowerPoint",
        "Ghostscript" or "gs" => "Ghostscript",
        "rembg" => "the background remover",
        "whisper.cpp" => "Whisper",
        "WebView2 runtime" => "WebView2",
        "Windows 10 1809 or later" => "a newer Windows",
        "cloud service" => "an internet service",
        "Real-ESRGAN (ONNX Runtime)" => "the Real-ESRGAN model",
        "PyMuPDF" or "pymupdf4llm" => "an engine this app does not ship",
        _ => detail,
    };

    private static readonly HashSet<string> UpperTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "jpg", "jpeg", "png", "gif", "bmp", "tif", "tiff", "webp", "heic", "svg", "ico",
        "mp3", "mp4", "avi", "mov", "webm", "wmv", "mkv", "wav", "m4a", "aac", "flac", "ogg",
        "pdf", "dpi", "3gp",
    };

    private static string FormatChoiceToken(string token)
    {
        if (token.Equals("a4", StringComparison.OrdinalIgnoreCase)) return "A4";
        if (UpperTokens.Contains(token)) return token.ToUpperInvariant();
        if (token.All(char.IsDigit)) return token;
        if (token.Length == 1) return token.ToUpperInvariant();
        return char.ToUpperInvariant(token[0]) + token.Substring(1).ToLowerInvariant();
    }
}
