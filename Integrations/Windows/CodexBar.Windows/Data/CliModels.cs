using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CodexBar.Windows.Data;

// Mirrors the JSON emitted by the Swift `codexbar` CLI (Sources/CodexBarCLI). Unknown fields are ignored.

public sealed class ProviderPayload
{
    public string Provider { get; set; } = "";
    public string? Account { get; set; }
    public string? Version { get; set; }
    public string Source { get; set; } = "";
    public ProviderStatusPayload? Status { get; set; }
    public UsageSnapshot? Usage { get; set; }
    public RateWindowLabels? RateWindowLabels { get; set; }
    public CreditsSnapshot? Credits { get; set; }
    public string? Diagnostic { get; set; }
    public ProviderErrorPayload? Error { get; set; }
    public ProviderPacePayload? Pace { get; set; }
}

public sealed class ProviderStatusPayload
{
    public string Indicator { get; set; } = "none";
    public string? Description { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? Url { get; set; }
}

public sealed class ProviderErrorPayload
{
    public int Code { get; set; }
    public string Message { get; set; } = "";
    public string? Kind { get; set; }
}

public sealed class RateWindowLabels
{
    public string? Primary { get; set; }
    public string? Secondary { get; set; }
    public string? Tertiary { get; set; }
}

public sealed class ProviderPacePayload
{
    public PacePayload? Primary { get; set; }
    public PacePayload? Secondary { get; set; }
    public PacePayload? Tertiary { get; set; }
}

public sealed class PacePayload
{
    public string Stage { get; set; } = "";
    public double DeltaPercent { get; set; }
    public double ExpectedUsedPercent { get; set; }
    public bool WillLastToReset { get; set; }
    public double? EtaSeconds { get; set; }
    public string Summary { get; set; } = "";
}

public sealed class RateWindow
{
    public double UsedPercent { get; set; }
    public int? WindowMinutes { get; set; }
    public DateTimeOffset? ResetsAt { get; set; }
    public string? ResetDescription { get; set; }
    public double? NextRegenPercent { get; set; }

    [JsonIgnore]
    public double RemainingPercent => Math.Max(0, 100 - this.UsedPercent);
}

public sealed class NamedRateWindow
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public RateWindow? Window { get; set; }
    public bool UsageKnown { get; set; } = true;
}

public sealed class ProviderCostSnapshot
{
    public double Used { get; set; }
    public double Limit { get; set; }
    public string CurrencyCode { get; set; } = "USD";
    public string? Period { get; set; }
    public DateTimeOffset? ResetsAt { get; set; }
    public double? PersonalUsed { get; set; }
    public double? Balance { get; set; }
}

public sealed class ProviderDetailSection
{
    public string? Title { get; set; }
    public List<ProviderDetailRow> Rows { get; set; } = new();
}

public sealed class ProviderDetailRow
{
    public string Label { get; set; } = "";
    public string? Value { get; set; }
    public string? SecondaryValue { get; set; }
    public ProviderDetailProgress? Progress { get; set; }
}

public sealed class ProviderDetailProgress
{
    public double Used { get; set; }
    public double Total { get; set; }
}

public sealed class ProviderIdentitySnapshot
{
    public string? ProviderID { get; set; }
    public string? AccountEmail { get; set; }
    public string? AccountOrganization { get; set; }
    public string? LoginMethod { get; set; }
}

/// `CodexRateLimitResetCreditsSnapshot`: free rate-limit resets granted to the Codex account.
public sealed class CodexResetCreditsSnapshot
{
    public int AvailableCount { get; set; }
    public List<CodexResetCredit> Credits { get; set; } = new();
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class CodexResetCredit
{
    public string Id { get; set; } = "";
    public string? Status { get; set; }
    public string? Title { get; set; }

    [JsonPropertyName("expires_at")]
    public DateTimeOffset? ExpiresAt { get; set; }
}

public sealed class UsageSnapshot
{
    public CodexResetCreditsSnapshot? CodexResetCredits { get; set; }
    public RateWindow? Primary { get; set; }
    public RateWindow? Secondary { get; set; }
    public RateWindow? Tertiary { get; set; }
    public List<NamedRateWindow>? ExtraRateWindows { get; set; }
    public ProviderCostSnapshot? ProviderCost { get; set; }
    public List<ProviderDetailSection>? Details { get; set; }
    public DateTimeOffset? SubscriptionExpiresAt { get; set; }
    public DateTimeOffset? SubscriptionRenewsAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public ProviderIdentitySnapshot? Identity { get; set; }
    public string? DataConfidence { get; set; }
    public string? AccountEmail { get; set; }
    public string? AccountOrganization { get; set; }
    public string? LoginMethod { get; set; }

