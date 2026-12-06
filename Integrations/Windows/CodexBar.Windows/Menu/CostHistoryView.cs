using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CodexBar.Windows.Data;
using CodexBar.Windows.Platform;
using CodexBar.Windows.Presentation;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows.Menu;

/// Port of `CostHistoryChartMenuView` (Sources/CodexBar/CostHistoryChartMenuView.swift): daily bars with a
/// Cost/Token picker, hover selection, per-model detail rows and the estimated total for the window.
public static class CostHistoryView
{
    private const double ChartHeight = 130;
    private const double OuterSpacing = 10;
    private const double DetailSpacing = 6;
    private const int MaxDetailRows = 6;

    public sealed record Day(DateTime Date, double? Cost, long? Tokens, int Incomplete, IReadOnlyList<CostModelBreakdown> Models);

    public static IReadOnlyList<Day> Days(CostPayload cost)
    {
        var parsed = cost.Daily
            .Select(entry => (Entry: entry, Ok: DateTime.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date), Date: date))
            .Where(item => item.Ok)
            .ToDictionary(item => item.Date.Date, item => item.Entry);
        if (parsed.Count == 0)
        {
            return Array.Empty<Day>();
        }
        var end = DateTime.Today > parsed.Keys.Max() ? DateTime.Today : parsed.Keys.Max();
        var windowDays = Math.Max(cost.HistoryDays ?? 30, 1);
        var start = end.AddDays(-(windowDays - 1));
        if (parsed.Keys.Min() < start)
        {
            start = parsed.Keys.Min();
        }
        var days = new List<Day>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            if (parsed.TryGetValue(date, out var entry))
            {
                var models = (entry.ModelBreakdowns ?? new List<CostModelBreakdown>())
                    .OrderByDescending(model => model.Cost ?? 0)
                    .ThenByDescending(model => model.TotalTokens ?? 0)
                    .ToList();
                days.Add(new Day(date, entry.TotalCost, entry.TotalTokens, entry.IncompleteRequestCount ?? 0, models));
            }
            else
            {
                days.Add(new Day(date, null, null, 0, Array.Empty<CostModelBreakdown>()));
            }
        }
        return days;
    }

    public static FrameworkElement Build(CostPayload cost, Color barColor, Palette palette, double width, bool startWithTokens = false)
    {
        var root = new StackPanel { Width = width, Margin = new Thickness(16, 10, 16, 10) };
        var days = Days(cost);
        var currency = cost.CurrencyCode ?? "USD";
        if (days.All(day => day.Cost == null && day.Tokens == null))
        {
            root.Children.Add(MenuElements.Text(L("No data available"), Typography.Footnote, palette.Secondary));
            return root;
        }

        var hasCost = days.Any(day => day.Cost.HasValue);
        var hasTokens = days.Any(day => day.Tokens.HasValue);
        var showTokens = startWithTokens || !hasCost;
        var chart = new CostHistoryChart(days, barColor, palette, currency) { ShowTokens = showTokens, Height = ChartHeight };
        root.Children.Add(chart);

        var detailPanel = new StackPanel { Margin = new Thickness(0, OuterSpacing, 0, 0) };
        void RenderDetail()
        {
            detailPanel.Children.Clear();
            var index = chart.SelectedIndex ?? DefaultIndex(days);
            if (index is not { } selected)
            {
                detailPanel.Children.Add(MenuElements.Text(L("Hover a bar for details"), Typography.Caption, palette.Secondary));
                return;
            }
            var day = days[selected];
            var dateText = day.Date.ToString(Culture.DateTimeFormat.MonthDayPattern, Culture);
            detailPanel.Children.Add(MenuElements.Text($"{dateText}: {Summary(day.Cost, day.Tokens, currency)}", Typography.Caption, palette.Secondary));
            foreach (var model in day.Models.Take(MaxDetailRows))
            {
                var row = new Grid { Margin = new Thickness(0, DetailSpacing, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(new Border { Width = 2, Background = Palette.Brush(barColor), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 1) });
                var texts = new StackPanel();
                texts.Children.Add(MenuElements.Text(ModelDisplayName(model.ModelName), Typography.Caption, palette.Secondary));
                texts.Children.Add(MenuElements.Text(Summary(model.Cost, model.TotalTokens, currency), Typography.Caption - 1, palette.Tertiary));
                Grid.SetColumn(texts, 1);
                row.Children.Add(texts);
                detailPanel.Children.Add(row);
            }
            if (day.Models.Count > MaxDetailRows)
            {
                var more = MenuElements.Text(L("+ %d more", day.Models.Count - MaxDetailRows), Typography.Caption - 1, palette.Tertiary);
                more.Margin = new Thickness(10, DetailSpacing, 0, 0);
                detailPanel.Children.Add(more);
            }
        }

        if (hasCost && hasTokens)
        {
            var pickerHost = MetricPicker(chart, palette, RenderDetail);
            pickerHost.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(pickerHost);
        }

        root.Children.Add(detailPanel);
        chart.SelectionChanged += RenderDetail;
        RenderDetail();

        var total = days.Where(day => day.Cost.HasValue).Sum(day => day.Cost!.Value);
        var incomplete = days.Sum(day => day.Incomplete);
        if (hasCost || incomplete > 0)
        {
            var windowLabel = cost.HistoryLabel != null ? L(cost.HistoryLabel) : L("Last %d days", cost.HistoryDays ?? 30);
            var totalText = L(incomplete > 0 ? "Est. subtotal (%@): %@" : "Est. total (%@): %@", windowLabel,
                hasCost ? UsageFormatter.CurrencyString(cost.Last30DaysCostUSD ?? total, currency) : "—")
                + UsageFormatter.IncompleteUsageSuffix(incomplete);
            var totalBlock = MenuElements.Text(totalText, Typography.Caption, palette.Secondary);
            totalBlock.Margin = new Thickness(0, OuterSpacing, 0, 0);
            root.Children.Add(totalBlock);
            var disclaimer = UsageFormatter.IncompleteUsageNote(incomplete) ?? L("Estimated from local logs · may differ from your bill");
            var disclaimerBlock = MenuElements.Text(disclaimer, Typography.Caption - 1, palette.Tertiary);
            disclaimerBlock.ToolTip = disclaimer;
            disclaimerBlock.Margin = new Thickness(0, 2, 0, 0);
            root.Children.Add(disclaimerBlock);
        }
        return root;
    }

    /// The Cost / Token segmented picker above the detail rows.
    public static FrameworkElement MetricPicker(CostHistoryChart chart, Palette palette, Action changed)
    {
        var picker = new StackPanel { Orientation = Orientation.Horizontal };
        Border? costSegment = null;
        Border? tokenSegment = null;
        void UpdatePicker()
        {
            costSegment!.Background = Palette.Brush(chart.ShowTokens ? Colors.Transparent : palette.Fill);
            tokenSegment!.Background = Palette.Brush(chart.ShowTokens ? palette.Fill : Colors.Transparent);
        }
        Border Segment(string title, bool tokens)
        {
            var label = MenuElements.Text(title, Typography.Caption, palette.Primary);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var segment = new Border { Width = 66, Height = 22, CornerRadius = new CornerRadius(5), Child = label, Cursor = Cursors.Hand };
            segment.MouseLeftButtonUp += (_, args) =>
            {
                args.Handled = true;
                chart.ShowTokens = tokens;
                UpdatePicker();
                changed();
            };
            return segment;
        }
        costSegment = Segment(L("Cost"), false);
        tokenSegment = Segment(L("Token"), true);
        picker.Children.Add(costSegment);
        picker.Children.Add(tokenSegment);
        UpdatePicker();
        return new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderBrush = Palette.Brush(palette.Separator),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = picker,
        };
    }

    /// Latest day with data, like `defaultSelectedDateKey`.
    public static int? DefaultIndex(IReadOnlyList<Day> days)
    {
        for (var i = days.Count - 1; i >= 0; i--)
        {
            if (days[i].Cost.HasValue || days[i].Tokens.HasValue)
            {
                return i;
            }
        }
        return null;
    }

    public static string Summary(double? cost, long? tokens, string currency)
    {
        var costText = cost.HasValue ? UsageFormatter.CurrencyString(cost.Value, currency) : "—";
        return tokens.HasValue ? $"{costText} · {L("%@ tokens", UsageFormatter.TokenCountString(tokens.Value))}" : costText;
    }

    /// Port of `UsageFormatter.modelDisplayName`: strips date suffixes such as `-20250514`.
    public static string ModelDisplayName(string raw)
    {
        var cleaned = raw.Trim();
        if (cleaned.Length == 0)
        {
            return raw;
        }
        if (cleaned == "codex-auto-review")
        {
            return "Codex Auto Review";
        }
        foreach (var pattern in new[] { @"(?:-|\s)\d{8}$", @"(?:-|\s)\d{4}-\d{2}-\d{2}$", @"\s\d{4}\s\d{4}$" })
        {
            var match = System.Text.RegularExpressions.Regex.Match(cleaned, pattern);
            if (match.Success)
            {
                cleaned = cleaned[..match.Index];
                break;
            }
        }
        cleaned = cleaned.TrimEnd(' ', '\t', '-');
        return cleaned.Length == 0 ? raw : cleaned;
    }
}

