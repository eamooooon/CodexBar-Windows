using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CodexBar.Windows.Platform;
using CodexBar.Windows.Presentation;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows.Menu;

/// Port of `InlineUsageDashboardContent`: two-column KPIs, 58pt mini bars with a max-scale label that turns into
/// the hovered day's summary, then caption detail lines.
public static class InlineDashboardView
{
    /// `openDetails` receives the clicked day (`yyyy-MM-dd`), or null for the latest day.
    public static FrameworkElement Build(InlineDashboardModel model, Color barColor, Palette palette, Action<string?>? openDetails = null)
    {
        var root = new StackPanel();
        var grid = new UniformGrid { Columns = 2 };
        foreach (var kpi in model.Kpis)
        {
            var block = new StackPanel { Margin = new Thickness(0, 0, 8, 6) };
            block.Children.Add(MenuElements.Text(kpi.Title, Typography.Caption - 1, palette.Secondary));
            block.Children.Add(MenuElements.Text(kpi.Value, kpi.Emphasis ? Typography.Headline : Typography.Subheadline, palette.Primary, FontWeights.SemiBold));
            grid.Children.Add(block);
        }
        root.Children.Add(grid);

        if (model.Points.Count > 0)
        {
            var maxValue = model.Points.Where(point => point.Value.HasValue).Select(point => point.Value!.Value).DefaultIfEmpty(0).Max();
            var scaleText = model.CurrencyCode != null && maxValue > 0
                ? CompactCurrency(maxValue, model.CurrencyCode)
                : " ";
            var header = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var hintText = openDetails != null ? L("windows_usage_details") + " ›" : " ";
            var hint = MenuElements.Text(hintText, Typography.Caption - 1, openDetails != null ? palette.AccentText : palette.Secondary);
            var label = MenuElements.Text(scaleText, Typography.Caption - 1, palette.Secondary);
            label.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(label, 1);
            header.Children.Add(hint);
            header.Children.Add(label);
            root.Children.Add(header);
            var bars = new MiniUsageBars(model, barColor, palette) { Height = 58 };
            bars.HoverChanged += summary =>
            {
                hint.Text = summary ?? hintText;
                hint.Foreground = Palette.Brush(summary == null && openDetails != null ? palette.AccentText : palette.Secondary);
                label.Visibility = summary == null ? Visibility.Visible : Visibility.Collapsed;
            };
            root.Children.Add(bars);
            if (openDetails != null)
            {
                bars.Cursor = Cursors.Hand;
                bars.DayClicked += date => openDetails(date);
                hint.Cursor = Cursors.Hand;
                hint.MouseLeftButtonUp += (_, args) =>
                {
                    args.Handled = true;
                    openDetails(null);
                };
            }
        }

        if (model.DetailLines.Count > 0)
        {
            var details = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var line in model.DetailLines)
            {
                var text = MenuElements.Text(line, Typography.Caption, palette.Secondary);
                text.Margin = new Thickness(0, 0, 0, 3);
                text.ToolTip = line;
                details.Children.Add(text);
            }
            root.Children.Add(details);
        }
        return root;
    }

    /// `UsageFormatter.compactCurrencyString`: whole units above one.
    private static string CompactCurrency(double value, string currencyCode)
    {
        var formatted = UsageFormatter.CurrencyString(value >= 1 ? Math.Round(value) : value, currencyCode);
        return value >= 1 && formatted.EndsWith(".00", StringComparison.Ordinal) ? formatted[..^3] : formatted;
    }
}

public sealed class MiniUsageBars : FrameworkElement
{
    private readonly InlineDashboardModel model;
    private readonly Color barColor;
    private readonly Palette palette;
    private int? selected;

    public MiniUsageBars(InlineDashboardModel model, Color barColor, Palette palette)
    {
        this.model = model;
        this.barColor = barColor;
        this.palette = palette;
    }

    public event Action<string?>? HoverChanged;

    public event Action<string>? DayClicked;

    private (double Spacing, double BarWidth) Layout()
    {
        var count = Math.Max(1, this.model.Points.Count);
        var spacing = count > 40 ? 1 : 2;
        var barWidth = Math.Max(1, (this.ActualWidth - spacing * (count - 1)) / count);
        return (spacing, barWidth);
    }

    private int? IndexAt(Point position)
    {
        var (spacing, barWidth) = this.Layout();
        var index = (int)(position.X / (barWidth + spacing));
        return index >= 0 && index < this.model.Points.Count ? index : null;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (this.IndexAt(e.GetPosition(this)) is { } index)
        {
            e.Handled = true;
            this.DayClicked?.Invoke(this.model.Points[index].Date);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var next = this.IndexAt(e.GetPosition(this));
        if (next != this.selected)
        {
            this.selected = next;
            this.InvalidateVisual();
            this.HoverChanged?.Invoke(next is { } i ? this.model.Points[i].HoverSummary : null);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        this.selected = null;
        this.InvalidateVisual();
        this.HoverChanged?.Invoke(null);
    }

    protected override void OnRender(DrawingContext context)
    {
        var height = this.ActualHeight;
        context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, this.ActualWidth, height));
        var maxValue = this.model.Points.Where(point => point.Value.HasValue).Select(point => point.Value!.Value).DefaultIfEmpty(0).Max();
        var (spacing, barWidth) = this.Layout();
        for (var i = 0; i < this.model.Points.Count; i++)
        {
            var point = this.model.Points[i];
            var x = i * (barWidth + spacing);
            var ratio = point.Value is { } value && maxValue > 0 ? value / maxValue : 0;
            var barHeight = point.Value == null ? 1 : ratio > 0 ? Math.Max(3, ratio * height) : 1;
            var opacity = point.Value == null ? 0 : 0.42 + Math.Max(0.18, ratio) * 0.58;
            var color = Color.FromArgb((byte)(255 * Math.Min(1, opacity)), this.barColor.R, this.barColor.G, this.barColor.B);
            var rect = new Rect(x, height - barHeight, barWidth, barHeight);
            context.DrawRoundedRectangle(new SolidColorBrush(color), null, rect, 1.5, 1.5);
            if (i == this.selected)
            {
                context.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(this.palette.Primary), 1), rect, 1.5, 1.5);
            }
        }
        var baseline = Color.FromArgb(0x38, this.palette.Secondary.R, this.palette.Secondary.G, this.palette.Secondary.B);
        context.DrawRectangle(new SolidColorBrush(baseline), null, new Rect(0, height - 1, this.ActualWidth, 1));
    }
}
