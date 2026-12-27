using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using NetieSpace.Apps.Bridge;
using NetieSpace.Apps.Md;
using NetieSpace.Apps.Pdf.WinRt;
using NetieSpace.Helpers;
using NetieSpace.Models;
using NetieSpace.Services;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;

namespace NetieSpace.Views;

/// <summary>
/// The peek's side of the reader page (Assets/markdown/reader.html): its presses, the original's pages, and the ways out
/// of Space: DropConvert (Read), AirGPT (ask, send) and Netie (send).
/// </summary>
public partial class PreviewWindow
{
    // ---- one line of news under the title

    private DispatcherTimer? _sayTimer;
    private Action? _sayAction;

    /// <summary>Shows one line, or hides it when <paramref name="text"/> is empty. A line with a button stays longer.</summary>
    private void Say(string text, string? button = null, Action? action = null)
    {
        _sayTimer?.Stop();
        _sayAction = action;
        PeekSayText.Text = text;
        PeekSayText.ToolTip = text.Length > 80 ? text : null;
        PeekSayRow.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PeekSayButton.Content = button;
        PeekSayButton.Visibility = button is null ? Visibility.Collapsed : Visibility.Visible;
        if (text.Length == 0 || text.EndsWith("...", StringComparison.Ordinal))
            return; // work in progress keeps its line until the outcome replaces it
        _sayTimer ??= NewSayTimer();
        _sayTimer.Interval = TimeSpan.FromSeconds(button is null ? 9 : 25);
        _sayTimer.Start();
    }

    private string _statusShown = "";

    /// <summary>A status message on the visible line. Clearing it hides only a line that status put there.</summary>
    private void ShowStatusLine(string text)
    {
        if (text.Length > 0)
        {
            _statusShown = text;
            Say(text);
        }
        else if (PeekSayText.Text == _statusShown && _statusShown.Length > 0)
            Say("");
    }

    private DispatcherTimer NewSayTimer()
    {
        var t = new DispatcherTimer();
        t.Tick += (_, _) => Say("");
        return t;
    }

    private void PeekSayClose_Click(object sender, RoutedEventArgs e) => Say("");

    private void PeekSayButton_Click(object sender, RoutedEventArgs e)
    {
        var action = _sayAction;
        Say("");
        action?.Invoke();
    }

    // ---- presses in the page

    private PdfDocument? _originalPdf;
    private string? _originalPath;
    private int _pageAsk;

    private void ForgetReader()
    {
        _originalPdf = null;
        _originalPath = null;
        _pageAsk++;
    }

    private void OnReaderMessage(string type, JsonElement root)
    {
        if (_content is not { Kind: PreviewKind.Markdown } doc)
            return;
        switch (type)
        {
            case "readerFile":
                // The page knows names and numbers; the path comes from the list this window made.
                if (doc.Files is { } files && root.TryGetProperty("index", out var i) && i.TryGetInt32(out var n) && n >= 0 && n < files.Items.Count)
                    _ = LoadFileAsync(files.Items[n].Path);
                break;
            case "readerPage":
                if (root.TryGetProperty("page", out var p) && p.TryGetInt32(out var page))
                    _ = SendOriginalPageAsync(doc, page);
                break;
            case "readerOriginal":
                if (ReaderPage.FindOriginal(doc.FilePath) is { } original)
                    _ = PushPreviewAsync(original);
                break;
            case "readerAsk":
                if (!_chatOpen)
                    OpenChatPanel();
                ChatPanel.FocusInput();
                break;
            case "readerSend":
                var to = root.TryGetProperty("to", out var t) ? t.GetString() : null;
                if (to == "airgpt")
                    _ = SendToAirGptAsync(doc.FilePath);
                else if (to == "netie")
                    _ = SendToNetieAsync(ReaderPage.FindOriginal(doc.FilePath) ?? doc.FilePath);
                break;
            case "readerCopy":
                if (root.TryGetProperty("text", out var text) && text.GetString() is { Length: > 0 } copy)
                    TrySetClipboardText(copy);
                break;
            case "readerLink":
                if (root.TryGetProperty("href", out var h))
                    FollowLink(doc, h.GetString() ?? "");
                break;
            case "readerZoom":
                var by = root.TryGetProperty("by", out var b) && b.TryGetInt32(out var step) ? step : 0;
                if (by == 0)
                    ZoomFitButton_Click(this, new RoutedEventArgs());
                else
                    AdjustZoom(by > 0 ? 0.15 : -0.15);
                break;
        }
    }

