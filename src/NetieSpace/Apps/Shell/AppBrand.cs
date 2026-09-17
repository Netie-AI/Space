using System.Windows;
using System.Windows.Media;
using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Shell;

/// <summary>Identity of one app in the Netie family: name, colour, icon, taskbar id, what it opens.</summary>
public sealed record AppBrand(
    NetieApp App,
    string Name,
    string Short,
    string Glyph,
    Color Accent,
    Color AccentDark,
    Color AccentTint,
    string Aumid,
    string OpenLabel,
    string OpenFilter,
    IReadOnlyList<string> OpenExtensions,
    IReadOnlyList<string> Categories)
{
    public SolidColorBrush AccentBrush => Freeze(new SolidColorBrush(Accent));
    public SolidColorBrush AccentDarkBrush => Freeze(new SolidColorBrush(AccentDark));
    public SolidColorBrush AccentTintBrush => Freeze(new SolidColorBrush(AccentTint));

    public LinearGradientBrush BadgeBrush => Freeze(new LinearGradientBrush(Accent, AccentDark, 45));

    public static readonly AppBrand Pdf = new(
        NetieApp.Pdf,
        "Netie PDF",
        "PDF",
        Glyphs.Pdf,
        Color.FromRgb(0xE0, 0x3E, 0x36),
        Color.FromRgb(0xB4, 0x23, 0x1C),
        Color.FromRgb(0xFD, 0xEC, 0xEA),
        "Netie.Pdf",
        "Open PDF",
        "PDF files (*.pdf)|*.pdf",
        new[] { ".pdf" },
        new[] { "Organize", "Optimize", "Convert to PDF", "Convert from PDF", "Edit", "Security", "Intelligence" });

    public static readonly AppBrand Image = new(
        NetieApp.Image,
        "Netie Image",
        "Image",
        Glyphs.Photo,
        Color.FromRgb(0x25, 0x6E, 0xEB),
        Color.FromRgb(0x1A, 0x4F, 0xB8),
        Color.FromRgb(0xE8, 0xF0, 0xFE),
        "Netie.Image",
        "Open image",
        "Images (*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff;*.webp;*.heic)|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff;*.webp;*.heic",
        new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic" },
        new[] { "Optimize", "Edit", "Convert", "Create" });

    public static readonly AppBrand Video = new(
        NetieApp.Video,
        "Netie Video",
        "Video",
        Glyphs.Video,
        Color.FromRgb(0x7C, 0x4D, 0xFF),
        Color.FromRgb(0x5B, 0x2E, 0xD6),
        Color.FromRgb(0xF0, 0xEB, 0xFF),
        "Netie.Video",
        "Open video",
        "Videos (*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wmv;*.m4v)|*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wmv;*.m4v",
        new[] { ".mp4", ".mov", ".mkv", ".webm", ".avi", ".wmv", ".m4v" },
        new[] { "Cut & join", "Transform", "Speed", "Audio", "Text & overlays", "Subtitles", "Convert", "Create", "Effects", "Record" });

    public static IReadOnlyList<AppBrand> All { get; } = new[] { Pdf, Image, Video };

    public static AppBrand For(NetieApp app) => app switch
    {
        NetieApp.Pdf => Pdf,
        NetieApp.Image => Image,
        _ => Video
    };

    private static T Freeze<T>(T brush) where T : Freezable
    {
        brush.Freeze();
        return brush;
    }
}

/// <summary>Segoe Fluent Icons code points used across the app family (checked against the font).</summary>
public static class Glyphs
{
    public const string Home = "\uE80F";
    public const string Search = "\uE721";
    public const string Add = "\uE710";
    public const string Delete = "\uE74D";
    public const string Close = "\uE711";
    public const string Back = "\uE72B";
    public const string Folder = "\uE8B7";
    public const string FolderOpen = "\uE838";
    public const string OpenFile = "\uE8E5";
    public const string Document = "\uE8A5";
    public const string DocumentLines = "\uF000";
    public const string Page = "\uE7C3";
    public const string Save = "\uE74E";
    public const string Copy = "\uE8C8";
    public const string Stack = "\uE7C4";
    public const string Rotate = "\uE7AD";
    public const string Pictures = "\uE8B9";
    public const string Photo = "\uEB9F";
    public const string Video = "\uE714";
    public const string Film = "\uE8B2";
    public const string Media = "\uEA69";
    public const string Play = "\uE768";
    public const string Volume = "\uE767";
    public const string Mute = "\uE74F";
    public const string Music = "\uE8D6";
    public const string MusicNote = "\uEC4F";
    public const string Lock = "\uE72E";
    public const string Unlock = "\uE785";
    public const string Grid = "\uE80A";
    public const string Tiles = "\uE8A9";
    public const string Font = "\uE8D2";
    public const string Edit = "\uE70F";
    public const string EditBox = "\uE929";
    public const string Highlight = "\uE7E6";
    public const string Crop = "\uE7A8";
    public const string Repair = "\uE90F";
    public const string SlideShow = "\uE786";
    public const string Globe = "\uE774";
    public const string Link = "\uE71B";
    public const string Clock = "\uE823";
    public const string History = "\uE81C";
    public const string Camera = "\uE722";
    public const string OpenInNew = "\uE8A7";
    public const string Info = "\uE946";
    public const string Check = "\uE73E";
    public const string Settings = "\uE713";
    public const string Swap = "\uE8AB";
    public const string Archive = "\uE7B8";
    public const string Merge = "\uEA3C";
    public const string Scan = "\uE8FE";
    public const string Pdf = "\uEA90";
    public const string Cut = "\uE8C6";
    public const string Undo = "\uE7A7";
    public const string Shrink = "\uE73F";
    public const string Expand = "\uE740";
    public const string Resize = "\uE92D";
    public const string Warning = "\uE7BA";
    public const string Signature = "\uEE56";
    public const string Subtitles = "\uED1E";
    public const string Hide = "\uED1A";
    public const string Smile = "\uE76E";
    public const string Sync = "\uE895";
    public const string Translate = "\uF2B7";
    public const string Loop = "\uE8EE";
    public const string Waves = "\uEDA8";
    public const string Zip = "\uF012";
    public const string Speed = "\uEC4A";
    public const string Record = "\uECCB";
    public const string EyeScan = "\uF19D";
    public const string Compare = "\uEF1F";
    public const string Trim = "\uF406";
    public const string FitPage = "\uE9A6";
    public const string ImageSearch = "\uE7C5";
    public const string Layers = "\uE81E";
    public const string Sliders = "\uE9E9";
    public const string Chart = "\uE9F9";
    public const string Code = "\uE943";
    public const string More = "\uE712";
}