    [JsonIgnore]
    public bool HasRateLimitWindows =>
        this.Primary != null || this.Secondary != null || this.Tertiary != null ||
        (this.ExtraRateWindows?.Count ?? 0) > 0;
}

public sealed class CreditsSnapshot
{
    public double Remaining { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class ProviderCatalogEntry
{
    public string Provider { get; set; } = "";
    public string CliName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string ShortDisplayName { get; set; } = "";
    public bool Enabled { get; set; }
    public bool DefaultEnabled { get; set; }
    public string Color { get; set; } = "#888888";
    public string? DefaultColor { get; set; }
    public bool AccentColorOverridden { get; set; }
    public bool ProgressUsesBrandColor { get; set; } = true;
    public string IconResourceName { get; set; } = "";
    public string SessionLabel { get; set; } = "Session";
    public string WeeklyLabel { get; set; } = "Weekly";
    public string? OpusLabel { get; set; }
    public bool SupportsOpus { get; set; }
    public bool SupportsCredits { get; set; }
    public bool SupportsTokenCost { get; set; }
    public bool SupportsAPIKey { get; set; }
    public bool ApiKeyConfigured { get; set; }
    public bool WebSourceBlocked { get; set; }
    public bool ManualCookieSupported { get; set; }
    public bool ManualCookieConfigured { get; set; }
    public bool UsesAccountFallback { get; set; }
    public string? DashboardURL { get; set; }
    public string? SubscriptionDashboardURL { get; set; }
    public string? StatusPageURL { get; set; }
    public string? StatusLinkURL { get; set; }
    public string? ChangelogURL { get; set; }
}

public sealed class CostPayload
{
    public string Provider { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? CurrencyCode { get; set; }
    public long? SessionTokens { get; set; }
    public double? SessionCostUSD { get; set; }
    public int? HistoryDays { get; set; }
    public string? HistoryLabel { get; set; }
    public long? Last30DaysTokens { get; set; }
    public double? Last30DaysCostUSD { get; set; }
    public double? MeteredCostUSD { get; set; }
    public List<CostDailyEntry> Daily { get; set; } = new();
    public ProviderErrorPayload? Error { get; set; }
    public int? IncompleteRequestCount { get; set; }
}

public sealed class CostDailyEntry
{
    public string Date { get; set; } = "";
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long? CacheReadTokens { get; set; }
    public long? CacheCreationTokens { get; set; }
    public long? ReasoningTokens { get; set; }
    public long? TotalTokens { get; set; }
    public double? TotalCost { get; set; }
    public int? IncompleteRequestCount { get; set; }
    public List<string>? ModelsUsed { get; set; }
    public List<CostModelBreakdown>? ModelBreakdowns { get; set; }
}

/// `codexbar local-usage --format json` (CodexBarCore `CodexLocalProjectUsageSnapshot`).
public sealed class LocalUsageSnapshot
{
    public DateTimeOffset UpdatedAt { get; set; }
    public int HistoryDays { get; set; }
    public List<LocalUsageProject> Projects { get; set; } = new();
    public List<LocalUsageSession> Sessions { get; set; } = new();
}

public sealed class LocalUsageProject
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? Path { get; set; }
}

public sealed class LocalUsageSession
{
    public string Id { get; set; } = "";
    public string ProjectId { get; set; } = "";
    public string DisplayTitle { get; set; } = "";
    public string? Cwd { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? LatestActivity { get; set; }
    public LocalUsageTotals? Totals { get; set; }
    public LocalCostEstimate? CostEstimate { get; set; }
    public string? TopModel { get; set; }
    public List<LocalUsageDay> Daily { get; set; } = new();
    /// Set for Codex subagent threads; their usage is shown under the parent session.
    public string? ParentSessionId { get; set; }
}

public sealed class LocalUsageTotals
{
    public long? InputTokens { get; set; }
    public long? CachedInputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long? TotalTokens { get; set; }
}

public sealed class LocalCostEstimate
{
    public double KnownUSD { get; set; }
    public long UnknownTokens { get; set; }
}

public sealed class LocalUsageDay
{
    public string Day { get; set; } = "";
    public long TotalTokens { get; set; }
    public long? CachedInputTokens { get; set; }
    public double? EstimatedCostUSD { get; set; }
    public List<LocalUsageDayModel> Models { get; set; } = new();
}

public sealed class LocalUsageDayModel
{
    public string Model { get; set; } = "";
    public long TotalTokens { get; set; }
    public long? InputTokens { get; set; }
    public long CachedInputTokens { get; set; }
    public double? EstimatedCostUSD { get; set; }
}

public sealed class CostModelBreakdown
{
    public string ModelName { get; set; } = "";
    public double? Cost { get; set; }
    public long? TotalTokens { get; set; }
}
