using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NetieSpace.Apps.Tools;
using NetieSpace.Helpers;

namespace NetieSpace.Apps.Shell;

/// <summary>
/// Process entry for the Netie app family. Runs before the Quick Look tray app takes its mutex:
///   --app pdf|image|video [--open PATH] [--snapshot PNG] [--view TOOL_ID] [--files a;b]
///   --tool TOOL_ID --in PATH [--in PATH] --out DIR [--opt key=value] [--json PATH]
///   --list-tools [--json PATH]
///   --register-apps
/// </summary>
public static class AppHost
{
    private static Mutex? _instance;

    public static bool TryRun(Application app, string[] args)
    {
        if (Has(args, "--list-tools"))
        {
            RunListTools(app, args);
            return true;
        }
        if (Has(args, "--tool"))
        {
            RunToolCli(app, args);
            return true;
        }
        if (Has(args, "--register-apps") || Has(args, "--unregister-apps"))
        {
            var removing = Has(args, "--unregister-apps");
            var ok = removing ? AppShortcuts.UnregisterAll(out var message) : AppShortcuts.RegisterAll(out message);
            WriteOut(args, JsonSerializer.Serialize(new { ok, message }));
            app.Shutdown(ok ? 0 : 1);
            return true;
        }
        if (TryGetApp(args, out var which))
        {
            StartApp(app, which, args);
            return true;
        }
        return false;
    }

    public static string ArgFor(NetieApp app) => app.ToString().ToLowerInvariant();