    private void FollowLink(PreviewContent doc, string href)
    {
        var link = MdLinks.Classify(href, IoPath.GetDirectoryName(doc.FilePath) ?? "");
        if (link.Kind == MdLinkKind.Markdown)
        {
            if (IoFile.Exists(link.Target))
                _ = PushPreviewAsync(link.Target);
            else
                Say("That file is not there: " + IoPath.GetFileName(link.Target));
        }
        else if (link.Kind == MdLinkKind.External)
        {
            // A document must not open the browser behind the reader's back: the address is shown first.
            Say(link.Target, "Open in browser", () => OpenInBrowser(link.Target));
        }
    }

    private void OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLogger.Warn("open link: " + ex.Message);
            Say("The browser did not open.");
        }
    }

    /// <summary>Draws one page of the original PDF for the pane on the right. Only the last page asked for is drawn.</summary>
    private async Task SendOriginalPageAsync(PreviewContent doc, int page)
    {
        var ask = ++_pageAsk;
        string? url = null, error = null;
        var pages = 0;
        try
        {
            var path = ReaderPage.FindOriginal(doc.FilePath);
            if (path is null || !path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                return;
            if (_originalPdf is null || !string.Equals(_originalPath, path, StringComparison.OrdinalIgnoreCase))
            {
                var opened = await WinPdfRender.OpenAsync(path, CancellationToken.None);
                if (ask != _pageAsk)
                    return;
                (_originalPdf, _originalPath) = (opened, path);
            }
            pages = (int)_originalPdf.PageCount;
            page = Math.Clamp(page, 1, Math.Max(1, pages));
            using var pdfPage = _originalPdf.GetPage((uint)page - 1);
            var width = 1200u;
            var height = (uint)Math.Clamp(Math.Round(width * pdfPage.Size.Height / Math.Max(1, pdfPage.Size.Width)), 1, 6000);
            using var stream = await WinPdfRender.RenderAsync(pdfPage, width, height, BitmapEncoder.PngEncoderId, page, path, CancellationToken.None);
            using var copy = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(copy);
            url = "data:image/png;base64," + Convert.ToBase64String(copy.GetBuffer(), 0, (int)copy.Length);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("reader original page: " + ex.Message);
            error = "This page could not be drawn. Open the original instead.";
        }
        if (ask == _pageAsk && ReferenceEquals(doc, _content))
            PreviewWebView.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "readerPage", page, pages, url, error }));
    }

    // ---- DropConvert: read a file as clean text

    private async void PeekToMarkdownButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryRequireFile(out var path))
            return;
        PeekToMarkdownButton.IsEnabled = false;
        try
        {
            var made = await Task.Run(() => ReaderPage.FindConverted(path, DropConvertClient.DefaultWatchFolder()));
            if (made is null)
            {
                Say("Reading " + IoPath.GetFileName(path) + " with DropConvert...");
                var said = await new DropConvertClient().ConvertFileAsync(path);
                made = said.StartsWith("Saved ", StringComparison.Ordinal) && IoFile.Exists(said["Saved ".Length..].Trim()) ? said["Saved ".Length..].Trim() : null;
                if (made is null)
                {
                    Say(said);
                    return;
                }
            }
            Say("");
            var target = made;
            if (string.Equals(_currentFilePath, path, StringComparison.OrdinalIgnoreCase))
                await PushPreviewAsync(target); // pushed, so Space goes back to the file itself
            else
                Say(IoPath.GetFileName(path) + " is ready to read.", "Open", () => _ = PushPreviewAsync(target));
        }
        catch (Exception ex)
        {
            AppLogger.Warn("read: " + ex.Message);
            Say("This file could not be read: " + ex.Message);
        }
        finally
        {
            PeekToMarkdownButton.IsEnabled = true;
        }
    }

    // ---- AirGPT on this PC

    /// <summary>Asked once while Space runs: AirGPT may use a cloud model, so the text can leave the PC through it.</summary>
    private bool _airGptAllowed;

    private bool AllowAirGpt(string what)
    {
        if (_airGptAllowed)
            return true;
        _airGptAllowed = MessageBox.Show(this,
            what + "\n\nAirGPT runs on this PC. If you picked a cloud model in AirGPT, that model sees the text.",
            "AirGPT", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        return _airGptAllowed;
    }

    private async void PeekSendAirGptButton_Click(object sender, RoutedEventArgs e)
    {
        if (TryRequireFile(out var path))
            await SendToAirGptAsync(path);
    }

    private async Task SendToAirGptAsync(string path)
    {
        if (!AllowAirGpt($"Send \"{IoPath.GetFileName(path)}\" to AirGPT?"))
            return;
        try
        {
            Say("Sending to AirGPT...");
            var url = AirGptDrop.ResolveBaseUrl(Environment.GetEnvironmentVariable("AIRGPT_URL"));
            var said = await LightShareService.SendToAirGptWithConfirmAsync(path, _ => true, url);
            var there = said is "Sent to AirGPT" or "Already in AirGPT";
            Say(said + ".", there ? "Open AirGPT" : null, there ? () => OpenInBrowser(url) : null);
        }
        catch (Exception ex)
        {
            Say("Not sent to AirGPT: " + ex.Message);
        }
    }

    /// <summary>
    /// The answer of the AirGPT on this PC, or null when it does not run or the person said no. A failure of AirGPT itself
    /// comes back as its own sentence, so the reason is seen and not replaced by "no AI is set up".
    /// </summary>
    private async Task<string?> AskAirGptAsync(PreviewContent content, string question, CancellationToken ct)
    {
        using var ask = new AirGptAsk(AirGptDrop.ResolveBaseUrl(Environment.GetEnvironmentVariable("AIRGPT_URL")));
        if (!await ask.IsUpAsync(ct) || !AllowAirGpt($"Ask AirGPT about \"{content.FileName}\"?"))
            return null;
        try
        {
            return await ask.AskAsync(content.FilePath, LocalSummaryService.ReadableText(content), question, ct);
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
    }

    // ---- Netie, on this PC or on the person's own server

    private string? _netieAllowed;

    private async void PeekSendNetieButton_Click(object sender, RoutedEventArgs e)
    {
        if (TryRequireFile(out var path))
            await SendToNetieAsync(path);
    }

    private async Task SendToNetieAsync(string path)
    {
        try
        {
            using var netie = new NetieDrop(NetieDrop.Resolve(UserPrefs.Read(NetieDrop.UrlKey), Environment.GetEnvironmentVariable(NetieDrop.UrlEnvName)));
            var server = netie.BaseUri.Authority;
            if (!netie.IsThisPc && _netieAllowed != server)
            {
                if (MessageBox.Show(this, $"Send \"{IoPath.GetFileName(path)}\" to your Netie at {server}?\n\nThe file leaves this PC.",
                        "Netie", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
                _netieAllowed = server;
            }
            Say("Sending to Netie...");
            var sent = await netie.SendAsync(path);
            if (sent.Page is { } page)
                Say(sent.Message, "Open Netie", () => OpenInBrowser(page));
            else if (!sent.Ok)
                Say(sent.Message, "Set the address", () => AskNetieAddress(path));
            else
                Say(sent.Message);
        }
        catch (ArgumentException ex)
        {
            Say(ex.Message, "Set the address", () => AskNetieAddress(path));
        }
    }

    private void AskNetieAddress(string path)
    {
        var text = PromptDialog.Ask(this, "Your Netie", "Paste the address of your Netie. Leave it empty for the one on this PC.", UserPrefs.Read(NetieDrop.UrlKey) ?? "");
        if (text is null)
            return;
        if (text.Length > 0)
        {
            if (!NetieDrop.TryParse(text, out var uri, out var error))
            {
                Say(error, "Set the address", () => AskNetieAddress(path));
                return;
            }
            text = uri.ToString();
        }
        UserPrefs.Write(NetieDrop.UrlKey, text);
        _ = SendToNetieAsync(path);
    }
}
