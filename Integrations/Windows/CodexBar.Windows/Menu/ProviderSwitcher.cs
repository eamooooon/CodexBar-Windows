using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CodexBar.Windows.Platform;
using CodexBar.Windows.Presentation;

namespace CodexBar.Windows.Menu;

public sealed record SwitcherSegment(string Key, string Title, string? IconResourceName, Color Brand, double? RemainingPercent);

/// Port of the merged-icon provider switcher (StatusItemController+SwitcherViews.swift): inline icon + title tabs,
/// accent-filled selection, and a 2pt brand-colored quota strip along the bottom of every provider tab.
public static class ProviderSwitcher
{
    public const string OverviewKey = "__overview__";
    private const double Gap = 2;
    private const double InlineHeight = 30;
    private const double StackedMinWidth = 48;
    private const double IconSize = 16;
    private const double IconSpacing = 4;
    private const double InlineHorizontalPadding = 6;
    private const double QuotaIndicatorHeight = 2;
    private const double QuotaIndicatorInset = 8;
    private const double QuotaIndicatorBottomInset = 2;

    public static FrameworkElement Build(
        IReadOnlyList<SwitcherSegment> segments,
        string selectedKey,
        bool showsIcons,
        Palette palette,
        Action<string> onSelect)
    {
        // `switcherOuterPadding`: align with the card's content inset when the tabs fit, otherwise tighten.
        var required = segments.Max(segment => InlineWidth(segment, showsIcons));
        double Slot(double padding) => (MenuElements.MenuWidth - padding * 2 - Gap * (segments.Count - 1)) / Math.Max(1, segments.Count);
        var outerPadding = new[] { 16.0, 10.0, 6.0 }.FirstOrDefault(padding => Slot(padding) >= required, 6.0);
        var available = MenuElements.MenuWidth - outerPadding * 2;
        // Stack the icon above the title only when inline tabs would not fit on one row.
        var stacked = showsIcons && required > Slot(outerPadding);
        var columns = stacked
            ? Math.Max(1, Math.Min(segments.Count, (int)Math.Floor((available + Gap) / (StackedMinWidth + Gap))))
            : segments.Count;
        var rows = (int)Math.Ceiling(segments.Count / (double)columns);
        columns = (int)Math.Ceiling(segments.Count / (double)rows);

        var grid = new UniformGrid
        {
            Columns = columns,
            Rows = rows,
            Margin = new Thickness(outerPadding, 4, outerPadding, 4),
        };
        foreach (var segment in segments)
        {
            grid.Children.Add(Segment(segment, segment.Key == selectedKey, stacked, showsIcons, rows, palette, onSelect));
        }
        return grid;
    }

    private static double InlineWidth(SwitcherSegment segment, bool showsIcons)
    {
        var text = new FormattedText(
            segment.Title,
            Localization.Culture,
            FlowDirection.LeftToRight,
            new Typeface(Typography.Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            Typography.Small,
            Brushes.Black,
            1.0);
        return text.WidthIncludingTrailingWhitespace + InlineHorizontalPadding * 2 + (showsIcons ? IconSize + IconSpacing : 0);
    }

    private static FrameworkElement Segment(
        SwitcherSegment segment,
        bool selected,
        bool stacked,
        bool showsIcons,
        int rowCount,
        Palette palette,
        Action<string> onSelect)
    {
        var textColor = selected ? palette.SelectionText : palette.Secondary;
        var border = new Border
        {
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(Gap / 2, rowCount > 1 ? 2 : 0, Gap / 2, rowCount > 1 ? 2 : 0),
            Height = stacked ? (rowCount >= 3 ? 39 : 36) : InlineHeight,
            Background = selected ? Palette.Brush(palette.Accent) : Brushes.Transparent,
            ToolTip = segment.Title,
        };
        var layout = new Grid();
        border.Child = layout;

        var content = new StackPanel
        {
            Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, QuotaIndicatorHeight),
        };
        layout.Children.Add(content);

        if (showsIcons)
        {
            FrameworkElement icon;
            if (segment.Key == OverviewKey)
            {
                icon = new TextBlock
                {
                    Text = MenuElements.Glyphs.Overview,
                    FontFamily = Typography.Symbols,
                    FontSize = 14,
                    Foreground = Palette.Brush(textColor),
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
            }
            else
            {
                icon = new Image
                {
                    Source = segment.IconResourceName == null ? null : ProviderIcons.Template(segment.IconResourceName, textColor),
                    Width = IconSize,
                    Height = IconSize,
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
            }
            if (!stacked)
            {
                icon.Margin = new Thickness(0, 0, IconSpacing, 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
            }
            content.Children.Add(icon);
        }
        var title = MenuElements.Text(
            segment.Title,
            stacked ? (rowCount >= 4 ? 8.5 : 9.5) : Typography.Small,
            textColor,
            selected ? FontWeights.SemiBold : FontWeights.Normal);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = stacked ? new Thickness(2, 1, 2, 0) : new Thickness(0);
        content.Children.Add(title);

        // The quota strip stays visible on the selected tab too: it is the cross-provider status cue.
        if (segment.RemainingPercent is { } remaining && segment.Key != OverviewKey)
        {
            var track = new Grid
            {
                Height = QuotaIndicatorHeight,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(QuotaIndicatorInset, 0, QuotaIndicatorInset, QuotaIndicatorBottomInset),
            };
            var fill = Math.Clamp(remaining, 0, 100) / 100;
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(fill, 0.0001), GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - fill, 0.0001), GridUnitType.Star) });
            var trackColor = Color.FromArgb((byte)(palette.Tertiary.A * 0.22), palette.Tertiary.R, palette.Tertiary.G, palette.Tertiary.B);
            var background = new Border { Background = Palette.Brush(selected ? Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF) : trackColor), CornerRadius = new CornerRadius(1) };
            Grid.SetColumnSpan(background, 2);
            track.Children.Add(background);
            if (fill > 0)
            {
                track.Children.Add(new Border
                {
                    Background = Palette.Brush(segment.Brand),
                    CornerRadius = new CornerRadius(1, 0, 0, 1),
                });
            }
            layout.Children.Add(track);
        }

        if (!selected)
        {
            border.MouseEnter += (_, _) => border.Background = Palette.Brush(palette.Fill);
            border.MouseLeave += (_, _) => border.Background = Brushes.Transparent;
        }
        border.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            onSelect(segment.Key);
        };
        return border;
    }
}
