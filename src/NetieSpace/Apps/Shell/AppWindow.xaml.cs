using System.Windows;
using System.Windows.Media.Imaging;
using NetieSpace.Apps.Tools;
using NetieSpace.Helpers;

namespace NetieSpace.Apps.Shell;

/// <summary>
/// The window of one Netie app process (Netie PDF / Image / Video).
/// Hosts the app shell (sidebar, home, tool page). No Space-key hook, no tray.
/// </summary>
public partial class AppWindow : Window
{
    private readonly AppIdentity _identity;

    public AppWindow(AppIdentity identity, string? openPath)
    {
        _identity = identity;
        InitializeComponent();
        Title = identity.DisplayName;
        ApplyIcon();
        // Before the window is shown, so a taskbar pin relaunches this app and not Netie Space.
        SourceInitialized += (_, _) =>
        {
            AppRelaunch.Apply(new System.Windows.Interop.WindowInteropHelper(this).Handle, _identity);
            FitWorkArea();
        };
        Shell.Initialize(identity, new RecentFiles(RecentFiles.DefaultPath(identity)), openPath);
        Loaded += async (_, _) => await LoadToolsAsync();
    }

    /// <summary>Stay inside the desktop. A fixed 1280 runs off a 150% laptop and hides the fourth tile.</summary>
    private void FitWorkArea()
    {
        var work = SystemParameters.WorkArea;
        Width = Math.Min(1180, Math.Max(MinWidth, work.Width - 64));
        Height = Math.Min(800, Math.Max(MinHeight, work.Height - 80));
        Left = work.Left + Math.Max(0, (work.Width - Width) / 2);
        Top = work.Top + Math.Max(0, (work.Height - Height) / 2);
    }

    public string? SelectedFile => Shell.SelectedFile;

    public void SelectFile(string? path) => Shell.SelectFile(path);

    /// <summary>Availability probes can be slow: build the registry view off the UI thread.</summary>
    private async Task LoadToolsAsync()
    {
        try
        {
            var tools = await Task.Run(() => ToolRegistry.Default.All());
            Shell.SetTools(tools);
        }
        catch (Exception ex)
        {
            AppLogger.Error(ex, $"[app:{_identity.Key}] tool registry");
        }
    }

    /// <summary>A second launch of the same app lands here: come forward, show its file.</summary>
    public void ActivateFromSecondLaunch(string? path)
    {
        AppLogger.Info($"[app:{_identity.Key}] activate {path ?? "(no file)"}");
        if (!string.IsNullOrWhiteSpace(path))
            SelectFile(path);
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Show();
        Activate();
        // Windows refuses a plain Activate from a background process; a topmost blink does not.
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void ApplyIcon()
    {
        var path = _identity.IconPath;
        if (!IoFile.Exists(path))
        {
            AppLogger.Warn($"[app:{_identity.Key}] app icon missing at {path}; using netie.ico");
            path = AppIconHelper.IconPath;
        }

        try
        {
            if (IoFile.Exists(path))
                Icon = BitmapFrame.Create(new Uri(path, UriKind.Absolute));
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"[app:{_identity.Key}] window icon load failed ({path}): {ex.Message}");
        }
    }
}
