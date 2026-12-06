using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace CodexBar.Windows.Data;

/// Owns provider state for the tray/menu, refreshed through the CLI. Failed refreshes keep the previous
/// snapshot and mark it stale, matching the Mac `UsageStore` behavior.
public sealed class UsageStore
{
    private static readonly TimeSpan UsageTimeout = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan CostTimeout = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan CostCacheLifetime = TimeSpan.FromMinutes(5);

    private readonly CliClient cli;
    private readonly AppSettings settings;
    private readonly Dispatcher dispatcher;
    private readonly SemaphoreSlim usageGate = new(1, 1);
    private readonly SemaphoreSlim costGate = new(1, 1);
    private DispatcherTimer? timer;

    public UsageStore(CliClient cli, AppSettings settings, Dispatcher dispatcher)
    {
        this.cli = cli;
        this.settings = settings;
        this.dispatcher = dispatcher;
    }

    public event Action? Changed;

    public IReadOnlyList<ProviderCatalogEntry> Catalog { get; private set; } = Array.Empty<ProviderCatalogEntry>();

    public Dictionary<string, ProviderPayload> Payloads { get; } = new();

    public Dictionary<string, CostPayload> Costs { get; } = new();

    public Dictionary<string, string> Errors { get; } = new();

    public HashSet<string> StaleProviders { get; } = new();

    public string? CatalogError { get; private set; }

    public string? CostError { get; private set; }

    public DateTimeOffset? LastRefresh { get; private set; }

    public DateTimeOffset? LastCostRefresh { get; private set; }

    public bool IsRefreshing { get; private set; }

    public bool IsRefreshingCost { get; private set; }

    public IReadOnlyList<ProviderCatalogEntry> EnabledProviders() =>
        this.Catalog.Where(entry => entry.Enabled).ToList();

    public ProviderCatalogEntry? Entry(string provider) =>
        this.Catalog.FirstOrDefault(entry => entry.Provider == provider);

    public ProviderPayload? Payload(string provider) =>
        this.Payloads.TryGetValue(provider, out var payload) ? payload : null;

    public CostPayload? Cost(string provider) =>
        this.Costs.TryGetValue(provider, out var cost) ? cost : null;

    public string? Error(string provider) => this.Errors.TryGetValue(provider, out var error) ? error : null;

    public bool IsStale(string provider) => this.StaleProviders.Contains(provider);

    public void StartTimer()
    {
        this.timer?.Stop();
        var interval = this.settings.RefreshInterval;
        if (interval == null)
        {
            this.timer = null;
            return;
        }
        this.timer = new DispatcherTimer(DispatcherPriority.Background, this.dispatcher) { Interval = interval.Value };
        this.timer.Tick += async (_, _) => await this.RefreshAsync();
        this.timer.Start();
    }

    public async Task LoadCatalogAsync()
    {
        try
        {
            var catalog = await this.cli.RunJsonAsync<List<ProviderCatalogEntry>>(
                new[] { "config", "catalog", "--format", "json" },
                TimeSpan.FromSeconds(20));
            this.Catalog = catalog;
            this.CatalogError = null;
        }
        catch (Exception error) when (error is CliException or System.ComponentModel.Win32Exception)
        {
            this.CatalogError = error.Message;
        }
        this.NotifyChanged();
    }

    private static readonly TimeSpan TransientRetryDelay = TimeSpan.FromSeconds(20);
    private DispatcherTimer? retryTimer;

    /// Windows Foundation reports transport failures as bare NSURLErrorDomain codes; keep them readable.
    public static string FriendlyError(string message)
    {
        var match = System.Text.RegularExpressions.Regex.Match(message, @"NSURLErrorDomain error (-?\d+)");
        if (!match.Success)
        {
            return message.Contains("schannel", StringComparison.OrdinalIgnoreCase)
                ? Localization.L("windows_error_tls")
                : message;
        }
        var key = match.Groups[1].Value switch
        {
            "-1001" => "windows_error_timeout",
            "-1003" or "-1004" or "-1005" or "-1009" => "windows_error_offline",
            "-1200" or "-1202" or "-1206" => "windows_error_tls",
            _ => null,
        };
        if (key == null)
        {
            return message;
        }
        var operationIndex = message.IndexOf("The operation", StringComparison.Ordinal);
        var prefix = operationIndex > 0 ? message[..operationIndex].Trim() : "";
        return string.IsNullOrEmpty(prefix) ? Localization.L(key) : $"{prefix.TrimEnd(':')}: {Localization.L(key)}";
    }

