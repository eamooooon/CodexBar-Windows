using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodexBar.Windows;

public enum RefreshFrequency
{
    Manual,
    OneMinute,
    TwoMinutes,
    FiveMinutes,
    FifteenMinutes,
    ThirtyMinutes,
}

public enum MenuBarDisplayMode
{
    Percent,
    Pace,
    Both,
}

/// Desktop preferences. Keys and defaults mirror the Mac `SettingsStore` (Sources/CodexBar/SettingsStore.swift);
/// provider enablement and credentials stay in the CLI's ~/.codexbar/config.json.
public sealed class AppSettings
{
    public string AppLanguage { get; set; } = "system";
    public bool LaunchAtLogin { get; set; }
    public RefreshFrequency RefreshFrequency { get; set; } = RefreshFrequency.FiveMinutes;
    public bool RefreshAllProvidersOnMenuOpen { get; set; }
    public bool StatusChecksEnabled { get; set; } = true;
    public bool UsageBarsShowUsed { get; set; }
    public bool ResetTimesShowAbsolute { get; set; }
    public bool PaceVisible { get; set; } = true;
    public bool QuotaWarningMarkersVisible { get; set; } = true;
    public bool ShowOptionalCreditsAndExtraUsage { get; set; } = true;
    public bool ProviderChangelogLinksEnabled { get; set; }
    public bool HidePersonalInfo { get; set; }
    public bool MergeIcons { get; set; } = true;
    public bool SwitcherShowsIcons { get; set; } = true;
    public bool MenuBarShowsBrandIconWithPercent { get; set; }
    public bool MenuBarShowsHighestUsage { get; set; }
    public MenuBarDisplayMode MenuBarDisplayMode { get; set; } = MenuBarDisplayMode.Percent;
    public bool TokenCostUsageEnabled { get; set; } = true;
    public bool QuotaWarningNotificationsEnabled { get; set; }
    /// Remaining-percent thresholds (CodexBarCore `QuotaWarningThresholds.defaults`).
    public List<int> QuotaWarningThresholds { get; set; } = new() { 50, 20 };
    public string? SelectedMenuProvider { get; set; }
    public bool MergedMenuLastSelectedWasOverview { get; set; }
    public bool ProvidersSortedAlphabetically { get; set; }
    public string PreferredCurrencyCode { get; set; } = "auto";
    public string? CliPath { get; set; }

    [JsonIgnore]
    public TimeSpan? RefreshInterval => this.RefreshFrequency switch
    {
        RefreshFrequency.Manual => null,
        RefreshFrequency.OneMinute => TimeSpan.FromMinutes(1),
        RefreshFrequency.TwoMinutes => TimeSpan.FromMinutes(2),
        RefreshFrequency.FiveMinutes => TimeSpan.FromMinutes(5),
        RefreshFrequency.FifteenMinutes => TimeSpan.FromMinutes(15),
        RefreshFrequency.ThirtyMinutes => TimeSpan.FromMinutes(30),
        _ => TimeSpan.FromMinutes(5),
    };

    public static string Directory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CodexBar");

    public static string FilePath => Path.Combine(Directory, "windows-settings.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public event Action? Changed;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options);
                if (loaded != null)
                {
                    return loaded;
                }
            }
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable settings must not be overwritten; run with defaults and keep the file for inspection.
            var settings = new AppSettings { readOnly = true };
            return settings;
        }
        return new AppSettings();
    }

    private bool readOnly;

    public void Save()
    {
        if (!this.readOnly)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        this.Changed?.Invoke();
    }
}
