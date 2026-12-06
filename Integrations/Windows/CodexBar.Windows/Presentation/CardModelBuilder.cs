using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using CodexBar.Windows.Data;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows.Presentation;

/// Builds the menu card from CLI payloads, following `UsageMenuCardView.Model` in the Mac app
/// (MenuCardView.swift, MenuCardView+ModelHelpers.swift, MenuCardView+Costs.swift).
public static class CardModelBuilder
{
    public sealed record Input(
        ProviderCatalogEntry Entry,
        ProviderPayload? Payload,
        CostPayload? Cost,
        string? Error,
        bool IsRefreshing,
        bool IsStale,
        bool IsRefreshingCost,
        AppSettings Settings,
        Color LabelColor,
        DateTimeOffset Now);

    public static CardModel Build(Input input)
    {
        var usage = input.Payload?.Usage;
        var labels = input.Payload?.RateWindowLabels;
        var settings = input.Settings;
        var showUsed = settings.UsageBarsShowUsed;
        var resetStyle = settings.ResetTimesShowAbsolute ? ResetTimeDisplayStyle.Absolute : ResetTimeDisplayStyle.Countdown;
        var thresholds = settings.QuotaWarningNotificationsEnabled && settings.QuotaWarningMarkersVisible
            ? settings.QuotaWarningThresholds
            : new List<int>();

        var metrics = new List<MetricModel>();
        if (usage != null)
        {
            void Add(string id, string title, RateWindow? window, PacePayload? pace)
            {
                if (window == null)
                {
                    return;
                }
                metrics.Add(BuildMetric(id, title, window, pace, showUsed, resetStyle, settings.PaceVisible, thresholds, input.Now));
            }

            Add("primary", L(labels?.Primary ?? input.Entry.SessionLabel), usage.Primary, input.Payload?.Pace?.Primary);
            Add("secondary", L(labels?.Secondary ?? input.Entry.WeeklyLabel), usage.Secondary, input.Payload?.Pace?.Secondary);
            if (labels?.Tertiary != null || input.Entry.SupportsOpus)
            {
                Add("tertiary", L(labels?.Tertiary ?? input.Entry.OpusLabel ?? "Sonnet"), usage.Tertiary, input.Payload?.Pace?.Tertiary);
            }
            foreach (var extra in usage.ExtraRateWindows ?? new List<NamedRateWindow>())
            {
                if (extra.Window == null || !extra.UsageKnown)
                {
                    continue;
                }
                Add("extra-" + extra.Id, L(extra.Title), extra.Window, null);
            }
        }

        var subtitle = Subtitle(input);
        var email = AccountEmail(usage);
        if (settings.HidePersonalInfo && email.Length > 0)
        {
            email = RedactEmail(email);
        }

        var credits = input.Payload?.Credits;
        string? creditsText = null;
        if (credits != null && input.Entry.SupportsCredits && settings.ShowOptionalCreditsAndExtraUsage)
        {
            creditsText = UsageFormatter.CreditsString(credits.Remaining);
        }

        var providerCost = ProviderCostSection(usage?.ProviderCost, creditsText != null, settings);
        var inlineDashboard = InlineDashboard(input);
        // The inline dashboard replaces the plain cost lines, as `costSummaryInlineEnabled` does on the Mac.
        var tokenUsage = inlineDashboard == null ? TokenUsageSection(input) : null;
        var detailRows = new List<(string, string)>();
        foreach (var section in usage?.Details ?? new List<ProviderDetailSection>())
        {
            foreach (var row in section.Rows)
            {
                var value = string.Join(" · ", new[] { row.Value, row.SecondaryValue }.Where(v => !string.IsNullOrWhiteSpace(v)));
                if (value.Length > 0)
                {
                    detailRows.Add((L(row.Label), value));
                }
            }
        }

        var resetCredits = input.Entry.Provider == "codex" ? LimitResetCredits(usage?.CodexResetCredits, resetStyle, input.Now) : null;
        string? placeholder = null;
        if (metrics.Count == 0 && creditsText == null && providerCost == null && resetCredits == null)
        {
            if (usage != null && !usage.HasRateLimitWindows && detailRows.Count == 0)
            {
                placeholder = L("Limits not available");
            }
            else if (usage == null)
            {
                placeholder = input.IsRefreshing ? null : L("No usage yet");
            }
        }

        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(input.Payload?.Diagnostic))
        {
            notes.Add(input.Payload!.Diagnostic!.Trim());
        }

