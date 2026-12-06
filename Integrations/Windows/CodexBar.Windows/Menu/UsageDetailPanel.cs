using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CodexBar.Windows.Data;
using CodexBar.Windows.Platform;
using CodexBar.Windows.Presentation;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows.Menu;

/// Expanded usage beside the menu, opened from the card's inline chart: the full daily chart, the picked day's
/// models and (for Codex) every session's usage on that day from the local session index.
public sealed class UsageDetailPanel : Border
{
    private const double PanelWidth = 360;
    private const double ChartHeight = 150;
    private const int SessionPageSize = 20;

    private readonly ProviderCatalogEntry entry;
    private readonly CostPayload cost;
    private readonly UsageStore store;
    private readonly Palette palette;
    private readonly Color barColor;
    private readonly string currency;
    private readonly IReadOnlyList<CostHistoryView.Day> days;
    private readonly CostHistoryChart chart;
    private readonly StackPanel dayHost = new();
    private readonly StackPanel sessionHost = new();
    private int selectedIndex;
    private List<(LocalUsageSession Session, LocalUsageDay Day)> daySessions = new();
    private readonly Dictionary<string, int> subagentCounts = new();
    private readonly Dictionary<string, List<LocalUsageSession>> families = new();
    private int shownSessions;

    public UsageDetailPanel(ProviderCatalogEntry entry, CostPayload cost, UsageStore store, Palette palette, string? initialDate, double maxHeight)
    {
        this.entry = entry;
        this.cost = cost;
        this.store = store;
        this.palette = palette;
        this.barColor = CardModelBuilder.BrandColor(entry);
        this.currency = cost.CurrencyCode ?? "USD";
        this.days = CostHistoryView.Days(cost);

        var root = new StackPanel { Width = PanelWidth - 32, Margin = new Thickness(16, 12, 16, 12) };
        this.Child = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = maxHeight,
            Content = root,
            Focusable = false,
        };

        var hasCost = this.days.Any(day => day.Cost.HasValue);
        var hasTokens = this.days.Any(day => day.Tokens.HasValue);
        this.chart = new CostHistoryChart(this.days, this.barColor, palette, this.currency)
        {
            ShowTokens = !hasCost,
            Height = ChartHeight,
            PinsOnClick = true,
        };
        this.selectedIndex = this.IndexOf(initialDate) ?? CostHistoryView.DefaultIndex(this.days) ?? Math.Max(0, this.days.Count - 1);
        this.chart.PinnedIndex = this.days.Count > 0 ? this.selectedIndex : null;

        root.Children.Add(this.chart);
        this.chart.DayPinned += index =>
        {
            this.selectedIndex = index;
            this.RenderDay();
            this.RenderSessions();
        };

        if (hasCost && hasTokens)
        {
            var picker = CostHistoryView.MetricPicker(this.chart, palette, () => { });
            picker.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(picker);
        }

        this.dayHost.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(this.dayHost);
        if (entry.Provider == "codex")
        {
            var divider = MenuElements.Divider(palette);
            divider.Margin = new Thickness(0, 14, 0, 10);
            root.Children.Add(divider);
            root.Children.Add(this.sessionHost);
        }

        var disclaimer = MenuElements.Text(L("Estimated from local logs · may differ from your bill"), Typography.Caption - 1, palette.Tertiary, wrapping: TextWrapping.Wrap);
        disclaimer.Margin = new Thickness(0, 12, 0, 0);
        root.Children.Add(disclaimer);

