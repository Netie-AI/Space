using System.Diagnostics;
#if WINDOWS
using System.Windows;
using System.Windows.Media.Imaging;
#endif
using NetieSpace.Apps.Shell;
using NetieSpace.Helpers;
using NetieSpace.Services;

namespace NetieSpace.Apps.Bridge;

/// <summary>Lightweight share: clipboard, AirGPT drop, DropConvert to Markdown.</summary>
public static class LightShareService
{
    static readonly HashSet<string> ImageClipboardExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif"
    };

    static readonly HashSet<string> MarkdownSourceExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".png", ".webp", ".docx", ".xlsx", ".pptx", ".html", ".htm"
    };

    public static bool CanConvertToMarkdown(string? path) =>
        !string.IsNullOrWhiteSpace(path) && MarkdownSourceExts.Contains(IoPath.GetExtension(path));

    public static void CopyOutputToClipboard(IReadOnlyList<string> paths)
    {
#if WINDOWS
        if (paths.Count == 0)
            return;
        var files = new System.Collections.Specialized.StringCollection();
        foreach (var p in paths)
        {
            if (IoFile.Exists(p))
                files.Add(p);
        }
        if (files.Count == 0)
            return;

        if (paths.Count == 1)
        {
            var one = paths[0];
            var ext = IoPath.GetExtension(one);
            if (ImageClipboardExts.Contains(ext))
            {
                try
                {
                    using var stream = IoFile.OpenRead(one);
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames[0];
                    var bitmap = new WriteableBitmap(frame);
                    bitmap.Freeze();
                    var data = new DataObject();
                    data.SetFileDropList(files);
                    data.SetImage(bitmap);
                    Clipboard.SetDataObject(data, true);
                    return;
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("clipboard image copy: " + ex.Message);
                }
            }
        }

        try
        {
            Clipboard.SetFileDropList(files);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("clipboard file drop: " + ex.Message);
        }
#endif
    }

    public static async Task<string> SendToAirGptWithConfirmAsync(
        string path,
        Func<string, bool> confirmLocalSend,
        string? baseUrl = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !IoFile.Exists(path))
            return "File is not on disk.";
        var fileName = IoPath.GetFileName(path);
        if (!confirmLocalSend("Send '" + fileName + "' to AirGPT on this PC (127.0.0.1)?"))
            return "Send cancelled.";

        using var drop = new AirGptDrop(baseUrl);
        var result = await drop.SendAsync(path, cancel: ct).ConfigureAwait(false);
        return result.Status switch
        {
            DropStatus.Sent => "Sent to AirGPT",
            DropStatus.Duplicate => "Already in AirGPT",
            DropStatus.NotRunning => LocalAppPresence.AirGptDown(drop.Port),
            DropStatus.TooLarge => "File is too large for AirGPT",
            DropStatus.FileMissing => "File is not on disk.",
            DropStatus.Refused => string.IsNullOrWhiteSpace(result.Message)
                ? "AirGPT did not accept the file"
                : result.Message,
            _ => "AirGPT did not accept the file"
        };
    }

    public static async Task<string> ConvertToMarkdownAsync(
        string path,
        DropConvertClient? client = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !IoFile.Exists(path))
            return "File is not on disk.";
        client ??= new DropConvertClient();
        var msg = await client.ConvertFileAsync(path, wait: null, watchDir: null, ct).ConfigureAwait(false);
        if (!msg.StartsWith("Saved ", StringComparison.Ordinal))
            return msg;
        var mdPath = msg["Saved ".Length..].Trim();
        if (!IoFile.Exists(mdPath))
            return msg;
        try
        {
            var exe = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(exe) ||
                !IoPath.GetFileNameWithoutExtension(exe).Equals("NetieSpace", StringComparison.OrdinalIgnoreCase))
                return msg;
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            psi.ArgumentList.Add("--app");
            psi.ArgumentList.Add(AppIdentity.Md.Key);
            psi.ArgumentList.Add("--open");
            psi.ArgumentList.Add(mdPath);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("open Netie MD: " + ex.Message);
        }
        return msg;
    }
}