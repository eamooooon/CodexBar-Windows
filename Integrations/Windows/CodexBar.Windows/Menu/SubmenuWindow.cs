using System;
using System.Windows;
using System.Windows.Media;
using CodexBar.Windows.Platform;

namespace CodexBar.Windows.Menu;

/// A flyout beside the menu that plays the role of an NSMenu submenu (the expanded usage details).
public sealed class SubmenuWindow : Window
{
    private const double Gap = 6;
    private const double Shadow = FlyoutSurface.ShadowMargin;
    private readonly FlyoutSurface chrome = new(new Thickness(0));

    public SubmenuWindow()
    {
        this.WindowStyle = WindowStyle.None;
        this.AllowsTransparency = true;
        this.Background = Brushes.Transparent;
        this.ResizeMode = ResizeMode.NoResize;
        this.ShowInTaskbar = false;
        this.Topmost = true;
        this.ShowActivated = false;
        this.SizeToContent = SizeToContent.WidthAndHeight;
        this.UseLayoutRounding = true;
        this.Title = "CodexBar";
        this.Content = this.chrome;
        this.SourceInitialized += (_, _) => WindowEffects.HideFromAltTab(this);
    }

    public string? Key { get; private set; }

    /// Shows `content` next to the menu, preferring the side with room, top-aligned with `row`.
    public void ShowBeside(string key, FrameworkElement content, Window menu, FrameworkElement row)
    {
        this.Key = key;
        this.chrome.Apply(Palette.Current);
        this.chrome.Content = content;
        this.Show();
        this.UpdateLayout();

        var rowTop = row.TranslatePoint(new Point(0, 0), menu).Y + menu.Top;
        var screen = WindowEffects.MonitorAt(new Point((menu.Left + menu.ActualWidth / 2) * DpiScale(menu), rowTop * DpiScale(menu)));
        var scale = screen.Scale;
        var area = new Rect(screen.WorkArea.X / scale, screen.WorkArea.Y / scale, screen.WorkArea.Width / scale, screen.WorkArea.Height / scale);
        if (area.Width <= 0)
        {
            area = SystemParameters.WorkArea;
        }
        // Both windows carry a transparent shadow margin around their visible surface.
        var menuLeft = menu.Left + Shadow;
        var menuRight = menu.Left + menu.ActualWidth - Shadow;
        var width = this.ActualWidth - Shadow * 2;
        var height = this.ActualHeight - Shadow * 2;
        var left = menuLeft - width - Gap;
        if (left < area.Left)
        {
            left = menuRight + Gap;
        }
        var top = Math.Clamp(rowTop - 5, area.Top + 4, Math.Max(area.Top + 4, area.Bottom - height - 4));
        this.Left = left - Shadow;
        this.Top = top - Shadow;
    }

    private static double DpiScale(Visual visual) => VisualTreeHelper.GetDpi(visual).DpiScaleX;
}