        this.RenderDay();
        this.RenderSessions();
        if (entry.Provider == "codex")
        {
            this.LoadSessions();
        }
    }

    private async void LoadSessions()
    {
        var previous = this.store.LocalUsage;
        var snapshot = await this.store.LoadLocalUsageAsync();
        if (!ReferenceEquals(snapshot, previous) || snapshot == null)
        {
            this.RenderSessions();
        }
    }

    private int? IndexOf(string? date)
    {
        if (date == null || !DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return null;
        }
        for (var i = 0; i < this.days.Count; i++)
        {
            if (this.days[i].Date == parsed.Date)
            {
                return i;
            }
        }
        return null;
    }

    // MARK: - Day

    private void RenderDay()
    {
        this.dayHost.Children.Clear();
        if (this.days.Count == 0)
        {
            this.dayHost.Children.Add(MenuElements.Text(L("No data available"), Typography.Footnote, this.palette.Secondary));
            return;
        }
        var day = this.days[this.selectedIndex];
        this.dayHost.Children.Add(MenuElements.Text(day.Date.ToString(Culture.DateTimeFormat.LongDatePattern, Culture), Typography.Body, this.palette.Primary, FontWeights.SemiBold));
        var summary = day.Cost == null && day.Tokens == null
            ? L("windows_no_day_usage")
            : CostHistoryView.Summary(day.Cost, day.Tokens, this.currency) + UsageFormatter.IncompleteUsageSuffix(day.Incomplete);
        var summaryBlock = MenuElements.Text(summary, Typography.Caption, this.palette.Secondary);
        summaryBlock.Margin = new Thickness(0, 3, 0, 4);
        this.dayHost.Children.Add(summaryBlock);
        foreach (var model in day.Models)
        {
            this.dayHost.Children.Add(this.ValueRow(
                CostHistoryView.ModelDisplayName(model.ModelName),
                model.Cost is { } modelCost ? this.Money(modelCost) : L("windows_cost_not_counted"),
                model.TotalTokens is { } tokens ? L("windows_tokens", UsageFormatter.TokenCountString(tokens)) : null));
        }
    }

    private FrameworkElement ValueRow(string title, string value, string? detail, bool showsBar = true)
    {
        var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(showsBar ? 10 : 0) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (showsBar)
        {
            row.Children.Add(new Border { Width = 2, Background = Palette.Brush(this.barColor), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 1) });
        }
        var texts = new StackPanel();
        texts.Children.Add(MenuElements.Text(title, Typography.Caption, this.palette.Primary, showsBar ? null : FontWeights.SemiBold));
        if (detail != null)
        {
            texts.Children.Add(MenuElements.Text(detail, Typography.Caption - 1, this.palette.Tertiary));
        }
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        var amount = MenuElements.Text(value, Typography.Caption, this.palette.Primary, FontWeights.SemiBold);
        amount.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(amount, 2);
        row.Children.Add(amount);
        return row;
    }

    // MARK: - Sessions

    private void RenderSessions()
    {
        if (this.entry.Provider != "codex" || this.days.Count == 0)
        {
            return;
        }
        this.sessionHost.Children.Clear();
        var day = this.days[this.selectedIndex];
        var dayKey = day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var snapshot = this.store.LocalUsage;
        this.daySessions = snapshot == null
            ? new List<(LocalUsageSession, LocalUsageDay)>()
            : this.GroupedDaySessions(snapshot, dayKey)
                .OrderByDescending(item => item.Day.EstimatedCostUSD ?? 0)
                .ThenByDescending(item => item.Day.TotalTokens)
                .ToList();

        var header = MenuElements.Text(L("windows_day_sessions", this.DateText(day.Date), this.daySessions.Count), Typography.Body, this.palette.Primary, FontWeights.SemiBold);
        header.Margin = new Thickness(0, 0, 0, 8);
        this.sessionHost.Children.Add(header);
        if (snapshot == null)
        {
            var text = this.store.IsLoadingLocalUsage ? L("windows_loading_sessions") : L("windows_sessions_unavailable");
            this.sessionHost.Children.Add(MenuElements.Text(text, Typography.Caption, this.palette.Secondary));
            return;
        }
        if (this.daySessions.Count == 0)
        {
            this.sessionHost.Children.Add(MenuElements.Text(L("windows_no_day_sessions"), Typography.Caption, this.palette.Secondary));
        }
        var list = new StackPanel();
        this.sessionHost.Children.Add(list);
        this.shownSessions = 0;
        var more = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderBrush = Palette.Brush(this.palette.Separator),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(0, 2, 0, 0),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
        };
        var moreText = MenuElements.Text("", Typography.Caption, this.palette.Primary);
        moreText.HorizontalAlignment = HorizontalAlignment.Center;
        more.Child = moreText;
        more.MouseEnter += (_, _) => more.Background = Palette.Brush(this.palette.Fill);
        more.MouseLeave += (_, _) => more.Background = Brushes.Transparent;
        void ShowPage()
        {
            var end = Math.Min(this.shownSessions + SessionPageSize, this.daySessions.Count);
            for (; this.shownSessions < end; this.shownSessions++)
            {
                var (session, daily) = this.daySessions[this.shownSessions];
                list.Children.Add(this.SessionCard(session, daily, day.Date));
            }
            var remaining = this.daySessions.Count - this.shownSessions;
            moreText.Text = L("windows_load_more_sessions", remaining);
            more.Visibility = remaining > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        more.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            ShowPage();
        };
        this.sessionHost.Children.Add(more);
        ShowPage();

        if (day.Tokens is { } dayTokens)
        {
            var attributed = this.daySessions.Sum(item => item.Day.TotalTokens);
            var missing = dayTokens - attributed;
            if (missing > Math.Max(10_000, dayTokens * 0.02))
            {
                var notice = MenuElements.Text(L("windows_unattributed_tokens", UsageFormatter.TokenCountString(missing)), Typography.Caption - 1, this.palette.Tertiary, wrapping: TextWrapping.Wrap);
                notice.Margin = new Thickness(0, 6, 0, 0);
                this.sessionHost.Children.Add(notice);
            }
        }
    }

    /// One entry per top-level session: subagent threads are folded into the session that spawned them, and
    /// subagents whose parent is outside the index are left to the unattributed note.
    private IEnumerable<(LocalUsageSession Session, LocalUsageDay Day)> GroupedDaySessions(LocalUsageSnapshot snapshot, string dayKey)
    {
        this.subagentCounts.Clear();
        var byId = snapshot.Sessions.GroupBy(session => session.Id).ToDictionary(group => group.Key, group => group.First());
        string? Root(LocalUsageSession session)
        {
            var current = session;
            for (var depth = 0; current.ParentSessionId is { } parent && depth < 16; depth++)
            {
                if (!byId.TryGetValue(parent, out var next))
                {
                    return null;
                }
                current = next;
            }
            return current.ParentSessionId == null ? current.Id : null;
        }

        this.families.Clear();
        foreach (var session in snapshot.Sessions)
        {
            if (Root(session) is { } owner)
            {
                if (!this.families.TryGetValue(owner, out var members))
                {
                    this.families[owner] = members = new List<LocalUsageSession>();
                }
                members.Add(session);
            }
        }

        var grouped = new Dictionary<string, List<LocalUsageDay>>();
        foreach (var session in snapshot.Sessions)
        {
            var daily = session.Daily.FirstOrDefault(point => point.Day == dayKey && (point.TotalTokens > 0 || point.EstimatedCostUSD > 0));
            if (daily == null || Root(session) is not { } root)
            {
                continue;
            }
            if (!grouped.TryGetValue(root, out var days))
            {
                grouped[root] = days = new List<LocalUsageDay>();
            }
            days.Add(daily);
            if (session.Id != root)
            {
                this.subagentCounts[root] = this.subagentCounts.GetValueOrDefault(root) + 1;
            }
        }
        return grouped.Select(pair => (byId[pair.Key], pair.Value.Count == 1 ? pair.Value[0] : MergeDays(dayKey, pair.Value)));
    }

    private static LocalUsageDay MergeDays(string dayKey, List<LocalUsageDay> days)
    {
        var models = days
            .SelectMany(day => day.Models)
            .GroupBy(model => model.Model)
            .Select(group => new LocalUsageDayModel
            {
                Model = group.Key,
                TotalTokens = group.Sum(model => model.TotalTokens),
                InputTokens = group.All(model => model.InputTokens.HasValue) ? group.Sum(model => model.InputTokens!.Value) : null,
                CachedInputTokens = group.Sum(model => model.CachedInputTokens),
                EstimatedCostUSD = group.Any(model => model.EstimatedCostUSD.HasValue) ? group.Sum(model => model.EstimatedCostUSD ?? 0) : null,
            })
            .OrderByDescending(model => model.EstimatedCostUSD ?? 0)
            .ThenByDescending(model => model.TotalTokens)
            .ToList();
        return new LocalUsageDay
        {
            Day = dayKey,
            TotalTokens = days.Sum(day => day.TotalTokens),
            CachedInputTokens = days.Sum(day => day.CachedInputTokens ?? 0),
            EstimatedCostUSD = days.Any(day => day.EstimatedCostUSD.HasValue) ? days.Sum(day => day.EstimatedCostUSD ?? 0) : null,
            Models = models,
        };
    }

    private FrameworkElement SessionCard(LocalUsageSession session, LocalUsageDay daily, DateTime day)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(7),
            BorderBrush = Palette.Brush(this.palette.Separator),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 6),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
        };
        var content = new StackPanel();
        card.Child = content;

        var title = CleanTitle(session.DisplayTitle);
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleBlock = MenuElements.Text(title, Typography.Caption + 0.5, this.palette.Primary, FontWeights.SemiBold);
        titleBlock.ToolTip = title;
        top.Children.Add(titleBlock);
        if (session.LatestActivity is { } latest)
        {
            var local = latest.ToLocalTime().DateTime;
            var timeText = local.Date == day.Date
                ? local.ToString("HH:mm", Culture)
                : $"{local.ToString(Culture.DateTimeFormat.MonthDayPattern, Culture)} {local.ToString("HH:mm", Culture)}";
            var time = MenuElements.Text(timeText, Typography.Caption - 1, this.palette.Tertiary);
            time.Margin = new Thickness(8, 1, 0, 0);
            Grid.SetColumn(time, 1);
            top.Children.Add(time);
        }
        content.Children.Add(top);

        var models = daily.Models.Count > 0
            ? string.Join(" · ", daily.Models.Select(model => CostHistoryView.ModelDisplayName(model.Model)))
            : session.TopModel != null ? CostHistoryView.ModelDisplayName(session.TopModel) : "";
        var middle = new Grid { Margin = new Thickness(0, 3, 0, 0) };
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        middle.Children.Add(MenuElements.Text(models, Typography.Caption - 1, this.palette.Secondary));
        var costText = daily.EstimatedCostUSD is { } dayCost ? this.Money(dayCost) : L("windows_cost_not_counted");
        var costBlock = MenuElements.Text(costText, Typography.Caption, this.palette.Primary, FontWeights.SemiBold);
        costBlock.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(costBlock, 1);
        middle.Children.Add(costBlock);
        content.Children.Add(middle);

        var bottom = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var inputTokens = daily.Models.All(model => model.InputTokens.HasValue) && daily.Models.Count > 0
            ? daily.Models.Sum(model => model.InputTokens!.Value)
            : (long?)null;
        var tokenText = TokenLine(daily.TotalTokens, daily.CachedInputTokens ?? 0, inputTokens);
        bottom.Children.Add(MenuElements.Text(tokenText, Typography.Caption - 1, this.palette.Secondary));
        var chevron = new TextBlock
        {
            Text = "\uE76C",
            FontFamily = Typography.Symbols,
            FontSize = 9,
            Foreground = Palette.Brush(this.palette.Tertiary),
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(0),
        };
        Grid.SetColumn(chevron, 1);
        bottom.Children.Add(chevron);
        content.Children.Add(bottom);

        StackPanel? details = null;
        card.MouseEnter += (_, _) => card.Background = Palette.Brush(this.palette.Fill);
        card.MouseLeave += (_, _) => card.Background = Brushes.Transparent;
        card.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            if (details == null)
            {
                details = this.SessionModels(session, daily, day, this.subagentCounts.GetValueOrDefault(session.Id));
                content.Children.Add(details);
            }
            else
            {
                details.Visibility = details.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            }
            chevron.RenderTransform = new RotateTransform(details.Visibility == Visibility.Visible ? 90 : 0);
        };
        return card;
    }

    /// The day's per-model split for one session, like the earlier Windows history window.
    private StackPanel SessionModels(LocalUsageSession session, LocalUsageDay daily, DateTime day, int subagents)
    {
        var details = new StackPanel { Margin = new Thickness(0, 7, 0, 0) };
        var divider = MenuElements.Divider(this.palette);
        divider.Margin = new Thickness(0, 0, 0, 2);
        details.Children.Add(divider);

        // Whole session (the local index reaches back a year), subagents included.
        var family = this.families.GetValueOrDefault(session.Id) ?? new List<LocalUsageSession> { session };
        var totalTokens = family.Sum(member => member.Totals?.TotalTokens ?? 0);
        var cachedTokens = family.Sum(member => member.Totals?.CachedInputTokens ?? 0);
        var inputTokens = family.All(member => member.Totals?.InputTokens.HasValue == true)
            ? family.Sum(member => member.Totals!.InputTokens!.Value)
            : (long?)null;
        var totalCost = family.Sum(member => member.CostEstimate?.KnownUSD ?? 0);
        details.Children.Add(this.ValueRow(
            L("windows_session_total"),
            this.Money(totalCost),
            TokenLine(totalTokens, cachedTokens, inputTokens),
            showsBar: false));

        var dayHeader = MenuElements.Text(L("windows_day_by_model", this.DateText(day)), Typography.Caption - 1, this.palette.Secondary, FontWeights.SemiBold);
        dayHeader.Margin = new Thickness(0, 10, 0, 0);
        details.Children.Add(dayHeader);
        if (daily.Models.Count == 0)
        {
            var empty = MenuElements.Text(L("windows_no_model_details"), Typography.Caption - 1, this.palette.Tertiary);
            empty.Margin = new Thickness(0, 4, 0, 0);
            details.Children.Add(empty);
            return details;
        }
        foreach (var model in daily.Models)
        {
            var row = this.ValueRow(
                CostHistoryView.ModelDisplayName(model.Model),
                model.EstimatedCostUSD is { } cost ? this.Money(cost) : L("windows_cost_not_counted"),
                TokenLine(model.TotalTokens, model.CachedInputTokens, model.InputTokens));
            details.Children.Add(row);
        }
        if (subagents > 0)
        {
            var note = MenuElements.Text(L("windows_includes_subagents", subagents), Typography.Caption - 1, this.palette.Tertiary);
            note.Margin = new Thickness(10, 6, 0, 0);
            details.Children.Add(note);
        }
        return details;
    }

    /// "2.7M token · 2.4M cached · cache rate 89%"; the rate is cached share of input tokens.
    private static string TokenLine(long totalTokens, long cachedTokens, long? inputTokens)
    {
        var parts = new List<string> { L("windows_tokens", UsageFormatter.TokenCountString(totalTokens)) };
        if (cachedTokens > 0)
        {
            parts.Add(L("windows_session_cached", UsageFormatter.TokenCountString(cachedTokens)));
            var denominator = inputTokens is > 0 ? inputTokens.Value : totalTokens;
            if (denominator > 0)
            {
                var rate = Math.Min(1, (double)cachedTokens / denominator);
                parts.Add(L("windows_cache_rate", rate.ToString("0%", CultureInfo.InvariantCulture)));
            }
        }
        return string.Join(" · ", parts);
    }

    // MARK: - Formatting

    private string Money(double value) => UsageFormatter.CurrencyString(value, this.currency);

    private string DateText(DateTime date) => date.ToString(Culture.DateTimeFormat.MonthDayPattern, Culture);

    /// Codex titles are the first user message, which may start with attachment boilerplate. Sessions without one
    /// get the indexer's "Dec 2, 2026 at 1:31 AM · model" fallback; the card already shows time and model.
    public static string CleanTitle(string raw)
    {
        var text = raw ?? "";
        if (Regex.IsMatch(text, @"^[A-Z][a-z]{2} \d{1,2}, \d{4} at \d{1,2}:\d{2}\s?[AP]M · \S+$"))
        {
            return L("windows_untitled_session");
        }
        const string requestMarker = "## My request:";
        var marker = text.IndexOf(requestMarker, StringComparison.Ordinal);
        if (marker >= 0)
        {
            text = text[(marker + requestMarker.Length)..];
        }
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }
            return Regex.Replace(trimmed, @"\s+", " ");
        }
        return L("windows_untitled_session");
    }
}
