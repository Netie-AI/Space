using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using NetieSpace.Helpers;
using NetieSpace.Models;

namespace NetieSpace.Services;

/// <summary>
/// Peek of a <c>.zip</c> or <c>.skill</c>: the entry list and, for a skill, its SKILL.md. The archive is
/// untrusted. Nothing is extracted or run, bytes read are capped whatever the headers claim, and the page
/// has no scripts, no remote loads and no links that leave it. The kind is Html, which the peek cannot
/// edit unless the file is .html, so autosave never writes over the archive.
/// </summary>
public static class ArchivePreview
{
    public const int MaxListed = 500;
    public const int MaxSkillBytes = 256 * 1024;

    /// <summary>Most bytes ever read from the archive: its directory plus the one file shown.</summary>
    public const long MaxReadBytes = 8 * 1024 * 1024;

    private const int MaxNameChars = 200;

    // No raw HTML, and no extension that lets a document add attributes or embeds.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UsePipeTables()
        .UseTaskLists()
        .UseEmphasisExtras()
        .UseAutoIdentifiers()
        .UseAutoLinks()
        .Build();

    public static bool IsArchive(string? path) =>
        IoPath.GetExtension(path ?? "").ToLowerInvariant() is ".zip" or ".skill";

    public static PreviewContent Build(string path, long maxReadBytes = MaxReadBytes)
    {
        var name = IoPath.GetFileName(path);
        long size = 0;
        var body = new StringBuilder();
        var raw = new StringBuilder();
        CappedStream? capped = null;

        void Note(string sentence)
        {
            body.Append("<p class='note'>").Append(E(sentence)).Append("</p>");
            raw.AppendLine(sentence);
        }

        try
        {
            size = new FileInfo(path).Length;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var locked = HasEncryptedEntry(file, maxReadBytes);
            file.Position = 0;
            capped = new CappedStream(file, maxReadBytes);
            using var zip = new ZipArchive(capped, ZipArchiveMode.Read);
            var entries = zip.Entries;

            var skill = entries
                .Where(e => IsSkillFile(e.FullName))
                .OrderBy(e => e.FullName.Length)
                .ThenBy(e => e.FullName, StringComparer.Ordinal)
                .FirstOrDefault();

            if (locked)
                Note("This archive is password protected, so the files inside it cannot be shown.");
            else if (skill is not null)
                AppendSkill(skill, body, raw, Note);
            else if (IoPath.GetExtension(path).Equals(".skill", StringComparison.OrdinalIgnoreCase))
                Note("This skill has no SKILL.md file.");

            if (entries.Count == 0)
                Note("This archive is empty.");
            else
                AppendList(entries, body, raw);
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"archive peek failed for {name}: {ex.GetType().Name}: {ex.Message}");
            Note(capped?.Exceeded == true
                ? "This archive holds too much to list here."
                : ex is InvalidDataException
                    ? "This archive could not be opened. It is damaged, incomplete or password protected."
                    : "This archive could not be read.");
        }

