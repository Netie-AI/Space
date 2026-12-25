namespace NetieSpace.Models;

public enum PreviewKind
{
    Unknown,
    Text,
    Markdown,
    Image,
    Pdf,
    Html,
    Office,
    Video,
    Audio,
    Binary,
    ShellInfo
}

public sealed class PreviewContent
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public PreviewKind Kind { get; init; }
    public string? RawText { get; set; }
    public string? RenderedHtml { get; init; }
    public string? ImageBase64 { get; init; }
    public string? MimeType { get; init; }
    public string? HtmlFilePath { get; init; }

    public long FileSizeBytes { get; init; }

    /// <summary>What the reader's Files pane lists. The page sends back a row number, never a path.</summary>
    public Apps.Md.ReaderFiles? Files { get; init; }
}

public sealed class ChatMessage
{
    public required string Role { get; init; }
    public required string Content { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}

public enum ChatAssetKind
{
    /// <summary>Text the user highlighted in the preview.</summary>
    Selection,

    /// <summary>Marquee crop of the page — pixels plus whatever text sat under the box.</summary>
    Region,

    /// <summary>A whole image (screenshot or the previewed file itself).</summary>
    Image,

    /// <summary>Whole-file parse — the "README parsed" case.</summary>
    File
}

/// <summary>One staged attachment in the chat composer. Nothing is sent until the user presses Send.</summary>
public sealed class ChatAsset
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public ChatAssetKind Kind { get; init; }

    /// <summary>Chip headline — file name, "Selection", "Page 3 clip".</summary>
    public required string Title { get; init; }

    /// <summary>Chip second line — "1,240 chars parsed", "PNG · page 3".</summary>
    public string Detail { get; init; } = string.Empty;

    /// <summary>Text handed to the model. Empty for pixels-only assets.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>On-disk PNG for image / region assets.</summary>
    public string? ImagePath { get; init; }
}

public sealed class AiProviderSettings
{
    public string Name { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string VisionModel { get; set; } = string.Empty;
    /// <summary>Optional smaller model for huge-doc summaries (TPM-safe).</summary>
    public string SummaryModel { get; set; } = string.Empty;
}

public sealed class AiSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1";
    /// <summary>Default chat model (Groq free-tier safe).</summary>
    public string Model { get; set; } = "llama-3.1-8b-instant";
    /// <summary>Vision-capable model (llama-3.2-90b-vision-preview is decommissioned).</summary>
    public string VisionModel { get; set; } = "meta-llama/llama-4-scout-17b-16e-instruct";
    /// <summary>Preferred for summaries / huge docs (lower TPM pressure).</summary>
    public string SummaryModel { get; set; } = "llama-3.1-8b-instant";
    public int MaxTokens { get; set; } = 1024;
    public string SummaryPrompt { get; set; } = string.Empty;
    public List<AiProviderSettings> Fallbacks { get; set; } = [];
}

public sealed class PreviewSettings
{
    public int AnimationDurationMs { get; set; } = 220;
    public bool CacheSummaries { get; set; } = true;
    public int MaxImageDimension { get; set; } = 1024;
}

public sealed class ConversionSettings
{
    public string PythonPath { get; set; } = string.Empty;
    public string ProjectRoot { get; set; } = string.Empty;
}

public sealed class LicenseSettings
{
    /// <summary>Cloudflare Worker base URL (no trailing slash).</summary>
    public string ApiBaseUrl { get; set; } = "https://netie-space-license.workers.dev";
    /// <summary>Client-side HMAC pepper for device hash (not the server JWT secret).</summary>
    public string DevicePepper { get; set; } = "netie-dev-pepper";
    /// <summary>When true, skip login gate (local development).</summary>
    public bool SkipGate { get; set; } = false;
}

public sealed class AppSettings
{
    public AiSettings Ai { get; set; } = new();
    public PreviewSettings Preview { get; set; } = new();
    public ConversionSettings Conversion { get; set; } = new();
    public LicenseSettings License { get; set; } = new();
}
