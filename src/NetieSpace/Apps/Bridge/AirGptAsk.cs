using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace NetieSpace.Apps.Bridge;

/// <summary>
/// Asks the AirGPT that runs on this PC, so Space can answer about a file without a key of its own: AirGPT's models,
/// local ones included, do the work. It makes what a person would make by hand there: a chat named after the file
/// (<c>POST /api/sessions</c>), the file's text attached to it (<c>/api/messages</c>) and the question
/// (<c>/api/chat/stream</c>). So the chat goes on in AirGPT or on the phone. The text is attached and not pasted, because
/// AirGPT reads only the first 6,000 characters of a message. Loopback only, as <see cref="AirGptDrop"/>.
/// </summary>
public sealed class AirGptAsk : IDisposable
{
    /// <summary>One AirGPT chat per file while Space runs, so a second question knows the first.</summary>
    private static readonly ConcurrentDictionary<string, (long Chat, long[] Files)> Chats = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>AirGPT reads 12,000 characters of one file and 30,000 of all files of a question (ai_engine.ATTACH_MAX_CHARS_*).</summary>
    public const int PartChars = 11_900;
    public const int MaxChars = 29_500;

    private readonly HttpClient _http;
    private readonly Uri _base;

    public AirGptAsk(string? baseUrl = null, HttpMessageHandler? handler = null)
    {
        if (!AirGptDrop.TryParseBaseUrl(baseUrl ?? AirGptDrop.DefaultUrl, out var uri, out _, out var error))
            throw new ArgumentException(error, nameof(baseUrl));
        _base = uri;
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(2) })
        { Timeout = Timeout.InfiniteTimeSpan };
    }

    public async Task<bool> IsUpAsync(CancellationToken ct = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            using var r = await _http.GetAsync(new Uri(_base, "/api/health"), limit.Token).ConfigureAwait(false);
            // DropConvert once lived on this port, so a 200 alone does not prove who answers.
            return r.IsSuccessStatusCode && (await r.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false)).Contains("airgpt", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }

    /// <param name="fileText">The words of the file as Space read them. Empty: the question goes alone.</param>
    /// <returns>The answer. Throws <see cref="InvalidOperationException"/> with a plain sentence when there is none.</returns>
    public async Task<string> AskAsync(string filePath, string fileText, string question, CancellationToken ct = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            if (!Chats.TryGetValue(filePath, out var known))
                known = Chats[filePath] = await OpenChatAsync(IoPath.GetFileName(filePath), fileText, limit.Token).ConfigureAwait(false);

            var json = JsonSerializer.Serialize(new { text = question, session_id = known.Chat, attachment_ids = known.Files });
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_base, "/api/chat/stream")) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(ErrorOf(await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false)) ?? $"AirGPT did not answer ({(int)response.StatusCode}).");
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false), Encoding.UTF8);
            var answer = await ReadAnswerAsync(reader, limit.Token).ConfigureAwait(false);
            return fileText.Length > MaxChars
                ? answer + $"\n\n(AirGPT read the first {MaxChars:N0} of {fileText.Length:N0} characters of this file.)"
                : answer;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("AirGPT took longer than 5 minutes.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new InvalidOperationException("The connection to AirGPT broke. The answer may still be in AirGPT.");
        }
    }

    /// <summary>The start of a text in parts AirGPT reads whole, cut at a line end where there is one.</summary>
    internal static List<string> Parts(string text)
    {
        var left = text.Length > MaxChars ? text[..MaxChars] : text;
        var parts = new List<string>();
        while (left.Length > PartChars)
        {
            var at = left.LastIndexOf('\n', PartChars - 1);
            if (at < PartChars / 2)
                at = PartChars - (char.IsHighSurrogate(left[PartChars - 1]) ? 2 : 1);
            parts.Add(left[..(at + 1)]);
            left = left[(at + 1)..];
        }
        if (left.Trim().Length > 0)
            parts.Add(left);
        return parts;
    }

    private async Task<(long Chat, long[] Files)> OpenChatAsync(string fileName, string fileText, CancellationToken ct)
    {
        using var made = await SendAsync("/api/sessions", new StringContent(JsonSerializer.Serialize(new { title = fileName }), Encoding.UTF8, "application/json"), ct).ConfigureAwait(false);
        var chat = Id(made.RootElement, "session") ?? throw new InvalidOperationException("AirGPT did not open a chat.");
        var parts = Parts(fileText);
        var ids = new List<long>();
        for (var i = 0; i < parts.Count; i++)
        {
            // The name in the header stays plain ASCII; the chat's title carries the real one.
            var name = AsciiName(fileName) + (parts.Count > 1 ? $" part {i + 1} of {parts.Count}" : "") + ".md";
            var form = new MultipartFormDataContent
            {
                { new StringContent(chat.ToString(System.Globalization.CultureInfo.InvariantCulture)), "\"session_id\"" },
                { new StringContent("1"), "\"no_ai\"" },
                { new StringContent(AirGptDrop.DeviceName), "\"device_name\"" },
                { new ByteArrayContent(Encoding.UTF8.GetBytes(parts[i])), "\"file\"", "\"" + name + "\"" },
            };
            using var sent = await SendAsync("/api/messages", form, ct).ConfigureAwait(false);
            ids.Add(Id(sent.RootElement, "message") ?? throw new InvalidOperationException("AirGPT did not take the file's text."));
        }
        return (chat, ids.ToArray());
    }

    private async Task<JsonDocument> SendAsync(string path, HttpContent content, CancellationToken ct)
    {
        using (content)
        {
            using var r = await _http.PostAsync(new Uri(_base, path), content, ct).ConfigureAwait(false);
            var body = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!r.IsSuccessStatusCode)
                throw new InvalidOperationException(ErrorOf(body) ?? $"AirGPT refused ({(int)r.StatusCode}).");
            try { return JsonDocument.Parse(body); }
            catch (JsonException) { throw new InvalidOperationException("AirGPT sent an answer Space cannot read."); }
        }
    }

    internal static string AsciiName(string name)
    {
        var s = new string(IoPath.GetFileNameWithoutExtension(name).Select(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' ? c : '_').ToArray()).Trim(' ', '.');
        return s.Trim('_').Length == 0 ? "file" : s.Length <= 80 ? s : s[..80];
    }

    private static long? Id(JsonElement root, string part)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return null;
        var from = root.TryGetProperty(part, out var inner) && inner.ValueKind == JsonValueKind.Object ? inner : root;
        return from.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var n) && n > 0 ? n : null;
    }

    /// <summary>
    /// Reads AirGPT's event stream: <c>token</c> pieces, then <c>done</c> with the whole answer. A stream that stops
    /// without <c>done</c> is an error, never a shorter answer that looks finished.
    /// </summary>
    internal static async Task<string> ReadAnswerAsync(TextReader reader, CancellationToken ct)
    {
        var text = new StringBuilder();
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal))
                continue;
            JsonDocument doc;
            try { doc = JsonDocument.Parse(line.AsMemory(5)); }
            catch (JsonException) { continue; }
            using (doc)
            {
                var e = doc.RootElement;
                if (e.ValueKind != JsonValueKind.Object)
                    continue;
                switch (Str(e, "type"))
                {
                    case "token":
                        text.Append(Str(e, "text"));
                        break;
                    case "error":
                        throw new InvalidOperationException(Str(e, "error") ?? Str(e, "text") ?? "AirGPT could not answer.");
                    case "done":
                        var whole = Str(e, "analysis");
                        var answer = string.IsNullOrWhiteSpace(whole) ? text.ToString() : whole;
                        return answer.Trim().Length > 0 ? answer.Trim() : throw new InvalidOperationException("AirGPT sent an empty answer.");
                }
            }
        }
        throw new InvalidOperationException("AirGPT stopped before the answer was finished.");
    }

    private static string? ErrorOf(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Str(doc.RootElement, "error") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public void Dispose() => _http.Dispose();
}