    /// <summary>Starts (or focuses) another app of the family as its own process.</summary>
    public static void LaunchApp(NetieApp app, string? openPath = null)
    {
        try
        {
            var exe = Environment.ProcessPath ?? IoPath.Combine(AppContext.BaseDirectory, "NetieSpace.exe");
            var arguments = $"--app {ArgFor(app)}";
            if (!string.IsNullOrWhiteSpace(openPath))
                arguments += $" --open \"{openPath}\"";
            Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory });
        }
        catch (Exception ex)
        {
            AppLogger.Error(ex, $"Launch app {app}");
        }
    }

    /// <summary>The Quick Look app's PDF workbench (Fill and Sign, Edit PDF) for this file.</summary>
    public static void OpenInWorkbench(string path)
    {
        try
        {
            var exe = Environment.ProcessPath ?? IoPath.Combine(AppContext.BaseDirectory, "NetieSpace.exe");
            Process.Start(new ProcessStartInfo(exe, $"--edit \"{path}\"") { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory });
        }
        catch (Exception ex)
        {
            AppLogger.Error(ex, "Open in workbench");
        }
    }

    /// <summary>Quick Look peek for a file the app family has no editor for yet.</summary>
    public static void OpenInPreview(string path)
    {
        try
        {
            var exe = Environment.ProcessPath ?? IoPath.Combine(AppContext.BaseDirectory, "NetieSpace.exe");
            Process.Start(new ProcessStartInfo(exe, $"--preview \"{path}\"") { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory });
        }
        catch (Exception ex)
        {
            AppLogger.Error(ex, "Open in preview");
        }
    }

    // ---------- app window ----------

    private static void StartApp(Application app, NetieApp which, string[] args)
    {
        var brand = AppBrand.For(which);
        try { SetCurrentProcessExplicitAppUserModelID(brand.Aumid); } catch { /* older shells */ }

        var snapshot = Value(args, "--snapshot");
        var openPath = Value(args, "--open");

        if (snapshot is null)
        {
            _instance = new Mutex(true, $"Local\\Netie.{which}.Instance", out var isNew);
            if (!isNew)
            {
                SignalRunningInstance(which, openPath);
                app.Shutdown(0);
                return;
            }
        }

        app.ShutdownMode = ShutdownMode.OnMainWindowClose;
        app.DispatcherUnhandledException += (_, e) =>
        {
            AppLogger.Error(e.Exception, $"{brand.Name} unhandled");
            e.Handled = true;
        };

        AppLogger.Info($"Starting {brand.Name} from {AppContext.BaseDirectory}");
        var window = new AppWindow(which);
        app.MainWindow = window;

        if (snapshot is not null)
        {
            RunSnapshot(app, window, args, snapshot);
            return;
        }

        window.Show();
        window.Activate();
        if (!string.IsNullOrWhiteSpace(openPath))
            window.Dispatcher.BeginInvoke(() => window.OpenPath(openPath));
        StartActivationWatcher(window, which);
    }

    private static string PendingPath(NetieApp app) =>
        IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetieSpace", "apps", $"{ArgFor(app)}.pending");

    private static void SignalRunningInstance(NetieApp app, string? openPath)
    {
        try
        {
            var pending = PendingPath(app);
            IoDirectory.CreateDirectory(IoPath.GetDirectoryName(pending)!);
            IoFile.WriteAllText(pending, openPath ?? "");
            using var signal = EventWaitHandle.OpenExisting($"Local\\Netie.{app}.Activate");
            signal.Set();
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Signal {app}: {ex.Message}");
        }
    }

    private static void StartActivationWatcher(AppWindow window, NetieApp app)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, $"Local\\Netie.{app}.Activate");
        var thread = new Thread(() =>
        {
            while (signal.WaitOne())
            {
                string? path = null;
                try
                {
                    var pending = PendingPath(app);
                    if (IoFile.Exists(pending))
                    {
                        path = IoFile.ReadAllText(pending).Trim();
                        IoFile.Delete(pending);
                    }
                }
                catch { /* best effort */ }

                window.Dispatcher.BeginInvoke(() =>
                {
                    if (window.WindowState == WindowState.Minimized)
                        window.WindowState = WindowState.Normal;
                    window.Activate();
                    if (!string.IsNullOrWhiteSpace(path))
                        window.OpenPath(path);
                });
            }
        })
        { IsBackground = true, Name = $"Netie.{app}.Activate" };
        thread.Start();
    }

    private static void RunSnapshot(Application app, AppWindow window, string[] args, string png)
    {
        var size = Value(args, "--size") ?? "1280x820";
        var parts = size.Split('x');
        window.Width = double.Parse(parts[0]);
        window.Height = double.Parse(parts[1]);
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Show();

        var view = Value(args, "--view");
        var files = (Value(args, "--files") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (view is not null && ToolCatalog.Find(view) is { } tool)
            window.ShowTool(tool, files);

        window.Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(1500);
            try
            {
                var root = (FrameworkElement)window.Content;
                var width = (int)Math.Ceiling(root.ActualWidth);
                var height = (int)Math.Ceiling(root.ActualHeight);
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    dc.DrawRectangle((Brush)window.Resources["AppBg"], null, new Rect(0, 0, width, height));
                    dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, width, height));
                }
                bitmap.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                IoDirectory.CreateDirectory(IoPath.GetDirectoryName(IoPath.GetFullPath(png))!);
                using (var fs = IoFile.Create(png))
                    encoder.Save(fs);
                app.Shutdown(0);
            }
            catch (Exception ex)
            {
                AppLogger.Error(ex, "Snapshot");
                app.Shutdown(2);
            }
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    // ---------- CLI (the contract's own runner; this only wires argv and exit codes) ----------

    private static void RunListTools(Application app, string[] args)
    {
        var json = ToolCli.Describe();
        ToolCli.WriteJsonFile(args, json);
        WriteConsole(json);
        app.Shutdown(0);
    }

    private static void RunToolCli(Application app, string[] args)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.Dispatcher.BeginInvoke(async () =>
        {
            var (exitCode, json) = await ToolCli.RunAsync(args);
            ToolCli.WriteJsonFile(args, json);
            WriteConsole(json);
            app.Shutdown(exitCode);
        });
    }

    private static void WriteOut(string[] args, string json)
    {
        ToolCli.WriteJsonFile(args, json);
        WriteConsole(json);
    }

    private static void WriteConsole(string json)
    {
        try
        {
            // A WinExe has no console of its own; attach to the one that launched it, if any.
            AttachConsole(-1);
            Console.Out.WriteLine(json);
            Console.Out.Flush();
        }
        catch
        {
            // Launched from Explorer: --json is the way to read the result.
        }
    }

    // ---------- args ----------

    public static bool TryGetApp(string[] args, out NetieApp app)
    {
        app = NetieApp.Pdf;
        var v = Value(args, "--app");
        return v is not null && Enum.TryParse(v, ignoreCase: true, out app);
    }

    private static bool Has(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? Value(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1].Trim('"');
        return null;
    }

    private static IEnumerable<string> Values(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                yield return args[i + 1].Trim('"');
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);
}
