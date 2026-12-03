using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Shell;

/// <summary>
/// Catalog tools that open a Netie editor instead of running a job. The Video editor card opens the file in
/// peek's timeline editor (VideoEditSession + TimelineProject). A launcher has no runner, so the checks that run
/// every tool never start a window; its card is live whenever its engine is present. Pure, so it is testable.
/// </summary>
public static class ToolLaunchers
{
    public const string VideoEditor = "vid-editor";

    public static bool IsLauncher(string? toolId) => string.Equals(toolId, VideoEditor, StringComparison.Ordinal);

    /// <summary>A launcher's card is live when the only thing it lacks is a runner.</summary>
    public static bool IsLive(string toolId, ToolAvailability availability) =>
        availability.Available || (IsLauncher(toolId) && availability.Reason == UnavailableReason.NotBuilt);

    /// <summary>The Space argv that opens <paramref name="path"/> in its editor, one element per argument.</summary>
    public static string[] Arguments(string path) => new[] { "--edit", path };

    /// <summary>An open-file filter for a tool's accepted types, e.g. "Supported files|*.mp4;*.mov".</summary>
    public static string Filter(IReadOnlyList<string> acceptedTypes) =>
        acceptedTypes.Count == 0
            ? "All files|*.*"
            : "Supported files|" + string.Join(";", acceptedTypes.Select(t => "*" + t)) + "|All files|*.*";
}
