using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using CodexBar.Windows.Data;
using CodexBar.Windows.Menu;
using CodexBar.Windows.Platform;
using CodexBar.Windows.Presentation;
using CodexBar.Windows.Settings;
using CodexBar.Windows.Tray;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows;

/// Owns the status items (tray icons), the menu and the settings window — the Windows `StatusItemController`.
public sealed class AppController : IDisposable
{
    public const string MergedIconKey = "__merged__";

    private readonly Dictionary<string, NotifyIcon> icons = new();
    private readonly Dispatcher dispatcher;
    private MenuWindow? menu;
    private SettingsWindow? settingsWindow;
    private DispatcherTimer? relativeTimeTimer;

    public AppController(Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        this.Settings = AppSettings.Load();
        Localization.Load(this.Settings.AppLanguage);
        this.Cli = new CliClient(() => this.Settings.CliPath);
        this.Store = new UsageStore(this.Cli, this.Settings, dispatcher);
        this.Store.Changed += this.OnStoreChanged;
        this.Settings.Changed += this.OnSettingsChanged;
    }

    public AppSettings Settings { get; }

    public UsageStore Store { get; }

    public CliClient Cli { get; }

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "0.0";

    /// Provider shown in the merged menu; persisted like `selectedMenuProvider` on the Mac.
    public string? SelectedProvider
    {
        get
        {
            var enabled = this.Store.EnabledProviders();
            var stored = this.Settings.SelectedMenuProvider;
            return enabled.Any(entry => entry.Provider == stored) ? stored : enabled.FirstOrDefault()?.Provider;
        }
        set
        {
            this.Settings.SelectedMenuProvider = value;
            this.Settings.MergedMenuLastSelectedWasOverview = false;
            this.Settings.Save();
        }
    }

    public bool OverviewSelected
    {
        get => this.Settings.MergedMenuLastSelectedWasOverview && this.Store.EnabledProviders().Count > 1;
        set
        {
            this.Settings.MergedMenuLastSelectedWasOverview = value;
            this.Settings.Save();
        }
    }