/// Bar chart drawn directly (no Swift Charts on Windows): leading y-axis labels, three date labels, peak cap.
public sealed class CostHistoryChart : FrameworkElement
{
    private const double AxisWidth = 44;
    private const double LabelHeight = 16;
    private const double BarWidthRatio = 0.62;
    private readonly IReadOnlyList<CostHistoryView.Day> days;
    private readonly Color barColor;
    private readonly Palette palette;
    private readonly string currency;
    private bool showTokens;

    public CostHistoryChart(IReadOnlyList<CostHistoryView.Day> days, Color barColor, Palette palette, string currency)
    {
        this.days = days;
        this.barColor = barColor;
        this.palette = palette;
        this.currency = currency;
        this.Cursor = Cursors.Arrow;
    }

    public event Action? SelectionChanged;

    private int? hoverIndex;
    private int? pinnedIndex;

    /// Hovered day, else the clicked one.
    public int? SelectedIndex => this.hoverIndex ?? this.pinnedIndex;

    /// When set, clicking a bar keeps it selected after the pointer leaves (the detail panel's day picker).
    public bool PinsOnClick { get; init; }

    public event Action<int>? DayPinned;

    public int? PinnedIndex
    {
        get => this.pinnedIndex;
        set
        {
            this.pinnedIndex = value;
            this.InvalidateVisual();
        }
    }