    private static bool IsTransient(string message) =>
        System.Text.RegularExpressions.Regex.IsMatch(message, @"NSURLErrorDomain error -1(00[1-9]|20\d)|schannel|timed out", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// One quick retry after transient network failures; the regular interval still applies afterwards.
    private void ScheduleTransientRetry()
    {
        if (this.retryTimer != null)
        {
            return;
        }
        this.retryTimer = new DispatcherTimer(TransientRetryDelay, DispatcherPriority.Background, async (_, _) =>
        {
            this.retryTimer?.Stop();
            this.retryTimer = null;
            await this.RefreshAsync(includeCost: false, isRetry: true);
        }, this.dispatcher);
        this.retryTimer.Start();
    }

    public async Task RefreshAsync(bool includeCost = true, bool isRetry = false)
    {
        if (!await this.usageGate.WaitAsync(0))
        {
            return;
        }
        var transientFailure = false;
        try
        {
            this.IsRefreshing = true;
            this.NotifyChanged();
            if (this.Catalog.Count == 0)
            {
                await this.LoadCatalogAsync();
            }
            if (this.EnabledProviders().Count > 0)
            {
                await this.FetchUsageAsync();
            }
            this.LastRefresh = DateTimeOffset.Now;
            transientFailure = this.Errors.Values.Any(IsTransient);
            foreach (var key in this.Errors.Keys.ToList())
            {
                this.Errors[key] = FriendlyError(this.Errors[key]);
            }
        }
        finally
        {
            this.IsRefreshing = false;
            this.usageGate.Release();
            this.NotifyChanged();
        }
        if (transientFailure && !isRetry)
        {
            this.ScheduleTransientRetry();
        }
        if (includeCost)
        {
            _ = this.RefreshCostAsync(force: false);
        }
    }

    /// Without `--provider` the CLI queries the providers enabled in ~/.codexbar/config.json, in config order.
    private async Task FetchUsageAsync()
    {
        var arguments = new List<string> { "usage", "--format", "json" };
        if (this.settings.StatusChecksEnabled)
        {
            arguments.Add("--status");
        }
        try
        {
            var payloads = await this.cli.RunJsonAsync<List<ProviderPayload>>(arguments, UsageTimeout);
            var received = new HashSet<string>();
            foreach (var payload in payloads)
            {
                if (payload.Provider == "cli")
                {
                    if (payload.Error != null)
                    {
                        this.MarkAllStale(payload.Error.Message);
                    }
                    continue;
                }
                received.Add(payload.Provider);
                if (payload.Error != null && payload.Usage == null)
                {
                    this.Errors[payload.Provider] = payload.Error.Message;
                    if (this.Payloads.TryGetValue(payload.Provider, out var previous))
                    {
                        previous.Error = payload.Error;
                        this.StaleProviders.Add(payload.Provider);
                    }
                    else
                    {
                        this.Payloads[payload.Provider] = payload;
                    }
                    continue;
                }
                this.Payloads[payload.Provider] = payload;
                this.Errors.Remove(payload.Provider);
                this.StaleProviders.Remove(payload.Provider);
            }
        }
        catch (CliException error)
        {
            this.MarkAllStale(error.Message);
        }
    }

    private void MarkAllStale(string message)
    {
        foreach (var entry in this.EnabledProviders())
        {
            this.Errors[entry.Provider] = message;
            if (this.Payloads.ContainsKey(entry.Provider))
            {
                this.StaleProviders.Add(entry.Provider);
            }
        }
    }

    public async Task RefreshCostAsync(bool force)
    {
        if (!this.settings.TokenCostUsageEnabled)
        {
            return;
        }
        if (!force && this.LastCostRefresh is { } last && DateTimeOffset.Now - last < CostCacheLifetime)
        {
            return;
        }
        if (!await this.costGate.WaitAsync(0))
        {
            return;
        }
        try
        {
            var providers = this.EnabledProviders().Where(entry => entry.SupportsTokenCost).ToList();
            if (providers.Count == 0)
            {
                return;
            }
            this.IsRefreshingCost = true;
            this.NotifyChanged();
            var arguments = new List<string> { "cost", "--format", "json" };
            var costs = await this.cli.RunJsonAsync<List<CostPayload>>(arguments, CostTimeout);
            foreach (var cost in costs)
            {
                this.Costs[cost.Provider] = cost;
            }
            this.CostError = null;
            this.LastCostRefresh = DateTimeOffset.Now;
        }
        catch (CliException error)
        {
            this.CostError = error.Message;
        }
        finally
        {
            this.IsRefreshingCost = false;
            this.costGate.Release();
            this.NotifyChanged();
        }
    }

    /// Returns null on success, otherwise the CLI's error message.
    public async Task<string?> SetProviderEnabledAsync(ProviderCatalogEntry entry, bool enabled)
    {
        var result = await this.cli.RunAsync(
            new[] { "config", enabled ? "enable" : "disable", "--provider", entry.CliName, "--format", "json" },
            TimeSpan.FromSeconds(20));
        if (result.ExitCode != 0)
        {
            var output = result.Stdout + result.Stderr;
            var match = System.Text.RegularExpressions.Regex.Match(output, "\"message\"\\s*:\\s*\"([^\"]+)\"");
            return match.Success ? match.Groups[1].Value : output.Trim();
        }
        {
            entry.Enabled = enabled;
            if (!enabled)
            {
                this.Payloads.Remove(entry.Provider);
                this.Errors.Remove(entry.Provider);
                this.StaleProviders.Remove(entry.Provider);
            }
            this.NotifyChanged();
        }
        return null;
    }

    public async Task<string?> SetApiKeyAsync(ProviderCatalogEntry entry, string apiKey)
    {
        var result = await this.cli.RunAsync(
            new[] { "config", "set-api-key", "--provider", entry.CliName, "--stdin", "--format", "json" },
            TimeSpan.FromSeconds(20),
            apiKey);
        if (result.ExitCode != 0)
        {
            return string.IsNullOrWhiteSpace(result.Stderr) ? result.Stdout.Trim() : result.Stderr.Trim();
        }
        entry.ApiKeyConfigured = true;
        entry.Enabled = true;
        this.NotifyChanged();
        return null;
    }

    /// `hex` null restores the shipped brand color. Returns null on success, otherwise the CLI's error message.
    public async Task<string?> SetAccentColorAsync(ProviderCatalogEntry entry, string? hex)
    {
        var arguments = new List<string> { "config", "set-accent", "--provider", entry.CliName, "--format", "json" };
        if (hex == null)
        {
            arguments.Add("--reset");
        }
        else
        {
            arguments.Add("--color");
            arguments.Add(hex);
        }
        var result = await this.cli.RunAsync(arguments, TimeSpan.FromSeconds(20));
        if (result.ExitCode != 0)
        {
            return string.IsNullOrWhiteSpace(result.Stderr) ? result.Stdout.Trim() : result.Stderr.Trim();
        }
        var match = System.Text.RegularExpressions.Regex.Match(result.Stdout, "\"color\"\\s*:\\s*\"(#[0-9A-Fa-f]{6})\"");
        entry.Color = match.Success ? match.Groups[1].Value : hex ?? entry.DefaultColor ?? entry.Color;
        entry.AccentColorOverridden = hex != null;
        this.NotifyChanged();
        return null;
    }

    public LocalUsageSnapshot? LocalUsage { get; private set; }

    public bool IsLoadingLocalUsage => this.localUsageTask != null;

    private DateTimeOffset? localUsageLoadedAt;
    private Task<LocalUsageSnapshot?>? localUsageTask;

    /// Per-session Codex usage (local index). Cached for five minutes like the cost scan.
    public Task<LocalUsageSnapshot?> LoadLocalUsageAsync(bool force = false)
    {
        if (!force && this.LocalUsage != null && this.localUsageLoadedAt is { } loaded &&
            DateTimeOffset.Now - loaded < CostCacheLifetime)
        {
            return Task.FromResult<LocalUsageSnapshot?>(this.LocalUsage);
        }
        return this.localUsageTask ??= this.FetchLocalUsageAsync(force);
    }

    private async Task<LocalUsageSnapshot?> FetchLocalUsageAsync(bool force)
    {
        try
        {
            // The index's longest window, so a session's totals cover it from its first message.
            var arguments = new List<string> { "local-usage", "--days", "365", "--format", "json" };
            if (force)
            {
                arguments.Add("--refresh");
            }
            this.LocalUsage = await this.cli.RunJsonAsync<LocalUsageSnapshot>(arguments, CostTimeout);
            this.localUsageLoadedAt = DateTimeOffset.Now;
        }
        catch (CliException error)
        {
            App.Log(error);
        }
        finally
        {
            this.localUsageTask = null;
        }
        return this.LocalUsage;
    }

    public async Task<string?> SetCookieHeaderAsync(ProviderCatalogEntry entry, string cookieHeader)
    {
        var result = await this.cli.RunAsync(
            new[] { "config", "set-cookie", "--provider", entry.CliName, "--stdin", "--format", "json" },
            TimeSpan.FromSeconds(20),
            cookieHeader);
        if (result.ExitCode != 0)
        {
            return string.IsNullOrWhiteSpace(result.Stderr) ? result.Stdout.Trim() : result.Stderr.Trim();
        }
        entry.ManualCookieConfigured = true;
        entry.Enabled = true;
        await this.LoadCatalogAsync();
        return null;
    }

    private void NotifyChanged()
    {
        if (this.dispatcher.CheckAccess())
        {
            this.Changed?.Invoke();
        }
        else
        {
            this.dispatcher.BeginInvoke(() => this.Changed?.Invoke());
        }
    }
}
