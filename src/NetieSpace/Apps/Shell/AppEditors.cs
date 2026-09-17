using NetieSpace.Helpers;

namespace NetieSpace.Apps.Shell;

/// <summary>
/// An editing surface a tool can open (the PDF workbench, the photo editor, the video timeline).
/// An app folder ships its own by implementing this; until it does, the file opens in the Quick Look app.
/// </summary>
public interface IEditorSurface
{
    /// <summary>Matches ToolDefinition.Editor, e.g. "photo-editor".</summary>
    string Key { get; }

    void Open(string path);
}

public static class AppEditors
{
    private static readonly Lazy<IReadOnlyList<IEditorSurface>> Surfaces = new(() =>
        typeof(AppEditors).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsInterface && typeof(IEditorSurface).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null)
            .Select(t => (IEditorSurface)Activator.CreateInstance(t)!)
            .ToList());

    public static void Open(string key, string path)
    {
        var surface = Surfaces.Value.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
        if (surface is not null)
        {
            surface.Open(path);
            return;
        }

        // No in-app surface for this key yet: hand the file to the Quick Look app, which owns the workbench.
        AppLogger.Info($"Editor '{key}' has no surface in this build; opening {IoPath.GetFileName(path)} in Netie Space.");
        if (key.Equals("pdf-workbench", StringComparison.OrdinalIgnoreCase) || key.Equals("video-timeline", StringComparison.OrdinalIgnoreCase))
            AppHost.OpenInWorkbench(path);
        else
            AppHost.OpenInPreview(path);
    }
}