    public bool ShowTokens
    {
        get => this.showTokens;
        set
        {
            this.showTokens = value;
            this.InvalidateVisual();
        }
    }

    private double Value(CostHistoryView.Day day) => this.showTokens ? day.Tokens ?? 0 : day.Cost ?? 0;

    private bool HasValue(CostHistoryView.Day day) => this.showTokens ? day.Tokens.HasValue : day.Cost.HasValue;

    private Rect PlotRect => new(AxisWidth, 4, Math.Max(1, this.ActualWidth - AxisWidth), Math.Max(1, this.ActualHeight - LabelHeight - 4));

    private int? IndexAt(Point position)
    {
        var plot = this.PlotRect;
        if (position.X < plot.Left || position.X > plot.Right || this.days.Count == 0)
        {
            return null;
        }
        return Math.Clamp((int)((position.X - plot.Left) / (plot.Width / this.days.Count)), 0, this.days.Count - 1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = this.IndexAt(e.GetPosition(this));
        if (index != this.hoverIndex)
        {
            this.hoverIndex = index;
            this.InvalidateVisual();
            this.SelectionChanged?.Invoke();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        this.hoverIndex = null;
        this.InvalidateVisual();
        this.SelectionChanged?.Invoke();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!this.PinsOnClick || this.IndexAt(e.GetPosition(this)) is not { } index)
        {
            return;
        }
        e.Handled = true;
        this.pinnedIndex = index;
        this.InvalidateVisual();
        this.DayPinned?.Invoke(index);
    }

    private string AxisLabel(double value)
    {
        if (this.showTokens)
        {
            return UsageFormatter.TokenCountString((long)Math.Round(value));
        }
        return value >= 10 || value == 0
            ? UsageFormatter.CurrencyString(Math.Round(value), this.currency).Replace(".00", "")
            : UsageFormatter.CurrencyString(value, this.currency);
    }

    private FormattedText Label(string text, Color color) => new(
        text,
        Localization.Culture,
        FlowDirection.LeftToRight,
        new Typeface(Typography.Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
        10,
        new SolidColorBrush(color),
        VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext context)
    {
        var plot = this.PlotRect;
        context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, this.ActualWidth, this.ActualHeight));
        if (this.days.Count == 0)
        {
            return;
        }
        var maxValue = Math.Max(this.days.Max(this.Value), this.showTokens ? 1 : 0.01);
        var slot = plot.Width / this.days.Count;
        var barWidth = Math.Max(1, slot * BarWidthRatio);

        foreach (var fraction in new[] { 0.0, 0.5, 1.0 })
        {
            var y = plot.Bottom - plot.Height * fraction;
            var label = this.Label(this.AxisLabel(maxValue * fraction), this.palette.Tertiary);
            context.DrawText(label, new Point(Math.Max(0, AxisWidth - label.Width - 6), y - label.Height / 2));
        }

        if (this.pinnedIndex is { } pinned)
        {
            context.DrawRectangle(new SolidColorBrush(this.palette.Fill), null, new Rect(plot.Left + slot * pinned, plot.Top, slot, plot.Height));
        }
        if (this.hoverIndex is { } hovered && hovered != this.pinnedIndex)
        {
            context.DrawRectangle(new SolidColorBrush(this.palette.Fill), null, new Rect(plot.Left + slot * hovered, plot.Top, slot, plot.Height));
        }

        var peakIndex = -1;
        var peak = 0.0;
        for (var i = 0; i < this.days.Count; i++)
        {
            if (this.Value(this.days[i]) > peak)
            {
                peak = this.Value(this.days[i]);
                peakIndex = i;
            }
        }
        var barBrush = new SolidColorBrush(this.barColor);
        for (var i = 0; i < this.days.Count; i++)
        {
            var day = this.days[i];
            if (!this.HasValue(day))
            {
                continue;
            }
            var height = plot.Height * this.Value(day) / maxValue;
            var x = plot.Left + slot * i + (slot - barWidth) / 2;
            if (height > 0)
            {
                context.DrawRectangle(barBrush, null, new Rect(x, plot.Bottom - height, barWidth, height));
            }
            if (i == peakIndex && height > 0)
            {
                // Yellow cap marks the peak day, like the Mac chart.
                var cap = Math.Min(height, Math.Max(2, plot.Height * 0.04));
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xFF, 0xCC, 0x00)), null, new Rect(x, plot.Bottom - height, barWidth, cap));
            }
            if (day.Incomplete > 0)
            {
                var center = new Point(x + barWidth / 2, plot.Bottom - height - 4);
                var diamond = new StreamGeometry();
                using (var g = diamond.Open())
                {
                    g.BeginFigure(new Point(center.X, center.Y - 3), true, true);
                    g.LineTo(new Point(center.X + 3, center.Y), true, false);
                    g.LineTo(new Point(center.X, center.Y + 3), true, false);
                    g.LineTo(new Point(center.X - 3, center.Y), true, false);
                }
                context.DrawGeometry(new SolidColorBrush(this.palette.Secondary), null, diamond);
            }
        }

        var axisIndexes = new SortedSet<int> { 0, this.days.Count / 2, this.days.Count - 1 };
        foreach (var index in axisIndexes)
        {
            var label = this.Label(this.days[index].Date.ToString(Localization.Culture.DateTimeFormat.MonthDayPattern, Localization.Culture), this.palette.Tertiary);
            var center = plot.Left + slot * index + slot / 2;
            var left = Math.Clamp(center - label.Width / 2, plot.Left, Math.Max(plot.Left, this.ActualWidth - label.Width));
            context.DrawText(label, new Point(left, plot.Bottom + 3));
        }
    }
}
