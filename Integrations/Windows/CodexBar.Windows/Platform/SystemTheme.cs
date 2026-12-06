using System;
using System.Windows.Media;
using Microsoft.Win32;

namespace CodexBar.Windows.Platform;

/// Windows appearance mapped onto the Mac semantic colors used by CodexBar (labelColor, secondaryLabelColor, ...).
public static class SystemTheme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool AppsUseDarkMode => ReadDword(PersonalizeKey, "AppsUseLightTheme") == 0;

    private static int? ReadDword(string keyPath, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        return key?.GetValue(name) is int value ? value : null;
    }
}

/// Semantic palette for the current appearance (mirrors AppKit's label/separator colors).
public sealed class Palette
{
    public bool IsDark { get; }
    public Color Primary { get; }
    public Color Secondary { get; }
    public Color Tertiary { get; }
    public Color Separator { get; }
    public Color ProgressTrack { get; }
    public Color Accent { get; }
    public Color SelectionText { get; }
    public Color Error { get; }
    public Color Fill { get; }
    public Color WindowBackground { get; }
    public Color GroupBackground { get; }
    public Color SidebarBackground { get; }
    public Color AccentText { get; }
    public Color MenuBackground { get; }
    public Color MenuBorder { get; }

    private Palette(bool dark)
    {
        this.IsDark = dark;
        // macOS default `controlAccentColor` / `linkColor` (system blue), not the Windows accent.
        this.Accent = dark ? Color.FromRgb(0x0A, 0x84, 0xFF) : Color.FromRgb(0x00, 0x7A, 0xFF);
        this.AccentText = dark ? Color.FromRgb(0x41, 0x9C, 0xFF) : Color.FromRgb(0x00, 0x68, 0xDA);
        // Close to opaque like the Mac menu material, so the backdrop never washes out the text.
        this.MenuBackground = dark ? Color.FromArgb(0xF0, 0x26, 0x26, 0x28) : Color.FromArgb(0xF2, 0xF6, 0xF6, 0xF7);
        this.MenuBorder = dark ? Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1F, 0x00, 0x00, 0x00);
        this.SelectionText = Colors.White;
        if (dark)
        {
            this.Primary = Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF);
            this.Secondary = Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF);
            this.Tertiary = Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF);
            this.Separator = Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF);
            this.ProgressTrack = Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF);
            this.Error = Color.FromRgb(0xFF, 0x45, 0x3A);
            this.Fill = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
            this.WindowBackground = Color.FromRgb(0x1E, 0x1E, 0x1E);
            this.GroupBackground = Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF);
            this.SidebarBackground = Color.FromRgb(0x26, 0x26, 0x28);
        }
        else
        {
            this.Primary = Color.FromArgb(0xD9, 0x00, 0x00, 0x00);
            this.Secondary = Color.FromArgb(0x80, 0x00, 0x00, 0x00);
            this.Tertiary = Color.FromArgb(0x40, 0x00, 0x00, 0x00);
            this.Separator = Color.FromArgb(0x1A, 0x00, 0x00, 0x00);
            this.ProgressTrack = Color.FromArgb(0x24, 0x00, 0x00, 0x00);
            this.Error = Color.FromRgb(0xFF, 0x3B, 0x30);
            this.Fill = Color.FromArgb(0x0F, 0x00, 0x00, 0x00);
            this.WindowBackground = Color.FromRgb(0xEC, 0xEC, 0xEC);
            this.GroupBackground = Color.FromArgb(0x0A, 0x00, 0x00, 0x00);
            this.SidebarBackground = Color.FromRgb(0xE3, 0xE3, 0xE6);
        }
    }

    public static Palette Current => new(SystemTheme.AppsUseDarkMode);

    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// Mac font roles (headline/body/subheadline/footnote/caption) in Windows DIPs.
public static class Typography
{
    public static readonly FontFamily Family = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
    public static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public const double Headline = 13.5;
    public const double Body = 13;
    public const double Subheadline = 11.5;
    public const double Footnote = 11;
    public const double Caption = 11;
    public const double Small = 11;
}
