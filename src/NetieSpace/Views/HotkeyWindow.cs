using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NetieSpace.Views;

/// <summary>One key capture for the peek hotkey. Esc cancels.</summary>
public sealed class HotkeyWindow : Window
{
    public int VirtualKey { get; private set; }

    public HotkeyWindow()
    {
        Title = "Peek hotkey";
        Width = 380;
        Height = 148;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.ToolWindow;
        Background = new SolidColorBrush(Color.FromRgb(16, 20, 28));
        Content = new TextBlock
        {
            Text = "Press the new peek key.\nEsc cancels. It stays quiet while you are typing.",
            Foreground = Brushes.White,
            FontSize = 14,
            Margin = new Thickness(18),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.LeftShift or Key.RightShift)
            return;

        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk is < 8 or > 254)
            return;
        VirtualKey = vk;
        DialogResult = true;
        Close();
    }
}