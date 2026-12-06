using System.Collections.Generic;
using System.Windows.Media;

namespace CodexBar.Windows.Presentation;

public enum SubtitleStyle
{
    Info,
    Loading,
    Error,
}

/// Mirrors `UsageMenuCardView.Model.Metric` (Sources/CodexBar/MenuCardView.swift).
public sealed class MetricModel
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public double Percent { get; init; }
    public bool ShowUsed { get; init; }
    public string? StatusText { get; init; }
    public string? ResetText { get; init; }
    public string? DetailText { get; init; }
    public string? DetailLeftText { get; init; }
    public string? DetailRightText { get; init; }
    public double? PacePercent { get; init; }
    public bool PaceOnTop { get; init; } = true;
    public IReadOnlyList<double> WarningMarkerPercents { get; init; } = new List<double>();

    public string PercentLabel => UsageFormatter.PercentText(
        this.Percent,
        this.ShowUsed ? Localization.L("usage_percent_suffix_used") : Localization.L("usage_percent_suffix_left"));

    public string TitleText => $"{this.Title} {this.PercentLabel}";

    public string? MetaText
    {
        get
        {
            var parts = new List<string>();
            foreach (var part in new[] { this.DetailLeftText, this.DetailRightText })
            {
                if (!string.IsNullOrWhiteSpace(part))
                {
                    parts.Add(part.Trim());
                }
            }
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }
}

public sealed class ProviderCostSectionModel
{
    public string Title { get; init; } = "";
    public double? PercentUsed { get; init; }
    public string SpendLine { get; init; } = "";
    public string? PercentLine { get; init; }
    public string? BalanceLine { get; init; }
    public string? PersonalSpendLine { get; init; }
    public bool InlineValue { get; init; }
}

public sealed class TokenUsageSectionModel
{
    public string Header { get; init; } = "";
    public bool IsRefreshing { get; init; }
    public string SessionLine { get; init; } = "";
    public string MonthLine { get; init; } = "";
    public string? MeteredLine { get; init; }
    public string? HintLine { get; init; }
    public string? ErrorLine { get; init; }
}

/// Mirrors `InlineUsageDashboardModel` (Sources/CodexBar/InlineUsageDashboardContent.swift).
public sealed class InlineDashboardModel
{
    public sealed record Kpi(string Title, string Value, bool Emphasis);

    public sealed record Point(string Date, string Label, double? Value, string? HoverSummary);

    public List<Kpi> Kpis { get; init; } = new();
    public List<Point> Points { get; init; } = new();
    public List<string> DetailLines { get; init; } = new();
    public string? CurrencyCode { get; init; }
}

/// `LimitResetCreditsPresentation` (MenuCardView+CodexResetCredits.swift).
public sealed class LimitResetCreditsModel
{
    public string Text { get; init; } = "";
    public string ExpirySummary { get; init; } = "";
    public string HelpText { get; init; } = "";
}

public sealed class CardModel
{
    public LimitResetCreditsModel? LimitResetCredits { get; init; }
    public InlineDashboardModel? InlineDashboard { get; init; }
    public string Provider { get; init; } = "";
    public string ProviderName { get; init; } = "";
    public string Email { get; init; } = "";
    public string SubtitleText { get; init; } = "";
    public SubtitleStyle SubtitleStyle { get; init; }
    public string? PlanText { get; init; }
    public List<MetricModel> Metrics { get; init; } = new();
    public List<string> UsageNotes { get; init; } = new();
    public List<(string Label, string Value)> DetailRows { get; init; } = new();
    public string? CreditsText { get; init; }
    public string? CreditsHintText { get; init; }
    public ProviderCostSectionModel? ProviderCost { get; init; }
    public TokenUsageSectionModel? TokenUsage { get; init; }
    public string? Placeholder { get; init; }
    public Color ProgressColor { get; init; }
    public bool IsStale { get; init; }

    public bool HasUsageContent =>
        this.Metrics.Count > 0 || this.Placeholder != null || this.UsageNotes.Count > 0 || this.InlineDashboard != null ||
        this.LimitResetCredits != null;

    public bool HasDetails =>
        this.HasUsageContent || this.CreditsText != null || this.ProviderCost != null || this.TokenUsage != null ||
        this.DetailRows.Count > 0;
}