        return new CardModel
        {
            LimitResetCredits = resetCredits,
            InlineDashboard = inlineDashboard,
            UsageNotes = notes,
            Provider = input.Entry.Provider,
            ProviderName = ProviderTitle(input),
            Email = email,
            SubtitleText = subtitle.Text,
            SubtitleStyle = subtitle.Style,
            PlanText = PlanText(input.Entry, usage),
            Metrics = metrics,
            DetailRows = detailRows,
            CreditsText = creditsText,
            ProviderCost = providerCost,
            TokenUsage = tokenUsage,
            Placeholder = placeholder,
            ProgressColor = input.Entry.ProgressUsesBrandColor ? BrandColor(input.Entry) : input.LabelColor,
            IsStale = input.IsStale,
        };
    }

    /// Port of `LimitResetCreditsPresentation.make`: available, unexpired credits, soonest expiry first; at most four
    /// expiries in the summary, the rest folded into "+N".
    private static LimitResetCreditsModel? LimitResetCredits(CodexResetCreditsSnapshot? snapshot, ResetTimeDisplayStyle style, DateTimeOffset now)
    {
        if (snapshot == null)
        {
            return null;
        }
        var available = snapshot.Credits
            .Where(credit => credit.Status == "available" && (credit.ExpiresAt == null || credit.ExpiresAt > now))
            .OrderBy(credit => credit.ExpiresAt == null ? 1 : 0)
            .ThenBy(credit => credit.ExpiresAt)
            .ThenBy(credit => credit.Id, StringComparer.Ordinal)
            .ToList();
        if (available.Count == 0)
        {
            return null;
        }
        var items = available.Select(credit =>
        {
            if (credit.ExpiresAt is not { } expires)
            {
                return (Full: L("No expiry"), Compact: L("No expiry"));
            }
            var formatted = style == ResetTimeDisplayStyle.Countdown
                ? UsageFormatter.CompactCountdown(expires, now)
                : UsageFormatter.ResetDescription(expires, now);
            return (Full: L("Expires %@", formatted), Compact: formatted);
        }).ToList();
        var visible = items.Take(4).Select(item => item.Compact).ToList();
        if (items.Count > visible.Count)
        {
            visible.Add($"+{items.Count - visible.Count}");
        }
        return new LimitResetCreditsModel
        {
            Text = available.Count == 1 ? L("1 available") : L("%d available", available.Count),
            ExpirySummary = string.Join(" · ", visible),
            HelpText = string.Join("\n", items.Select((item, index) => $"{index + 1}. {item.Full}")),
        };
    }

    public static Color BrandColor(ProviderCatalogEntry entry)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(entry.Color);
        }
        catch (FormatException)
        {
            return Colors.Gray;
        }
    }

    private static string ProviderTitle(Input input)
    {
        var version = input.Payload?.Version;
        if (string.IsNullOrWhiteSpace(version))
        {
            return input.Entry.DisplayName;
        }
        var match = System.Text.RegularExpressions.Regex.Match(version, @"[0-9]+(?:\.[0-9]+)*");
        return match.Success ? $"{input.Entry.DisplayName} {match.Value}" : input.Entry.DisplayName;
    }

    private static MetricModel BuildMetric(
        string id,
        string title,
        RateWindow window,
        PacePayload? pace,
        bool showUsed,
        ResetTimeDisplayStyle resetStyle,
        bool paceVisible,
        IReadOnlyList<int> thresholds,
        DateTimeOffset now)
    {
        var percent = Math.Clamp(showUsed ? window.UsedPercent : window.RemainingPercent, 0, 100);
        string? left = null;
        string? right = null;
        double? pacePercent = null;
        var paceOnTop = true;
        if (paceVisible && pace != null && window.RemainingPercent > 0)
        {
            left = PaceLeftLabel(pace);
            right = PaceRightLabel(pace, window, now);
            var expected = showUsed ? pace.ExpectedUsedPercent : 100 - pace.ExpectedUsedPercent;
            pacePercent = pace.Stage == "onTrack" ? null : expected;
            paceOnTop = window.UsedPercent <= pace.ExpectedUsedPercent;
        }
        var markers = thresholds
            .Select(threshold => (double)(showUsed ? 100 - threshold : threshold))
            .Where(value => value > 0 && value < 100)
            .ToList();
        return new MetricModel
        {
            Id = id,
            Title = title,
            Percent = percent,
            ShowUsed = showUsed,
            ResetText = UsageFormatter.ResetLine(window, resetStyle, now),
            DetailLeftText = left,
            DetailRightText = right,
            PacePercent = pacePercent,
            PaceOnTop = paceOnTop,
            WarningMarkerPercents = markers,
        };
    }

    /// Port of `UsagePaceText.detailLeftLabel`.
    private static string PaceLeftLabel(PacePayload pace)
    {
        var delta = (int)Math.Round(Math.Abs(pace.DeltaPercent), MidpointRounding.AwayFromZero);
        if (delta == 0 || pace.Stage == "onTrack")
        {
            return L("On pace");
        }
        return pace.Stage is "slightlyAhead" or "ahead" or "farAhead"
            ? L("%d%% in deficit", delta)
            : L("%d%% in reserve", delta);
    }

    /// Port of `UsagePaceText.detailRightLabel`; the CLI summary carries the headroom hint.
    private static string? PaceRightLabel(PacePayload pace, RateWindow window, DateTimeOffset now)
    {
        if (pace.WillLastToReset)
        {
            var lasts = L("Lasts until reset");
            return pace.Summary.Contains("headroom", StringComparison.Ordinal)
                ? L("%@ · %@", lasts, L("1.5× headroom"))
                : lasts;
        }
        if (pace.EtaSeconds is not { } eta)
        {
            return null;
        }
        var countdown = UsageFormatter.ResetCountdownDescription(now.AddSeconds(eta), now);
        var text = countdown.StartsWith("in ", StringComparison.Ordinal) ? countdown[3..] : countdown;
        var isSession = window.WindowMinutes is { } minutes && minutes <= 1440;
        if (isSession)
        {
            return text == "now" ? L("Projected empty now") : L("Projected empty in %@", text);
        }
        return text == "now" ? L("Runs out now") : L("Runs out in %@", text);
    }

    private static (string Text, SubtitleStyle Style) Subtitle(Input input)
    {
        if (!string.IsNullOrWhiteSpace(input.Error))
        {
            return (input.Error.Trim(), SubtitleStyle.Error);
        }
        if (input.IsRefreshing)
        {
            return ($"{L("Refreshing")}…", SubtitleStyle.Loading);
        }
        if (input.Payload?.Usage?.UpdatedAt is { } updated && updated != default)
        {
            return (UsageFormatter.UpdatedString(updated, input.Now), SubtitleStyle.Info);
        }
        return (L("Not fetched yet"), SubtitleStyle.Info);
    }

    private static string AccountEmail(UsageSnapshot? usage)
    {
        var email = usage?.Identity?.AccountEmail ?? usage?.AccountEmail;
        return string.IsNullOrWhiteSpace(email) ? "" : email.Trim();
    }

    private static string? PlanText(ProviderCatalogEntry entry, UsageSnapshot? usage)
    {
        var plan = usage?.Identity?.LoginMethod ?? usage?.LoginMethod;
        if (string.IsNullOrWhiteSpace(plan))
        {
            return null;
        }
        if (entry.Provider == "codex")
        {
            plan = CodexPlanDisplayName(plan) ?? plan;
        }
        var cleaned = UsageFormatter.CleanPlanName(plan);
        return cleaned.Length == 0 ? plan : cleaned;
    }

    /// Mirrors `CodexPlanFormatting.displayName` for the plan identifiers Codex reports.
    private static string? CodexPlanDisplayName(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "free" => "Free",
        "plus" => "Plus",
        "pro" => "Pro",
        "team" => "Team",
        "business" => "Business",
        "enterprise" => "Enterprise",
        "edu" => "Edu",
        _ => null,
    };

    public static string RedactEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0)
        {
            return "••••";
        }
        return email[0] + "•••" + email[at..];
    }

    private static ProviderCostSectionModel? ProviderCostSection(
        ProviderCostSnapshot? cost,
        bool hasCreditsSection,
        AppSettings settings)
    {
        if (cost == null || !settings.ShowOptionalCreditsAndExtraUsage)
        {
            return null;
        }
        string Money(double value) => UsageFormatter.CurrencyString(value, cost.CurrencyCode);
        var periodLabel = LocalizedPeriod(cost.Period ?? "This month");

        if (string.Equals(cost.CurrencyCode, "Credits", StringComparison.OrdinalIgnoreCase))
        {
            if (cost.Limit <= 0)
            {
                if (hasCreditsSection || cost.Balance == null)
                {
                    return null;
                }
                return new ProviderCostSectionModel
                {
                    Title = L("Extra usage"),
                    SpendLine = $"{L("Balance")}: {UsageFormatter.CreditsNumberString(cost.Balance.Value)}",
                    InlineValue = true,
                };
            }
            var percent = Math.Clamp(cost.Used / cost.Limit * 100, 0, 100);
            return new ProviderCostSectionModel
            {
                Title = L("Extra usage"),
                PercentUsed = percent,
                SpendLine = $"{periodLabel}: {UsageFormatter.CreditsNumberString(cost.Used)} / {UsageFormatter.CreditsNumberString(cost.Limit)}",
                PercentLine = L("%.0f%% used", percent),
                BalanceLine = cost.Balance.HasValue ? $"{L("Balance")}: {UsageFormatter.CreditsNumberString(cost.Balance.Value)}" : null,
            };
        }

        if (cost.Limit <= 0)
        {
            if (cost.Balance is { } balance)
            {
                return new ProviderCostSectionModel
                {
                    Title = L("Credits"),
                    SpendLine = Money(balance),
                    InlineValue = true,
                };
            }
            if (cost.Used > 0)
            {
                return new ProviderCostSectionModel
                {
                    Title = L("API spend"),
                    SpendLine = $"{periodLabel}: {Money(cost.Used)}",
                };
            }
            return null;
        }

        var isQuota = cost.CurrencyCode == "Quota";
        var used = isQuota ? cost.Used.ToString("F0", CultureInfo.InvariantCulture) : Money(cost.Used);
        var limit = isQuota ? cost.Limit.ToString("F0", CultureInfo.InvariantCulture) : Money(cost.Limit);
        var percentUsed = Math.Clamp(cost.Used / cost.Limit * 100, 0, 100);
        return new ProviderCostSectionModel
        {
            Title = isQuota ? L("Quota usage") : L("Extra usage"),
            PercentUsed = percentUsed,
            SpendLine = $"{periodLabel}: {used} / {limit}",
            PercentLine = L("%.0f%% used", percentUsed),
            PersonalSpendLine = cost.PersonalUsed is > 0 ? $"{L("Your spend")}: {Money(cost.PersonalUsed.Value)}" : null,
        };
    }

    private static string LocalizedPeriod(string label) => label.Trim().ToLowerInvariant() switch
    {
        "last 30 days" => L("Last 30 days"),
        "this month" => L("This month"),
        "today" => L("Today"),
        "monthly" => L("Monthly"),
        _ => L(label.Trim()),
    };

    /// Port of `costHistoryInlineDashboard` (InlineUsageDashboardContent.swift).
    private static InlineDashboardModel? InlineDashboard(Input input)
    {
        if (!input.Settings.TokenCostUsageEnabled || !input.Entry.SupportsTokenCost ||
            input.Cost is not { } cost || (cost.Daily.Count == 0 && cost.MeteredCostUSD == null))
        {
            return null;
        }
        var currency = cost.CurrencyCode ?? "USD";
        string Money(double value) => UsageFormatter.CurrencyString(value, currency);
        var historyDays = Math.Max(1, cost.HistoryDays ?? 30);
        var explicitLabel = cost.HistoryLabel != null ? L(cost.HistoryLabel) : null;
        var period = explicitLabel ?? (historyDays == 1 ? L("Today") : L("Last %d days", historyDays));
        var legacyMonth = explicitLabel == null && historyDays == 30;
        var historyTitle = explicitLabel ?? (legacyMonth ? L("30d cost") : historyDays == 1 ? L("Today") : $"{period} {L("Cost")}");
        var tokenHistoryTitle = legacyMonth ? L("30d tokens") : L("%@ tokens", period);

        var incomplete = cost.Daily.Sum(day => day.IncompleteRequestCount ?? 0);
        var historySuffix = UsageFormatter.IncompleteUsageSuffix(incomplete);
        var latest = cost.Daily.LastOrDefault(day => day.TotalCost.HasValue || day.TotalTokens.HasValue);

        var kpis = new List<InlineDashboardModel.Kpi>();
        if (input.Entry.Provider == "cursor" && cost.MeteredCostUSD is { } metered)
        {
            kpis.Add(new(L("Cursor-metered"), Money(metered), true));
        }
        kpis.Add(new(L("Today"), (cost.SessionCostUSD.HasValue ? Money(cost.SessionCostUSD.Value) : "—"), true));
        kpis.Add(new(historyTitle, (cost.Last30DaysCostUSD.HasValue ? Money(cost.Last30DaysCostUSD.Value) : "—") + historySuffix, false));
        kpis.Add(new(L("Latest tokens"),
            (latest?.TotalTokens is { } latestTokens ? UsageFormatter.TokenCountString(latestTokens) : "—") +
            UsageFormatter.IncompleteUsageSuffix(latest?.IncompleteRequestCount), false));
        kpis.Add(new(tokenHistoryTitle,
            (cost.Last30DaysTokens is { } tokens ? UsageFormatter.TokenCountString(tokens) : "—") + historySuffix, false));

        // Every day of the window gets a slot, so idle days show as gaps instead of being dropped.
        var points = new List<InlineDashboardModel.Point>();
        foreach (var day in Menu.CostHistoryView.Days(cost).TakeLast(historyDays))
        {
            var dateLabel = day.Date.ToString(Culture.DateTimeFormat.MonthDayPattern, Culture);
            var summary = L("%@: %@ · %@ tokens", dateLabel,
                Money(day.Cost ?? 0),
                UsageFormatter.TokenCountString(day.Tokens ?? 0))
                + UsageFormatter.IncompleteUsageSuffix(day.Incomplete);
            points.Add(new(
                day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                day.Date.Day.ToString(CultureInfo.InvariantCulture),
                day.Cost is >= 0 ? day.Cost : null,
                summary));
        }

        var details = new List<string>();
        if (UsageFormatter.IncompleteUsageNote(incomplete) is { } note)
        {
            details.Add(note);
        }
        if (incomplete == 0)
        {
            var topModel = cost.Daily
                .SelectMany(day => day.ModelBreakdowns ?? new List<CostModelBreakdown>())
                .GroupBy(model => model.ModelName)
                .Select(group => (Name: group.Key, Cost: group.Sum(model => model.Cost ?? 0), Tokens: group.Sum(model => model.TotalTokens ?? 0)))
                .OrderByDescending(model => model.Cost)
                .ThenByDescending(model => model.Tokens)
                .FirstOrDefault();
            if (!string.IsNullOrEmpty(topModel.Name))
            {
                var name = topModel.Name.Trim();
                details.Add($"{L("Top model")}: {(name.Length > 26 ? name[..25] + "…" : name)}");
            }
        }
        details.Add(L("cost_estimate_hint"));

        return new InlineDashboardModel
        {
            Kpis = kpis,
            Points = points,
            DetailLines = details,
            CurrencyCode = currency,
        };
    }

    /// Port of `UsageMenuCardView.Model.tokenUsageSection` (MenuCardView+Costs.swift).
    private static TokenUsageSectionModel? TokenUsageSection(Input input)
    {
        if (!input.Settings.TokenCostUsageEnabled || !input.Entry.SupportsTokenCost)
        {
            return null;
        }
        var snapshot = input.Cost;
        if (snapshot == null)
        {
            return input.IsRefreshingCost
                ? new TokenUsageSectionModel
                {
                    Header = L("Cost"),
                    IsRefreshing = true,
                    SessionLine = $"{L("Today")}: —",
                    MonthLine = $"{L("Last 30 days")}: —",
                }
                : null;
        }
        var currency = snapshot.CurrencyCode ?? "USD";
        var sessionCost = snapshot.SessionCostUSD.HasValue ? UsageFormatter.CurrencyString(snapshot.SessionCostUSD.Value, currency) : "—";
        var sessionLine = snapshot.SessionTokens.HasValue
            ? L("%@: %@ · %@ tokens", L("Today"), sessionCost, UsageFormatter.TokenCountString(snapshot.SessionTokens.Value))
            : $"{L("Today")}: {sessionCost}";

        var windowLabel = snapshot.HistoryLabel != null
            ? L(snapshot.HistoryLabel)
            : (snapshot.HistoryDays ?? 30) == 1 ? L("Today") : L("Last %d days", snapshot.HistoryDays ?? 30);
        var monthCost = snapshot.Last30DaysCostUSD.HasValue ? UsageFormatter.CurrencyString(snapshot.Last30DaysCostUSD.Value, currency) : "—";
        var monthTokens = snapshot.Last30DaysTokens ?? (snapshot.Daily.Sum(day => day.TotalTokens ?? 0) is var sum and > 0 ? sum : null);
        var monthLine = monthTokens.HasValue
            ? L("%@: %@ · %@ tokens", windowLabel, monthCost, UsageFormatter.TokenCountString(monthTokens.Value))
            : $"{windowLabel}: {monthCost}";
        string? metered = snapshot.MeteredCostUSD.HasValue
            ? L("Cursor-metered: %@ (%@)", UsageFormatter.CurrencyString(snapshot.MeteredCostUSD.Value, currency), windowLabel.ToLower(Culture))
            : null;
        var incomplete = snapshot.Daily.Sum(day => day.IncompleteRequestCount ?? 0);
        return new TokenUsageSectionModel
        {
            Header = L("Cost"),
            IsRefreshing = input.IsRefreshingCost,
            SessionLine = sessionLine,
            MonthLine = monthLine + UsageFormatter.IncompleteUsageSuffix(incomplete),
            MeteredLine = metered,
            HintLine = UsageFormatter.IncompleteUsageNote(incomplete),
            ErrorLine = snapshot.Error?.Message,
        };
    }
}
