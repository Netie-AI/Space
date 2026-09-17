using System.Globalization;

namespace NetieSpace.Apps.Tools;

/// <summary>The independent apps of the Netie family. Each has its own window, identity and tool catalog.</summary>
public enum NetieApp
{
    Pdf,
    Image,
    Video
}

public enum OptionKind
{
    Choice,
    Integer,
    Number,
    Text,
    Password,
    Toggle,
    Color,
    Pages,
    Position,
    File,
    Time
}

public sealed record OptionChoice(string Value, string Label);

/// <summary>One user-facing setting of a tool. The shell renders it; the engine reads it by <see cref="Key"/>.</summary>
public sealed record ToolOption(string Key, string Label, OptionKind Kind)
{
    public string? Default { get; init; }
    public IReadOnlyList<OptionChoice> Choices { get; init; } = Array.Empty<OptionChoice>();
    public double Min { get; init; } = double.MinValue;
    public double Max { get; init; } = double.MaxValue;
    public double Step { get; init; } = 1;
    public string? Unit { get; init; }

    /// <summary>Show only when another option matches: "key=value" or "key=a|b".</summary>
    public string? ShowWhen { get; init; }

    /// <summary>Accepted extensions for <see cref="OptionKind.File"/> (".png").</summary>
    public IReadOnlyList<string> FileExtensions { get; init; } = Array.Empty<string>();

    public static OptionChoice C(string value, string label) => new(value, label);

    public bool IsVisible(IReadOnlyDictionary<string, string> values)
    {
        if (string.IsNullOrWhiteSpace(ShowWhen))
            return true;
        var eq = ShowWhen.IndexOf('=');
        if (eq <= 0)
            return true;
        var key = ShowWhen[..eq];
        var allowed = ShowWhen[(eq + 1)..].Split('|');
        return values.TryGetValue(key, out var v) && allowed.Contains(v, StringComparer.OrdinalIgnoreCase);
    }
}

public sealed record ToolAvailability(bool Ok, string? Reason = null)
{
    public static readonly ToolAvailability Yes = new(true);
    public static ToolAvailability No(string reason) => new(false, reason);
}

public sealed record ToolProgress(double Fraction, string? Status = null);

/// <summary>Everything a tool run gets: inputs, option values, where to write, progress and cancel.</summary>
public sealed class ToolContext
{
    private readonly Dictionary<string, string> _options;

    public ToolContext(
        IReadOnlyList<string> inputs,
        IReadOnlyDictionary<string, string>? options,
        string outputDirectory,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellation = default)
    {
        Inputs = inputs;
        _options = new Dictionary<string, string>(options ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        OutputDirectory = outputDirectory;
        Progress = progress;
        Cancellation = cancellation;
        IoDirectory.CreateDirectory(outputDirectory);
    }

    public IReadOnlyList<string> Inputs { get; }
    public IReadOnlyDictionary<string, string> Options => _options;
    public string OutputDirectory { get; }
    public IProgress<ToolProgress>? Progress { get; }
    public CancellationToken Cancellation { get; }

    public string Get(string key, string fallback = "") =>
        _options.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : fallback;

    public int GetInt(string key, int fallback) =>
        int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public double GetDouble(string key, double fallback) =>
        double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public bool GetBool(string key, bool fallback = false)
    {
        var v = Get(key);
        if (v.Length == 0)
            return fallback;
        return v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1" ||
               v.Equals("yes", StringComparison.OrdinalIgnoreCase) || v.Equals("on", StringComparison.OrdinalIgnoreCase);
    }

    public void Report(double fraction, string? status = null) =>
        Progress?.Report(new ToolProgress(Math.Clamp(fraction, 0, 1), status));

    /// <summary>A new file in the output folder named after the source: "report-compressed.pdf". Never overwrites.</summary>
    public string OutputFor(string sourcePath, string suffix, string extension)
    {
        var stem = IoPath.GetFileNameWithoutExtension(sourcePath);
        var ext = extension.StartsWith('.') ? extension : "." + extension;
        var name = string.IsNullOrWhiteSpace(suffix) ? stem + ext : $"{stem}-{suffix}{ext}";
        return Unique(IoPath.Combine(OutputDirectory, name));
    }

    /// <summary>A new file in the output folder with this exact name, numbered if it already exists.</summary>
    public string OutputNamed(string fileName) => Unique(IoPath.Combine(OutputDirectory, fileName));

    public static string Unique(string path)
    {
        if (!IoFile.Exists(path) && !IoDirectory.Exists(path))
            return path;
        var dir = IoPath.GetDirectoryName(path) ?? "";
        var stem = IoPath.GetFileNameWithoutExtension(path);
        var ext = IoPath.GetExtension(path);
        for (var i = 2; i < 10000; i++)
        {
            var candidate = IoPath.Combine(dir, $"{stem} ({i}){ext}");
            if (!IoFile.Exists(candidate) && !IoDirectory.Exists(candidate))
                return candidate;
        }
        return IoPath.Combine(dir, $"{stem}-{Guid.NewGuid():N}{ext}");
    }
}

public sealed record ToolResult(bool Ok, IReadOnlyList<string> Outputs, string? Summary = null, string? Error = null)
{
    public static ToolResult Success(IReadOnlyList<string> outputs, string? summary = null) => new(true, outputs, summary);
    public static ToolResult Success(string output, string? summary = null) => new(true, new[] { output }, summary);
    public static ToolResult Fail(string error) => new(false, Array.Empty<string>(), null, error);
}

/// <summary>
/// A tool in an app's catalog. Batch tools run <see cref="Run"/>; editor tools open an editing surface instead.
/// Name and Verb are UI labels (1-3 words). Summary is a tooltip (6 words max), never an instruction.
/// </summary>
public sealed record ToolDefinition
{
    public required string Id { get; init; }
    public required NetieApp App { get; init; }
    public required string Category { get; init; }
    public required string Name { get; init; }
    public required string Verb { get; init; }

