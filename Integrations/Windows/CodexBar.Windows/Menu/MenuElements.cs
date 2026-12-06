using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CodexBar.Windows.Platform;

namespace CodexBar.Windows.Menu;

/// NSMenu-like primitives: rows highlight with the accent color and white text, separators are hairlines
/// inset like AppKit's, and secondary text uses the secondary label color.
public static class MenuElements
{
    public const double MenuWidth = 310;
    public const double RowHeight = 24;
    public const double SelectionInset = 5;
    public const double SelectionCornerRadius = 7;
    public const double TextInset = 14;

    public static TextBlock Text(
        string text,
        double size,
        Color color,
        FontWeight? weight = null,
        TextWrapping wrapping = TextWrapping.NoWrap,
        int maxLines = 1)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = Typography.Family,
            FontSize = size,
            Foreground = Palette.Brush(color),
            FontWeight = weight ?? FontWeights.Normal,
            TextWrapping = wrapping,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (maxLines > 1)
        {
            block.TextWrapping = TextWrapping.Wrap;
            block.MaxHeight = size * 1.4 * maxLines;
        }
        TextOptions.SetTextFormattingMode(block, TextFormattingMode.Ideal);
        return block;
    }

    public static FrameworkElement Separator(Palette palette) => new Border
    {
        Height = 1,
        Background = Palette.Brush(palette.Separator),
        Margin = new Thickness(TextInset - 4, 5, TextInset - 4, 5),
        SnapsToDevicePixels = true,
    };

    public static FrameworkElement Divider(Palette palette) => new Border
    {
        Height = 1,
        Background = Palette.Brush(palette.Separator),
        SnapsToDevicePixels = true,
    };

    /// A clickable menu item. `glyph` is a Segoe Fluent Icons code point standing in for the SF Symbol.
    public static FrameworkElement ActionRow(
        Palette palette,
        string title,
        string? glyph,
        string? shortcut,
        Action onClick,
        bool enabled = true,
        string? subtitle = null,
        bool showsChevron = false,
        Action<FrameworkElement>? onHover = null)
    {
        var grid = new Grid { Height = subtitle == null ? RowHeight : RowHeight + 14, Background = Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TextInset + 22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var highlight = new Border
        {
            CornerRadius = new CornerRadius(SelectionCornerRadius),
            Margin = new Thickness(SelectionInset, 0, SelectionInset, 0),
            Background = Brushes.Transparent,
        };
        Grid.SetColumnSpan(highlight, 3);
        grid.Children.Add(highlight);

        var foreground = enabled ? palette.Primary : palette.Tertiary;
        TextBlock? icon = null;
        if (glyph != null)
        {
            icon = new TextBlock
            {
                Text = glyph,
                FontFamily = Typography.Symbols,
                FontSize = 14,
                Foreground = Palette.Brush(foreground),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(TextInset, 0, 0, 0),
            };
            grid.Children.Add(icon);
        }

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var label = Text(title, Typography.Body, foreground);
        labels.Children.Add(label);
        TextBlock? subtitleBlock = null;
        if (subtitle != null)
        {
            subtitleBlock = Text(subtitle, Typography.Footnote, palette.Secondary);
            labels.Children.Add(subtitleBlock);
        }
        Grid.SetColumn(labels, glyph == null ? 0 : 1);
        if (glyph == null)
        {
            labels.Margin = new Thickness(TextInset, 0, 0, 0);
            Grid.SetColumnSpan(labels, 2);
        }
        grid.Children.Add(labels);

        TextBlock? shortcutBlock = null;
        if (showsChevron)
        {
            shortcutBlock = new TextBlock
            {
                Text = "\uE76C",
                FontFamily = Typography.Symbols,
                FontSize = 10,
                Foreground = Palette.Brush(palette.Secondary),
                Margin = new Thickness(8, 0, TextInset, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(shortcutBlock, 2);
            grid.Children.Add(shortcutBlock);
        }
        else if (shortcut != null)
        {
            shortcutBlock = Text(shortcut, Typography.Body, palette.Tertiary);
            shortcutBlock.Margin = new Thickness(8, 0, TextInset, 0);
            shortcutBlock.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(shortcutBlock, 2);
            grid.Children.Add(shortcutBlock);
        }

        if (enabled)
        {
            grid.Cursor = Cursors.Arrow;
            void SetHighlighted(bool on)
            {
                highlight.Background = on ? Palette.Brush(palette.Accent) : Brushes.Transparent;
                var text = on ? palette.SelectionText : foreground;
                label.Foreground = Palette.Brush(text);
                if (icon != null) icon.Foreground = Palette.Brush(text);
                if (subtitleBlock != null) subtitleBlock.Foreground = Palette.Brush(on ? palette.SelectionText : palette.Secondary);
                if (shortcutBlock != null) shortcutBlock.Foreground = Palette.Brush(on ? palette.SelectionText : palette.Tertiary);
            }
            grid.MouseEnter += (_, _) =>
            {
                SetHighlighted(true);
                onHover?.Invoke(grid);
            };
            grid.MouseLeave += (_, _) => SetHighlighted(false);
            grid.MouseLeftButtonUp += (_, args) =>
            {
                args.Handled = true;
                SetHighlighted(false);
                onClick();
            };
        }
        return grid;
    }

    /// Wrapped secondary text row (AppKit `makeWrappedSecondaryTextItem`).
    public static FrameworkElement SecondaryTextRow(Palette palette, string text)
    {
        var block = Text(text, Typography.Footnote, palette.Secondary, wrapping: TextWrapping.Wrap);
        block.Margin = new Thickness(TextInset, 3, TextInset, 3);
        return block;
    }

    public static class Glyphs
    {
        public const string Refresh = "\uE72C";
        public const string Dashboard = "\uE9D2";
        public const string StatusPage = "\uE95E";
        public const string Changelog = "\uE8FD";
        public const string AddAccount = "\uE710";
        public const string SwitchAccount = "\uE8D7";
        public const string Terminal = "\uE756";
        public const string Settings = "\uE713";
        public const string About = "\uE946";
        public const string Quit = "\uE711";
        public const string Copy = "\uE8C8";
        public const string Overview = "\uE80A";
    }
}