        return new PreviewContent
        {
            FilePath = path,
            FileName = name,
            Kind = PreviewKind.Html,
            FileSizeBytes = size,
            RawText = $"Archive: {name}\n\n{raw}",
            RenderedHtml = Page(name, size, body.ToString())
        };
    }

    private static bool IsSkillFile(string entry)
    {
        var parts = entry.Split('/');
        return parts.Length <= 2 && parts[^1].Equals("SKILL.md", StringComparison.OrdinalIgnoreCase);
    }

    private static void AppendSkill(ZipArchiveEntry entry, StringBuilder body, StringBuilder raw, Action<string> note)
    {
        try
        {
            // The declared length is the archive's own claim, so only what is actually read counts.
            var buffer = new byte[MaxSkillBytes + 1];
            int read;
            using (var stream = entry.Open())
                read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            var truncated = read > MaxSkillBytes;
            using var reader = new StreamReader(new MemoryStream(buffer, 0, Math.Min(read, MaxSkillBytes)), Encoding.UTF8, true);
            var markdown = reader.ReadToEnd();
            if (markdown.Trim().Length == 0)
            {
                note("SKILL.md is empty.");
                return;
            }
            if (truncated)
                note($"SKILL.md is very long. Only its first {MaxSkillBytes / 1024} KB are shown.");
            body.Append("<article class='markdown-body'>").Append(RenderMarkdown(markdown)).Append("</article>");
            raw.AppendLine(markdown).AppendLine();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException)
        {
            AppLogger.Warn($"SKILL.md unreadable: {ex.Message}");
            note("SKILL.md could not be read. It is damaged or packed in a way Space cannot open.");
        }
    }

    public static string RenderMarkdown(string markdown)
    {
        // Front matter is the skill's name and description: show it as it is written.
        var front = "";
        var match = System.Text.RegularExpressions.Regex.Match(
            markdown, @"\A\uFEFF?---\r?\n(.*?)\r?\n---[ \t]*(\r?\n|\z)", System.Text.RegularExpressions.RegexOptions.Singleline);
        if (match.Success)
        {
            front = $"<pre class='front'>{E(match.Groups[1].Value)}</pre>";
            markdown = markdown[match.Length..];
        }

        try
        {
            var document = Markdown.Parse(markdown, Pipeline);
            KeepOnlyInPageLinks(document);
            return front + document.ToHtml(Pipeline);
        }
        catch (ArgumentException) // Markdig refuses very deep nesting
        {
            return $"{front}<pre>{E(markdown)}</pre>";
        }
    }

    /// <summary>Pictures become their text and a link that is not "#heading" becomes text with its address.</summary>
    private static void KeepOnlyInPageLinks(MarkdownDocument document)
    {
        foreach (var auto in document.Descendants<AutolinkInline>().ToList())
            auto.ReplaceBy(new LiteralInline(auto.Url));

        foreach (var link in document.Descendants<LinkInline>().ToList())
        {
            var url = link.Url ?? "";
            if (!link.IsImage && url.StartsWith('#'))
                continue;
            if (link.IsImage)
                link.InsertBefore(new LiteralInline("[picture] "));
            while (link.FirstChild is { } child)
            {
                child.Remove();
                link.InsertBefore(child);
            }
            if (!link.IsImage && url.Length > 0 && !link.IsAutoLink)
                link.InsertBefore(new LiteralInline($" ({url})"));
            else if (link.IsAutoLink && link.PreviousSibling is null)
                link.InsertBefore(new LiteralInline(url));
            link.Remove();
        }
    }

    private static void AppendList(IReadOnlyList<ZipArchiveEntry> entries, StringBuilder body, StringBuilder raw)
    {
        body.Append($"<h2>Files in this archive ({entries.Count:N0})</h2><table>");
        raw.AppendLine($"Files in this archive ({entries.Count:N0}):");
        foreach (var entry in entries.Take(MaxListed))
        {
            var label = entry.FullName.Length > MaxNameChars ? entry.FullName[..MaxNameChars] + "…" : entry.FullName;
            var length = entry.FullName.EndsWith('/') ? "folder" : Size(entry.Length);
            body.Append("<tr><td>").Append(E(label)).Append("</td><td class='n'>").Append(length).Append("</td></tr>");
            raw.AppendLine($"{label}  {length}");
        }
        body.Append("</table>");
        if (entries.Count > MaxListed)
        {
            var more = $"And {entries.Count - MaxListed:N0} more.";
            body.Append($"<p>{more}</p>");
            raw.AppendLine(more);
        }
    }

    /// <summary>Reads the flag word of each directory record: .NET 8 does not expose it.</summary>
    private static bool HasEncryptedEntry(Stream zip, long maxBytes)
    {
        var tail = new byte[(int)Math.Min(zip.Length, 22 + ushort.MaxValue)];
        zip.Position = zip.Length - tail.Length;
        zip.ReadExactly(tail);
        for (var i = tail.Length - 22; i >= 0; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i)) != 0x06054b50)
                continue;
            long start = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i + 16));
            if (start >= zip.Length)
                return false;
            zip.Position = start;
            var header = new byte[46];
            while (zip.Position - start < maxBytes
                   && zip.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
                   && BinaryPrimitives.ReadUInt32LittleEndian(header) == 0x02014b50)
            {
                if ((header[8] & 1) != 0)
                    return true;
                zip.Position += BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28))
                                + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(30))
                                + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32));
            }
            return false;
        }
        return false;
    }

    private static string Page(string name, long size, string body) => $$"""
        <!DOCTYPE html>
        <html class="{{NetieTheme.HtmlClass}}">
        <head>
          <meta charset="utf-8"/>
          <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'"/>
          <title>{{E(name)}}</title>
          <style>
            {{NetieTheme.Css}}
            {{NetieTheme.ScrollbarCss}}
            html, body { margin: 0; background: var(--n-paper); color: var(--n-ink); font: 14px/1.6 var(--n-font); }
            body { padding: 24px 32px 48px; overflow-wrap: anywhere; }
            {{NetieTheme.ProseCss(".markdown-body")}}
            .meta { color: var(--n-muted); margin-top: 0; }
            .note, .front { background: var(--n-tint); border-radius: var(--n-radius-card); padding: 8px 12px; }
            .front { white-space: pre-wrap; font: 12px/1.5 var(--n-font-code); }
            table { border-collapse: collapse; width: 100%; font-size: 13px; }
            td { border-bottom: 1px solid var(--n-line); padding: 3px 8px 3px 0; }
            td.n { text-align: right; white-space: nowrap; color: var(--n-muted); }
          </style>
        </head>
        <body>
          <h1>{{E(name)}}</h1>
          <p class="meta">{{Size(size)}} archive</p>
          {{body}}
        </body>
        </html>
        """;

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB"
    };

    private static string E(string text) => WebUtility.HtmlEncode(text);

    /// <summary>Stops a huge directory or entry: reading past the budget is treated as bad data.</summary>
    private sealed class CappedStream(Stream inner, long budget) : Stream
    {
        private long _left = budget;

        public bool Exceeded { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            _left -= read;
            if (_left >= 0)
                return read;
            Exceeded = true;
            throw new InvalidDataException("Archive read budget exceeded.");
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