    /// <summary>Segoe Fluent Icons code point, e.g. "\uE8A5".</summary>
    public required string Glyph { get; init; }

    public string Summary { get; init; } = "";

    /// <summary>Accepted input extensions (".pdf"). Empty = no file input (e.g. HTML from a URL).</summary>
    public IReadOnlyList<string> Accepts { get; init; } = Array.Empty<string>();

    public int MinFiles { get; init; } = 1;
    public int MaxFiles { get; init; } = 1;
    public IReadOnlyList<ToolOption> Options { get; init; } = Array.Empty<ToolOption>();

    public Func<ToolContext, Task<ToolResult>>? Run { get; init; }

    /// <summary>What actually does the work, and under what licence. Read by the shipping licence gate.</summary>
    public required ToolEngine Engine { get; init; }

    /// <summary>Says whether this tool can run here, and if not, why - in the words a person reads.</summary>
    public Func<ToolAvailability> Availability { get; init; } = () => ToolAvailability.Yes;

    /// <summary>Set when an absent engine can be fetched. The person confirms source and size first.</summary>
    public InstallOffer? Install { get; init; }

    /// <summary>True when running this tool sends content off the PC (disclose first).</summary>
    public bool SendsContentOffThisPc { get; init; }

    /// <summary>Opens an editing surface instead of producing files: "pdf-workbench", "photo-editor", "video-timeline".</summary>
    public string? Editor { get; init; }

    public bool IsEditor => Editor is not null;

    public bool AcceptsFile(string path) =>
        Accepts.Count == 0 || Accepts.Contains(IoPath.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}

/// <summary>Runs a tool with the checks every surface needs (inputs, availability, real outputs).</summary>
public static class ToolRunner
{
    public static async Task<ToolResult> RunAsync(ToolDefinition tool, ToolContext ctx)
    {
        if (tool.Run is null)
            return ToolResult.Fail($"{tool.Name} opens an editor and has no batch run.");

        var availability = SafeAvailability(tool);
        if (!availability.Ok)
            return ToolResult.Fail(availability.Reason ?? $"{tool.Name} is not available on this PC.");

        if (ctx.Inputs.Count < tool.MinFiles)
            return ToolResult.Fail(tool.MinFiles == 1 ? "Add a file." : $"Add at least {tool.MinFiles} files.");
        if (ctx.Inputs.Count > tool.MaxFiles)
            return ToolResult.Fail($"{tool.Name} takes up to {tool.MaxFiles} file(s).");

        foreach (var input in ctx.Inputs)
        {
            if (!IoFile.Exists(input))
                return ToolResult.Fail($"File not found: {input}");
            if (!tool.AcceptsFile(input))
                return ToolResult.Fail($"{IoPath.GetFileName(input)} is not a supported file for {tool.Name}.");
        }

        ToolResult result;
        try
        {
            result = await tool.Run(ctx).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return ToolResult.Fail("Cancelled.");
        }
        catch (Exception ex)
        {
            return ToolResult.Fail(ex.GetBaseException().Message);
        }

        if (!result.Ok)
            return result;

        // A success with no real file is a lie (R-0011): fail loudly instead.
        var missing = result.Outputs.Where(o => !(IoFile.Exists(o) && new System.IO.FileInfo(o).Length > 0) && !IoDirectory.Exists(o)).ToList();
        if (result.Outputs.Count == 0 || missing.Count > 0)
            return ToolResult.Fail(result.Outputs.Count == 0
                ? $"{tool.Name} finished without writing a file."
                : $"{tool.Name} did not write {IoPath.GetFileName(missing[0])}.");

        ctx.Report(1);
        return result;
    }

    public static ToolAvailability SafeAvailability(ToolDefinition tool)
    {
        try
        {
            return tool.Availability();
        }
        catch (Exception ex)
        {
            return ToolAvailability.No(ex.GetBaseException().Message);
        }
    }
}