    public async void Start()
    {
        this.UpdateTrayIcons();
        StartupRegistration.Apply(this.Settings.LaunchAtLogin);
        this.relativeTimeTimer = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) =>
        {
            this.menu?.RebuildIfVisible();
        }, this.dispatcher);
        await this.Store.LoadCatalogAsync();
        this.UpdateTrayIcons();
        this.Store.StartTimer();
        await this.Store.RefreshAsync();
    }

    private void OnStoreChanged()
    {
        this.UpdateTrayIcons();
        this.menu?.RebuildIfVisible();
        this.settingsWindow?.OnStoreChanged();
    }

    private void OnSettingsChanged()
    {
        this.UpdateTrayIcons();
        this.menu?.RebuildIfVisible();
    }

    public void ApplyLanguage()
    {
        Localization.Load(this.Settings.AppLanguage);
        this.menu?.Close();
        this.menu = null;
        this.UpdateTrayIcons();
    }

    public void ApplyRefreshInterval() => this.Store.StartTimer();

    public bool ShouldMergeIcons => this.Settings.MergeIcons && this.Store.EnabledProviders().Count > 1;

    // MARK: - Tray icons

    public void UpdateTrayIcons()
    {
        var enabled = this.Store.EnabledProviders();
        var wanted = new List<(string Key, ProviderCatalogEntry? Entry)>();
        if (enabled.Count == 0)
        {
            wanted.Add((MergedIconKey, null));
        }
        else if (this.ShouldMergeIcons)
        {
            wanted.Add((MergedIconKey, this.IconProvider(enabled)));
        }
        else
        {
            wanted.AddRange(enabled.Select(entry => (entry.Provider, (ProviderCatalogEntry?)entry)));
        }

        foreach (var key in this.icons.Keys.Except(wanted.Select(item => item.Key)).ToList())
        {
            this.icons[key].Dispose();
            this.icons.Remove(key);
        }
        foreach (var (key, entry) in wanted)
        {
            if (!this.icons.TryGetValue(key, out var icon))
            {
                icon = new NotifyIcon { ProviderKey = key };
                icon.Activated += () => this.OpenMenu(icon);
                icon.DisplaySettingsChanged += () => this.dispatcher.BeginInvoke(this.UpdateTrayIcons);
                this.icons[key] = icon;
            }
            this.RenderIcon(icon, entry);
        }
    }

    /// Merged icon follows the selected provider, or the most constrained one with "show highest usage".
    private ProviderCatalogEntry IconProvider(IReadOnlyList<ProviderCatalogEntry> enabled)
    {
        if (this.Settings.MenuBarShowsHighestUsage)
        {
            var highest = enabled
                .Select(entry => (entry, used: this.Store.Payload(entry.Provider)?.Usage is { } usage
                    ? new[] { usage.Primary, usage.Secondary }.Where(window => window != null).Select(window => window!.UsedPercent).DefaultIfEmpty(-1).Max()
                    : -1))
                .OrderByDescending(item => item.used)
                .First();
            if (highest.used >= 0)
            {
                return highest.entry;
            }
        }
        var selected = this.SelectedProvider;
        return enabled.FirstOrDefault(entry => entry.Provider == selected) ?? enabled[0];
    }

    private void RenderIcon(NotifyIcon icon, ProviderCatalogEntry? entry)
    {
        var dpi = NativeMethods.GetDpiForSystem();
        var size = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CXSMICON, dpi);
        if (size <= 0)
        {
            size = 16;
        }
        var usage = entry == null ? null : this.Store.Payload(entry.Provider)?.Usage;
        var credits = entry == null ? null : this.Store.Payload(entry.Provider)?.Credits;
        var stale = entry != null && (this.Store.IsStale(entry.Provider) || (usage == null && this.Store.Error(entry.Provider) != null));
        var handle = TrayIconRenderer.CreateIcon(
            usage?.Primary?.RemainingPercent,
            usage?.Secondary?.RemainingPercent,
            credits?.Remaining,
            stale || usage == null,
            size);
        icon.Update(handle, this.Tooltip(entry));
    }

    private string Tooltip(ProviderCatalogEntry? entry)
    {
        if (entry == null)
        {
            return "CodexBar";
        }
        var usage = this.Store.Payload(entry.Provider)?.Usage;
        var parts = new List<string> { entry.DisplayName };
        if (usage?.Primary is { } primary)
        {
            parts.Add($"{L(this.Store.Payload(entry.Provider)?.RateWindowLabels?.Primary ?? entry.SessionLabel)} " +
                UsageFormatter.UsageLine(primary.RemainingPercent, primary.UsedPercent, this.Settings.UsageBarsShowUsed));
        }
        if (usage?.Secondary is { } secondary)
        {
            parts.Add($"{L(this.Store.Payload(entry.Provider)?.RateWindowLabels?.Secondary ?? entry.WeeklyLabel)} " +
                UsageFormatter.UsageLine(secondary.RemainingPercent, secondary.UsedPercent, this.Settings.UsageBarsShowUsed));
        }
        var text = "CodexBar — " + string.Join(" · ", parts);
        if (this.Store.IsStale(entry.Provider))
        {
            text += " " + L("windows_tray_tooltip_stale");
        }
        return text;
    }

    // MARK: - Menu

    public void OpenMenuFromCommandLine()
    {
        var icon = this.icons.Values.FirstOrDefault();
        if (icon != null)
        {
            this.OpenMenu(icon);
        }
    }

    private void OpenMenu(NotifyIcon icon)
    {
        this.menu ??= new MenuWindow(this);
        if (this.menu.IsVisible && this.menu.SourceKey == icon.ProviderKey)
        {
            this.menu.Hide();
            return;
        }
        if (this.Settings.RefreshAllProvidersOnMenuOpen)
        {
            _ = this.Store.RefreshAsync();
        }
        this.menu.ShowFor(icon.ProviderKey, icon.IconRect());
    }

    public CardModel BuildCard(ProviderCatalogEntry entry, Palette palette) => CardModelBuilder.Build(new CardModelBuilder.Input(
        entry,
        this.Store.Payload(entry.Provider),
        this.Store.Cost(entry.Provider),
        this.Store.Error(entry.Provider),
        this.Store.IsRefreshing,
        this.Store.IsStale(entry.Provider),
        this.Store.IsRefreshingCost,
        this.Settings,
        palette.Primary,
        DateTimeOffset.Now));

    // MARK: - Actions

    public void Refresh()
    {
        _ = this.Store.RefreshAsync(includeCost: false);
        _ = this.Store.RefreshCostAsync(force: true);
    }

    public static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }

    /// Sign-in runs in the provider's own CLI, like the Linux desktop; CodexBar never sees credentials.
    public static string? LoginCommand(string provider) => provider switch
    {
        "codex" => "codex login",
        "claude" => "claude auth login",
        "gemini" => "gemini",
        _ => null,
    };

    public void RunLogin(ProviderCatalogEntry entry)
    {
        var command = LoginCommand(entry.Provider);
        if (command == null)
        {
            this.OpenSettings(entry.Provider);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", $"/k {command}") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }

    public void OpenSettings(string? pane = null)
    {
        this.menu?.Hide();
        if (this.settingsWindow == null)
        {
            this.settingsWindow = new SettingsWindow(this);
            this.settingsWindow.Closed += (_, _) => this.settingsWindow = null;
        }
        this.settingsWindow.Select(pane);
        this.settingsWindow.Show();
        if (this.settingsWindow.WindowState == WindowState.Minimized)
        {
            this.settingsWindow.WindowState = WindowState.Normal;
        }
        this.settingsWindow.Activate();
    }

    public void Quit() => Application.Current.Shutdown();

    public void Dispose()
    {
        foreach (var icon in this.icons.Values)
        {
            icon.Dispose();
        }
        this.icons.Clear();
        this.relativeTimeTimer?.Stop();
    }
}
