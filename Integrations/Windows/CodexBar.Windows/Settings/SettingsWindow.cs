using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodexBar.Windows.Data;
using CodexBar.Windows.Menu;
using CodexBar.Windows.Platform;
using CodexBar.Windows.Presentation;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows.Settings;

/// Port of `PreferencesView` (Sources/CodexBar/PreferencesView.swift): a System Settings–style sidebar with the
/// app panes on top and one row per provider below, and a grouped form on the right.
public sealed class SettingsWindow : Window
{
    private const double SidebarWidth = 260;

    private sealed record Pane(string Key, string Title, string Glyph, Color Chip);

    private readonly AppController controller;
    private readonly StackPanel sidebarRows = new();
    private readonly ScrollViewer detail = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly TextBox search = new();
    private readonly TextBlock sortGlyph = new();
    private string selection = "general";
    private Palette palette = Palette.Current;

    public SettingsWindow(AppController controller)
    {
        this.controller = controller;
        this.Title = $"CodexBar {L("Settings...").TrimEnd('.', '…')}";
        this.Width = 880;
        this.Height = 620;
        this.MinWidth = 800;
        this.MinHeight = 540;
        this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        this.FontFamily = Typography.Family;
        try
        {
            this.Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/CodexBar.ico"));
        }
        catch (IOException)
        {
        }

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SidebarWidth) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sidebar = new DockPanel { Background = Palette.Brush(this.palette.SidebarBackground) };
        var searchRow = new DockPanel { Margin = new Thickness(16, 14, 12, 8) };
        this.sortGlyph.Text = "\uE8CB";
        this.sortGlyph.FontFamily = Typography.Symbols;
        this.sortGlyph.FontSize = 13;
        var sort = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(5),
            Background = Brushes.Transparent,
            Child = this.sortGlyph,
            Cursor = Cursors.Hand,
            Margin = new Thickness(6, 0, 0, 0),
        };
        this.sortGlyph.HorizontalAlignment = HorizontalAlignment.Center;
        this.sortGlyph.VerticalAlignment = VerticalAlignment.Center;
        sort.MouseEnter += (_, _) => sort.Background = Palette.Brush(this.palette.Fill);
        sort.MouseLeave += (_, _) => sort.Background = Brushes.Transparent;
        sort.MouseLeftButtonUp += (_, _) =>
        {
            this.controller.Settings.ProvidersSortedAlphabetically = !this.controller.Settings.ProvidersSortedAlphabetically;
            this.controller.Settings.Save();
            this.RebuildSidebar();
        };
        DockPanel.SetDock(sort, Dock.Right);
        searchRow.Children.Add(sort);
        searchRow.Children.Add(this.SearchField());
        DockPanel.SetDock(searchRow, Dock.Top);
        sidebar.Children.Add(searchRow);
        sidebar.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = this.sidebarRows,
            Focusable = false,
        });
        root.Children.Add(sidebar);

        var detailHost = new Border
        {
            BorderBrush = Palette.Brush(this.palette.Separator),
            BorderThickness = new Thickness(1, 0, 0, 0),
            Child = this.detail,
        };
        Grid.SetColumn(detailHost, 1);
        root.Children.Add(detailHost);
        this.Content = root;

        this.SourceInitialized += (_, _) => WindowEffects.ApplyMica(this, this.palette.IsDark);
        this.KeyDown += (_, args) =>
        {
            if (args.Key == Key.W && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                this.Close();
            }
        };
        this.RebuildSidebar();
        this.ShowPane();
    }

    private IEnumerable<Pane> AppPanes() => new[]
    {
        new Pane("general", L("tab_general"), "\uE713", Color.FromRgb(0x8E, 0x8E, 0x93)),
        new Pane("usageSpend", L("tab_usage_spend"), "\uE9D2", Color.FromRgb(0x34, 0xC7, 0x59)),
        new Pane("notifications", L("tab_notifications"), "\uEA8F", Color.FromRgb(0xFF, 0x3B, 0x30)),
        new Pane("menuBar", L("tab_menu_bar"), "\uE75B", Color.FromRgb(0x00, 0x7A, 0xFF)),
        new Pane("menu", L("tab_menu"), "\uE700", Color.FromRgb(0x30, 0xB0, 0xC7)),
        new Pane("advanced", L("tab_advanced"), "\uE9E9", Color.FromRgb(0xAF, 0x52, 0xDE)),
        new Pane("about", L("tab_about"), "\uE946", Color.FromRgb(0x34, 0xC7, 0x59)),
    };

    public void Select(string? pane)
    {
        if (pane != null)
        {
            this.selection = pane;
        }
        this.RebuildSidebar();
        this.ShowPane();
    }

    public void OnStoreChanged()
    {
        this.RebuildSidebar();
        if (this.selection.StartsWith("provider:", StringComparison.Ordinal) || this.selection == "usageSpend")
        {
            this.ShowPane();
        }
    }

    // MARK: - Sidebar

    private void RebuildSidebar()
    {
        this.palette = Palette.Current;
        this.sidebarRows.Children.Clear();
        foreach (var pane in this.AppPanes())
        {
            this.sidebarRows.Children.Add(this.SidebarRow(pane.Key, pane.Title, Chip(pane.Glyph, pane.Chip), null));
        }

        var catalog = this.OrderedProviders();
        var query = this.search.Text.Trim();
        var filtered = query.Length == 0
            ? catalog
            : catalog.Where(entry => entry.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        var header = new DockPanel { Margin = new Thickness(18, 14, 20, 4) };
        var count = MenuElements.Text(L("providers_on_count", catalog.Count(entry => entry.Enabled)), Typography.Footnote, this.palette.Tertiary);
        DockPanel.SetDock(count, Dock.Right);
        header.Children.Add(count);
        header.Children.Add(MenuElements.Text(L("tab_providers"), Typography.Footnote, this.palette.Secondary, FontWeights.SemiBold));
        this.sidebarRows.Children.Add(header);

        this.sortGlyph.Foreground = Palette.Brush(this.S.ProvidersSortedAlphabetically ? this.palette.AccentText : this.palette.Secondary);
        this.sortGlyph.ToolTip = L(this.S.ProvidersSortedAlphabetically
            ? "Sorted alphabetically (enabled first) — click to use your custom order"
            : "Sort providers alphabetically (enabled first)");
        foreach (var entry in filtered)
        {
            this.sidebarRows.Children.Add(this.ProviderSidebarRow(entry));
        }
        if (filtered.Count == 0)
        {
            var none = MenuElements.Text(L("No matching providers"), Typography.Footnote, this.palette.Secondary);
            none.Margin = new Thickness(18, 4, 0, 0);
            this.sidebarRows.Children.Add(none);
        }
        if (this.controller.Store.CatalogError is { } error && catalog.Count == 0)
        {
            var text = MenuElements.Text(error, Typography.Footnote, this.palette.Error, wrapping: TextWrapping.Wrap);
            text.Margin = new Thickness(18, 4, 12, 0);
            this.sidebarRows.Children.Add(text);
        }
    }

    /// `SettingsSidebarSearchField`: magnifier, placeholder and a clear button in a rounded field.
    private FrameworkElement SearchField()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glass = MenuElements.Text("\uE721", 12, this.palette.Secondary);
        glass.FontFamily = Typography.Symbols;
        glass.VerticalAlignment = VerticalAlignment.Center;
        glass.Margin = new Thickness(0, 0, 6, 0);
        grid.Children.Add(glass);

        this.search.BorderThickness = new Thickness(0);
        this.search.Background = Brushes.Transparent;
        this.search.Foreground = Palette.Brush(this.palette.Primary);
        this.search.CaretBrush = Palette.Brush(this.palette.Primary);
        this.search.FontFamily = Typography.Family;
        this.search.FontSize = Typography.Body;
        this.search.Padding = new Thickness(0);
        this.search.VerticalContentAlignment = VerticalAlignment.Center;
        var placeholder = MenuElements.Text(L("Search providers"), Typography.Body, this.palette.Tertiary);
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.Margin = new Thickness(2, 0, 0, 0);
        var input = new Grid();
        input.Children.Add(this.search);
        input.Children.Add(placeholder);
        Grid.SetColumn(input, 1);
        grid.Children.Add(input);

        var clear = MenuElements.Text("\uE711", 10, this.palette.Secondary);
        clear.FontFamily = Typography.Symbols;
        clear.VerticalAlignment = VerticalAlignment.Center;
        clear.Margin = new Thickness(6, 0, 0, 0);
        clear.Cursor = Cursors.Hand;
        clear.ToolTip = L("Clear");
        clear.Visibility = Visibility.Collapsed;
        clear.MouseLeftButtonUp += (_, _) => this.search.Clear();
        Grid.SetColumn(clear, 2);
        grid.Children.Add(clear);

        this.search.TextChanged += (_, _) =>
        {
            var empty = this.search.Text.Length == 0;
            placeholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            this.RebuildSidebar();
        };
        return new Border
        {
            CornerRadius = new CornerRadius(6),
            Height = 28,
            Padding = new Thickness(8, 0, 8, 0),
            Background = Palette.Brush(this.palette.IsDark ? Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            BorderBrush = Palette.Brush(this.palette.Separator),
            BorderThickness = new Thickness(1),
            Child = grid,
            Cursor = Cursors.IBeam,
        };
    }

    /// `SettingsSidebarProviderRow`: monochrome brand glyph, dimmed when disabled, status dot when enabled, and
    /// enable/disable in the context menu.
    private FrameworkElement ProviderSidebarRow(ProviderCatalogEntry entry)
    {
        var key = "provider:" + entry.Provider;
        var selected = this.selection == key;
        var foreground = selected ? this.palette.SelectionText : entry.Enabled ? this.palette.Primary : this.palette.Secondary;
        var icon = new Image
        {
            Source = ProviderIcons.Template(entry.IconResourceName, foreground),
            Width = 16,
            Height = 16,
        };
        var iconHost = new Border { Width = 22, Height = 22, Child = icon };
        FrameworkElement? dot = null;
        if (entry.Enabled && this.S.StatusChecksEnabled)
        {
            dot = new System.Windows.Shapes.Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = Palette.Brush(StatusDotColor(this.controller.Store.Payload(entry.Provider)?.Status?.Indicator ?? "none")),
            };
        }
        var row = this.SidebarRow(key, entry.DisplayName, iconHost, dot, foreground);
        row.Opacity = entry.Enabled || selected ? 1 : 0.62;
        var menu = new ContextMenu();
        var toggle = new MenuItem { Header = L(entry.Enabled ? "Disable" : "Enable") };
        toggle.Click += async (_, _) => await this.SetProviderEnabled(entry, !entry.Enabled);
        menu.Items.Add(toggle);
        row.ContextMenu = menu;
        return row;
    }

    private static Color StatusDotColor(string? indicator) => indicator switch
    {
        "none" => Color.FromRgb(0x34, 0xC7, 0x59),
        "minor" => Color.FromRgb(0xFF, 0xCC, 0x00),
        "major" => Color.FromRgb(0xFF, 0x95, 0x00),
        "critical" => Color.FromRgb(0xFF, 0x3B, 0x30),
        _ => Color.FromRgb(0x8E, 0x8E, 0x93),
    };

    private List<ProviderCatalogEntry> OrderedProviders()
    {
        var catalog = this.controller.Store.Catalog.ToList();
        return this.controller.Settings.ProvidersSortedAlphabetically
            ? catalog.OrderBy(entry => entry.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList()
            : catalog;
    }

    private static FrameworkElement Chip(string glyph, Color color) => new Border
    {
        Width = 22,
        Height = 22,
        CornerRadius = new CornerRadius(5),
        Background = Palette.Brush(color),
        Child = new TextBlock
        {
            Text = glyph,
            FontFamily = Typography.Symbols,
            FontSize = 12,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private FrameworkElement SidebarRow(string key, string title, FrameworkElement icon, FrameworkElement? trailing, Color? textColor = null)
    {
        var selected = this.selection == key;
        var grid = new Grid { Height = 32 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        icon.Margin = new Thickness(10, 0, 8, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(icon);
        var label = MenuElements.Text(title, Typography.Body, textColor ?? (selected ? this.palette.SelectionText : this.palette.Primary));
        label.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        if (trailing != null)
        {
            trailing.Margin = new Thickness(6, 0, 10, 0);
            Grid.SetColumn(trailing, 2);
            grid.Children.Add(trailing);
        }
        var row = new Border
        {
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(8, 1, 8, 1),
            Background = selected ? Palette.Brush(this.palette.Accent) : Brushes.Transparent,
            Child = grid,
            Cursor = Cursors.Hand,
        };
        if (!selected)
        {
            row.MouseEnter += (_, _) => row.Background = Palette.Brush(this.palette.Fill);
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        }
        row.MouseLeftButtonUp += (_, args) =>
        {
            if (args.OriginalSource is DependencyObject source && trailing != null && IsDescendant(source, trailing))
            {
                return;
            }
            this.selection = key;
            this.RebuildSidebar();
            this.ShowPane();
        };
        return row;
    }

    private static bool IsDescendant(DependencyObject node, DependencyObject ancestor)
    {
        for (var current = node; current != null; current = VisualTreeHelper.GetParent(current))
        {
            if (current == ancestor)
            {
                return true;
            }
        }
        return false;
    }

    // MARK: - Panes

    private void ShowPane()
    {
        this.palette = Palette.Current;
        var form = new FormBuilder(this.palette);
        switch (this.selection)
        {
            case "general": this.General(form); break;
            case "usageSpend": this.UsageSpend(form); break;
            case "notifications": this.Notifications(form); break;
            case "menuBar": this.MenuBar(form); break;
            case "menu": this.MenuPane(form); break;
            case "advanced": this.Advanced(form); break;
            case "about": this.About(form); break;
            default:
                var provider = this.selection.StartsWith("provider:", StringComparison.Ordinal) ? this.selection[9..] : null;
                var entry = this.controller.Store.Catalog.FirstOrDefault(item => item.Provider == provider);
                if (entry != null)
                {
                    this.ProviderPane(form, entry);
                }
                else
                {
                    this.General(form);
                }
                break;
        }
        this.detail.Content = form.Root;
    }

    private AppSettings S => this.controller.Settings;

    private void Save() => this.S.Save();

    private void General(FormBuilder form)
    {
        form.Title(L("tab_general"));
        var system = form.Section(L("section_system"));
        var languages = new List<(string, string)> { ("system", L("language_system")) };
        languages.AddRange(Localization.AvailableLanguages().Select(code => (code, Localization.DisplayName(code))));
        system.Picker(L("language_title"), L("language_subtitle"), languages, this.S.AppLanguage, value =>
        {
            this.S.AppLanguage = value;
            this.Save();
            this.controller.ApplyLanguage();
            this.Title = $"CodexBar {L("Settings...").TrimEnd('.', '…')}";
            this.RebuildSidebar();
            this.ShowPane();
        });
        system.Toggle(L("start_at_login_title"), null, this.S.LaunchAtLogin, on =>
        {
            this.S.LaunchAtLogin = on;
            this.Save();
            StartupRegistration.Apply(on);
        });

        var refreshing = form.Section(
            L("section_refreshing"),
            this.S.RefreshFrequency == RefreshFrequency.Manual ? L("manual_refresh_hint") : null);
        refreshing.Picker(L("refresh_interval_title"), null, new[]
        {
            (RefreshFrequency.Manual, L("refresh_manual")),
            (RefreshFrequency.OneMinute, L("refresh_1min")),
            (RefreshFrequency.TwoMinutes, L("refresh_2min")),
            (RefreshFrequency.FiveMinutes, L("refresh_5min")),
            (RefreshFrequency.FifteenMinutes, L("refresh_15min")),
            (RefreshFrequency.ThirtyMinutes, L("refresh_30min")),
        }, this.S.RefreshFrequency, value =>
        {
            this.S.RefreshFrequency = value;
            this.Save();
            this.controller.ApplyRefreshInterval();
            this.ShowPane();
        });
        refreshing.Toggle(L("refresh_on_open_title"), null, this.S.RefreshAllProvidersOnMenuOpen, on =>
        {
            this.S.RefreshAllProvidersOnMenuOpen = on;
            this.Save();
        });
        refreshing.Toggle(L("check_provider_status_title"), L("check_provider_status_subtitle"), this.S.StatusChecksEnabled, on =>
        {
            this.S.StatusChecksEnabled = on;
            this.Save();
        });

        var footer = new DockPanel { Margin = new Thickness(4, 4, 4, 0) };
        var quit = new Button { Content = L("quit_app"), Padding = new Thickness(12, 3, 12, 3) };
        quit.Click += (_, _) => this.controller.Quit();
        DockPanel.SetDock(quit, Dock.Right);
        footer.Children.Add(quit);
        footer.Children.Add(MenuElements.Text(L("version_format", AppController.Version), Typography.Footnote, this.palette.Secondary));
        form.Add(footer);
    }

    private void UsageSpend(FormBuilder form)
    {
        form.Title(L("tab_usage_spend"));
        var section = form.Section(L("section_cost_summary"), L("cost_data_explanation"));
        section.Toggle(L("cost_summary_title"), L("show_cost_summary_subtitle"), this.S.TokenCostUsageEnabled, on =>
        {
            this.S.TokenCostUsageEnabled = on;
            this.Save();
            if (on)
            {
                _ = this.controller.Store.RefreshCostAsync(force: true);
            }
        });
        if (!this.S.TokenCostUsageEnabled)
        {
            return;
        }
        var status = form.Section();
        var store = this.controller.Store;
        foreach (var entry in store.EnabledProviders().Where(item => item.SupportsTokenCost))
        {
            string line;
            if (store.IsRefreshingCost)
            {
                line = L("cost_status_fetching", entry.DisplayName, "…");
            }
            else if (store.Cost(entry.Provider) is { } cost && cost.Error == null)
            {
                var updated = cost.UpdatedAt.HasValue ? UsageFormatter.UpdatedString(cost.UpdatedAt.Value, DateTimeOffset.Now) : "—";
                var window = cost.HistoryDays.HasValue ? L("Last %d days", cost.HistoryDays.Value) : L("Last 30 days");
                var spend = cost.Last30DaysCostUSD.HasValue ? UsageFormatter.CurrencyString(cost.Last30DaysCostUSD.Value, cost.CurrencyCode ?? "USD") : "—";
                line = L("cost_status_snapshot", entry.DisplayName, updated, window, spend);
            }
            else if (store.Cost(entry.Provider)?.Error is { } error)
            {
                line = L("cost_status_error", entry.DisplayName, error.Message);
            }
            else if (store.CostError is { } costError)
            {
                line = L("cost_status_error", entry.DisplayName, costError);
            }
            else
            {
                line = L("cost_status_no_data", entry.DisplayName);
            }
            status.Text(line);
        }
        var refresh = new Button { Content = L("Refresh"), Padding = new Thickness(12, 3, 12, 3), HorizontalAlignment = HorizontalAlignment.Left };
        refresh.Click += (_, _) => _ = this.controller.Store.RefreshCostAsync(force: true);
        refresh.Margin = new Thickness(0, 0, 0, 18);
        form.Add(refresh);

        foreach (var entry in store.EnabledProviders().Where(item => item.SupportsTokenCost))
        {
            if (store.Cost(entry.Provider) is not { } cost || cost.Daily.Count == 0)
            {
                continue;
            }
            this.SpendDashboard(form, entry, cost);
        }
    }

    /// Per-provider spend dashboard (the Windows take on `PreferencesSpendDashboardPane`): totals, the daily
    /// chart and the model mix for the reporting window.
    private void SpendDashboard(FormBuilder form, ProviderCatalogEntry entry, CostPayload cost)
    {
        var currency = cost.CurrencyCode ?? "USD";
        var windowLabel = cost.HistoryLabel != null ? L(cost.HistoryLabel) : L("Last %d days", cost.HistoryDays ?? 30);
        var section = form.Section(entry.DisplayName);

        var kpis = new UniformGrid { Columns = 3 };
        FrameworkElement Kpi(string title, string value, string? detail)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            panel.Children.Add(MenuElements.Text(title, Typography.Footnote, this.palette.Secondary));
            panel.Children.Add(MenuElements.Text(value, 18, this.palette.Primary, FontWeights.SemiBold));
            if (detail != null)
            {
                panel.Children.Add(MenuElements.Text(detail, Typography.Footnote, this.palette.Secondary));
            }
            return panel;
        }
        kpis.Children.Add(Kpi(L("Today"),
            cost.SessionCostUSD.HasValue ? UsageFormatter.CurrencyString(cost.SessionCostUSD.Value, currency) : "—",
            cost.SessionTokens.HasValue ? L("%@ tokens", UsageFormatter.TokenCountString(cost.SessionTokens.Value)) : null));
        kpis.Children.Add(Kpi(windowLabel,
            cost.Last30DaysCostUSD.HasValue ? UsageFormatter.CurrencyString(cost.Last30DaysCostUSD.Value, currency) : "—",
            cost.Last30DaysTokens.HasValue ? L("%@ tokens", UsageFormatter.TokenCountString(cost.Last30DaysTokens.Value)) : null));
        var activeDays = cost.Daily.Count(day => (day.TotalTokens ?? 0) > 0 || (day.TotalCost ?? 0) > 0);
        var average = activeDays > 0 && cost.Last30DaysCostUSD.HasValue ? cost.Last30DaysCostUSD.Value / activeDays : (double?)null;
        kpis.Children.Add(Kpi(L("Avg / active day"),
            average.HasValue ? UsageFormatter.CurrencyString(average.Value, currency) : "—",
            L("%d active days", activeDays)));
        section.Custom(kpis);

        section.Custom(CostHistoryView.Build(cost, CardModelBuilder.BrandColor(entry), this.palette, 520));

        var models = cost.Daily
            .SelectMany(day => day.ModelBreakdowns ?? new List<CostModelBreakdown>())
            .GroupBy(model => CostHistoryView.ModelDisplayName(model.ModelName))
            .Select(group => (Name: group.Key, Cost: group.Sum(model => model.Cost ?? 0), Tokens: group.Sum(model => model.TotalTokens ?? 0)))
            .OrderByDescending(model => model.Cost)
            .ThenByDescending(model => model.Tokens)
            .ToList();
        if (models.Count == 0)
        {
            return;
        }
        var totalCost = models.Sum(model => model.Cost);
        var table = new StackPanel();
        table.Children.Add(MenuElements.Text($"{L("Models")} ({windowLabel})", Typography.Footnote, this.palette.Secondary, FontWeights.SemiBold));
        foreach (var model in models)
        {
            var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            var share = totalCost > 0 ? model.Cost / totalCost * 100 : 0;
            var nameStack = new StackPanel();
            nameStack.Children.Add(MenuElements.Text(model.Name, Typography.Body, this.palette.Primary));
            nameStack.Children.Add(new UsageProgressBar
            {
                Percent = share,
                Tint = CardModelBuilder.BrandColor(entry),
                Track = this.palette.ProgressTrack,
                Margin = new Thickness(0, 4, 24, 0),
                Height = 4,
            });
            row.Children.Add(nameStack);
            var tokens = MenuElements.Text(L("%@ tokens", UsageFormatter.TokenCountString(model.Tokens)), Typography.Footnote, this.palette.Secondary);
            tokens.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(tokens, 1);
            row.Children.Add(tokens);
            var costText = MenuElements.Text(UsageFormatter.CurrencyString(model.Cost, currency), Typography.Body, this.palette.Primary, FontWeights.Medium);
            costText.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(costText, 2);
            row.Children.Add(costText);
            table.Children.Add(row);
        }
        section.Custom(table);
    }

    private void Notifications(FormBuilder form)
    {
        form.Title(L("tab_notifications"));
        var alerts = form.Section(L("section_alerts"));
        alerts.Toggle(L("threshold_warnings_title"), L("quota_warning_notifications_subtitle"), this.S.QuotaWarningNotificationsEnabled, on =>
        {
            this.S.QuotaWarningNotificationsEnabled = on;
            this.Save();
        });
        alerts.Picker(L("quota_warnings_title"), null, new[]
        {
            ("50,20", "50%, 20%"),
            ("50,25,10", "50%, 25%, 10%"),
            ("25,10", "25%, 10%"),
            ("20", "20%"),
            ("10", "10%"),
        }, string.Join(",", this.S.QuotaWarningThresholds), value =>
        {
            this.S.QuotaWarningThresholds = value.Split(',').Select(int.Parse).ToList();
            this.Save();
        });
    }

    private void MenuBar(FormBuilder form)
    {
        form.Title(L("tab_menu_bar"));
        var combined = form.Section(L("section_combined_icon"));
        combined.Toggle(L("merge_icons_title"), L("merge_icons_subtitle"), this.S.MergeIcons, on =>
        {
            this.S.MergeIcons = on;
            this.Save();
        });
        combined.Picker(L("switcher_rows_title"), L("Show provider icons in the switcher (otherwise show a weekly progress line)."), new[]
        {
            (true, L("switcher_rows_icons")),
            (false, L("switcher_rows_progress")),
        }, this.S.SwitcherShowsIcons, value =>
        {
            this.S.SwitcherShowsIcons = value;
            this.Save();
        });
        combined.Toggle(L("show_most_used_provider_title"), L("show_most_used_provider_subtitle"), this.S.MenuBarShowsHighestUsage, on =>
        {
            this.S.MenuBarShowsHighestUsage = on;
            this.Save();
        });
    }

    private void MenuPane(FormBuilder form)
    {
        form.Title(L("tab_menu"));
        var usage = form.Section(L("section_usage"));
        usage.Picker(L("usage_bars_fill_title"), null, new[]
        {
            (false, L("usage_bars_fill_remaining")),
            (true, L("usage_bars_fill_used")),
        }, this.S.UsageBarsShowUsed, value =>
        {
            this.S.UsageBarsShowUsed = value;
            this.Save();
        });
        usage.Toggle(L("show_quota_warning_markers_title"), L("show_quota_warning_markers_subtitle"), this.S.QuotaWarningMarkersVisible, on =>
        {
            this.S.QuotaWarningMarkersVisible = on;
            this.Save();
        });
        usage.Toggle(L("show_pace_title"), L("show_pace_subtitle"), this.S.PaceVisible, on =>
        {
            this.S.PaceVisible = on;
            this.Save();
        });
        usage.Picker(L("reset_times_title"), null, new[]
        {
            (false, L("reset_times_countdown")),
            (true, L("reset_times_clock")),
        }, this.S.ResetTimesShowAbsolute, value =>
        {
            this.S.ResetTimesShowAbsolute = value;
            this.Save();
        });

        var content = form.Section(L("section_content"));
        content.Toggle(L("show_provider_changelog_links_title"), null, this.S.ProviderChangelogLinksEnabled, on =>
        {
            this.S.ProviderChangelogLinksEnabled = on;
            this.Save();
        });
        content.Toggle(L("show_credits_extra_usage_title"), L("show_credits_extra_usage_subtitle"), this.S.ShowOptionalCreditsAndExtraUsage, on =>
        {
            this.S.ShowOptionalCreditsAndExtraUsage = on;
            this.Save();
        });
    }

    private void Advanced(FormBuilder form)
    {
        form.Title(L("tab_advanced"));
        var cli = form.Section(L("section_command_line"));
        var resolved = this.controller.Cli.ResolveExecutable();
        var pathBox = new TextBox { Text = this.S.CliPath ?? "", MinWidth = 260 };
        pathBox.LostFocus += (_, _) =>
        {
            var value = pathBox.Text.Trim();
            this.S.CliPath = value.Length == 0 ? null : value;
            this.Save();
            _ = this.controller.Store.LoadCatalogAsync();
        };
        cli.Row(
            L("windows_cli_path_title"),
            resolved == null ? L("windows_cli_missing") : L("windows_cli_detected", resolved),
            pathBox);
        cli.Button(L("windows_open_config"), null, L("windows_open_config"), () =>
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codexbar", "config.json");
            var modern = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "codexbar", "config.json");
            var target = File.Exists(modern) ? modern : path;
            if (File.Exists(target))
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            else
            {
                Process.Start(new ProcessStartInfo("explorer.exe", Path.GetDirectoryName(target) ?? "") { UseShellExecute = true });
            }
        });

        var privacy = form.Section(L("section_privacy"));
        privacy.Toggle(L("hide_personal_info_title"), L("hide_personal_info_subtitle"), this.S.HidePersonalInfo, on =>
        {
            this.S.HidePersonalInfo = on;
            this.Save();
        });
    }

    private void About(FormBuilder form)
    {
        var header = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 20) };
        try
        {
            header.Children.Add(new Image
            {
                Source = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/CodexBar.ico")),
                Width = 96,
                Height = 96,
            });
        }
        catch (IOException)
        {
        }
        var name = MenuElements.Text("CodexBar", 22, this.palette.Primary, FontWeights.SemiBold);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(0, 10, 0, 4);
        header.Children.Add(name);
        var version = MenuElements.Text(L("version_format", AppController.Version), Typography.Footnote, this.palette.Secondary);
        version.HorizontalAlignment = HorizontalAlignment.Center;
        header.Children.Add(version);
        var tagline = MenuElements.Text(L("about_tagline"), Typography.Body, this.palette.Secondary, wrapping: TextWrapping.Wrap);
        tagline.HorizontalAlignment = HorizontalAlignment.Center;
        tagline.TextAlignment = TextAlignment.Center;
        tagline.Margin = new Thickness(0, 8, 0, 0);
        header.Children.Add(tagline);
        form.Add(header);

        var links = form.Section(L("section_links"));
        links.Button(L("link_github"), "github.com/steipete/CodexBar", L("link_github"), () => AppController.OpenUrl("https://github.com/steipete/CodexBar"));
        links.Button(L("link_website"), "steipete.me", L("link_website"), () => AppController.OpenUrl("https://steipete.me"));
        var copyright = MenuElements.Text(L("copyright"), Typography.Footnote, this.palette.Tertiary);
        copyright.HorizontalAlignment = HorizontalAlignment.Center;
        form.Add(copyright);
    }

    /// Port of `ProviderDetailView` (PreferencesProviderDetailView.swift): header with info rows, the inline usage
    /// section, the last fetch error, then connection fields and accounts.
    private void ProviderPane(FormBuilder form, ProviderCatalogEntry entry)
    {
        var store = this.controller.Store;
        var payload = store.Payload(entry.Provider);
        var model = this.controller.BuildCard(entry, this.palette);

        var head = form.Section();
        head.Custom(this.ProviderHeaderRow(entry, payload));
        head.Info(L("Source"), string.IsNullOrWhiteSpace(payload?.Source) ? "—" : payload!.Source);
        if (!string.IsNullOrWhiteSpace(payload?.Version))
        {
            head.Info(L("Version"), payload!.Version!);
        }
        head.Info(L("Updated"), this.UpdatedText(entry, payload));
        if (payload?.Status is { } status && status.Indicator != "unknown")
        {
            head.Info(L("Status"), !string.IsNullOrWhiteSpace(status.Description) ? status.Description!.Trim() : StatusLabel(status.Indicator));
        }
        if (!string.IsNullOrWhiteSpace(model.Email))
        {
            head.Info(L("Account"), model.Email);
        }
        if (!string.IsNullOrWhiteSpace(model.PlanText))
        {
            head.Info(L("Plan"), model.PlanText!);
        }

        this.UsageSection(form, entry, model);

        if (store.Error(entry.Provider) is { } fetchError)
        {
            var errorSection = form.Section();
            errorSection.Custom(this.ErrorView(entry, fetchError));
        }

        var cookieEditable = entry.ManualCookieSupported || entry.ManualCookieConfigured;
        if (cookieEditable)
        {
            var cookieSection = form.Section(L("provider_section_connection"), L("windows_cookie_header_hint"));
            var cookieBox = new PasswordBox { MinWidth = 220 };
            var saveCookie = new Button { Content = L("windows_api_key_save"), Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(8, 0, 0, 0) };
            var cookieRow = new StackPanel { Orientation = Orientation.Horizontal };
            cookieRow.Children.Add(cookieBox);
            cookieRow.Children.Add(saveCookie);
            cookieSection.Row(L("windows_cookie_header_title"), entry.ManualCookieConfigured ? L("windows_api_key_configured") : null, cookieRow);
            saveCookie.Click += async (_, _) =>
            {
                var header = cookieBox.Password.Trim();
                if (header.Length == 0)
                {
                    return;
                }
                saveCookie.IsEnabled = false;
                var error = await store.SetCookieHeaderAsync(entry, header);
                saveCookie.IsEnabled = true;
                cookieBox.Clear();
                if (error != null)
                {
                    MessageBox.Show(this, error, entry.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                this.RebuildSidebar();
                this.ShowPane();
                _ = store.RefreshAsync();
            };
        }
        else if (entry.WebSourceBlocked && !entry.SupportsAPIKey)
        {
            form.Section().Text(L("windows_no_cookie_note"), this.palette.Secondary);
        }

        if (entry.SupportsAPIKey)
        {
            var credentials = form.Section(cookieEditable ? null : L("provider_section_connection"));
            var box = new PasswordBox { MinWidth = 220 };
            var save = new Button { Content = L("windows_api_key_save"), Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(8, 0, 0, 0) };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(box);
            row.Children.Add(save);
            var subtitle = entry.ApiKeyConfigured ? L("windows_api_key_configured") : null;
            credentials.Row(L("windows_api_key_title"), subtitle, row);
            save.Click += async (_, _) =>
            {
                var key = box.Password.Trim();
                if (key.Length == 0)
                {
                    return;
                }
                save.IsEnabled = false;
                var error = await store.SetApiKeyAsync(entry, key);
                save.IsEnabled = true;
                box.Clear();
                if (error != null)
                {
                    MessageBox.Show(this, error, entry.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                this.RebuildSidebar();
                this.ShowPane();
                _ = store.RefreshAsync();
            };
        }

        if (AppController.LoginCommand(entry.Provider) is { } loginCommand)
        {
            var accounts = form.Section(L("Accounts"));
            var account = string.IsNullOrWhiteSpace(model.Email) ? L("windows_open_login_terminal") : model.Email;
            accounts.Button(account, loginCommand, L("Add Account"), () => this.controller.RunLogin(entry));
        }

        this.AccentColorSection(form, entry);
    }

    /// `ProviderAccentColorSettingsView`: hex field, color swatch (system color dialog) and Reset when overridden.
    private void AccentColorSection(FormBuilder form, ProviderCatalogEntry entry)
    {
        var section = form.Section(L("provider_accent_color_title"), L("provider_accent_color_footer"));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var current = CardModelBuilder.BrandColor(entry);
        var hex = new TextBox
        {
            Text = Hex(current),
            Width = 92,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = Typography.Body,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = L("provider_accent_color_hex_label"),
        };
        var swatch = new Border
        {
            Width = 52,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Background = Palette.Brush(current),
            BorderBrush = Palette.Brush(this.palette.Separator),
            BorderThickness = new Thickness(3),
            Margin = new Thickness(10, 0, 0, 0),
            Cursor = Cursors.Hand,
            ToolTip = L("provider_accent_color_title"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(hex);
        row.Children.Add(swatch);
        if (entry.AccentColorOverridden)
        {
            var reset = new Button
            {
                Content = L("provider_accent_color_reset"),
                Padding = new Thickness(10, 2, 10, 2),
                Margin = new Thickness(12, 0, 0, 0),
                FontFamily = Typography.Family,
                FontSize = Typography.Footnote,
                VerticalAlignment = VerticalAlignment.Center,
            };
            reset.Click += async (_, _) => await this.ApplyAccent(entry, null);
            row.Children.Add(reset);
        }

        void Commit()
        {
            var text = hex.Text.Trim();
            if (!text.StartsWith('#'))
            {
                text = "#" + text;
            }
            if (!System.Text.RegularExpressions.Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$"))
            {
                hex.Text = Hex(CardModelBuilder.BrandColor(entry));
                return;
            }
            if (!string.Equals(text, Hex(CardModelBuilder.BrandColor(entry)), StringComparison.OrdinalIgnoreCase))
            {
                _ = this.ApplyAccent(entry, text.ToUpperInvariant());
            }
        }
        hex.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                Commit();
            }
        };
        hex.LostKeyboardFocus += (_, _) => Commit();
        swatch.MouseLeftButtonUp += async (_, _) =>
        {
            if (ColorChooser.Show(this, CardModelBuilder.BrandColor(entry)) is { } picked)
            {
                await this.ApplyAccent(entry, Hex(picked));
            }
        };
        section.Custom(row);
    }

    private async System.Threading.Tasks.Task ApplyAccent(ProviderCatalogEntry entry, string? hex)
    {
        if (await this.controller.Store.SetAccentColorAsync(entry, hex) is { } error)
        {
            MessageBox.Show(this, error, entry.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        this.controller.UpdateTrayIcons();
        this.ShowPane();
    }

    private static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// `ProviderDetailHeaderRow`: brand glyph, name, "cli version • updated" subtitle, refresh and the enable switch.
    private FrameworkElement ProviderHeaderRow(ProviderCatalogEntry entry, ProviderPayload? payload)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new Image
        {
            Source = ProviderIcons.Template(entry.IconResourceName, this.palette.Secondary),
            Width = 28,
            Height = 28,
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(icon);

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(MenuElements.Text(entry.DisplayName, 16, this.palette.Primary, FontWeights.SemiBold));
        var detailLine = string.IsNullOrWhiteSpace(payload?.Version) ? entry.CliName : $"{entry.CliName} {payload!.Version}";
        var subtitle = MenuElements.Text($"{detailLine} • {this.UsageSubtitle(entry, payload)}", Typography.Footnote, this.palette.Secondary);
        subtitle.Margin = new Thickness(0, 2, 0, 0);
        titles.Children.Add(subtitle);
        Grid.SetColumn(titles, 1);
        row.Children.Add(titles);

        var refresh = new Button
        {
            Content = new TextBlock { Text = MenuElements.Glyphs.Refresh, FontFamily = Typography.Symbols, FontSize = 13, Foreground = Palette.Brush(this.palette.Secondary) },
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6),
            Margin = new Thickness(8, 0, 6, 0),
            Cursor = Cursors.Hand,
            ToolTip = L("Refresh"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        refresh.Click += (_, _) => this.controller.Refresh();
        Grid.SetColumn(refresh, 2);
        row.Children.Add(refresh);

        var toggle = new ToggleSwitch(entry.Enabled) { VerticalAlignment = VerticalAlignment.Center, ToolTip = L("Enabled") };
        toggle.Toggled += async on =>
        {
            if (!await this.SetProviderEnabled(entry, on))
            {
                toggle.IsOn = !on;
            }
        };
        Grid.SetColumn(toggle, 3);
        row.Children.Add(toggle);
        return row;
    }

    private async System.Threading.Tasks.Task<bool> SetProviderEnabled(ProviderCatalogEntry entry, bool on)
    {
        if (await this.controller.Store.SetProviderEnabledAsync(entry, on) is { } error)
        {
            MessageBox.Show(this, error, entry.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        this.RebuildSidebar();
        this.ShowPane();
        _ = this.controller.Store.RefreshAsync();
        return true;
    }

    /// Second half of `providerSubtitle`.
    private string UsageSubtitle(ProviderCatalogEntry entry, ProviderPayload? payload)
    {
        var store = this.controller.Store;
        if (store.IsStale(entry.Provider) || (payload?.Usage == null && store.Error(entry.Provider) != null))
        {
            return L("last_fetch_failed");
        }
        return payload?.Usage?.UpdatedAt is { } at && at != default
            ? UsageFormatter.UpdatedString(at, DateTimeOffset.Now)
            : L("usage_not_fetched_yet");
    }

    private string UpdatedText(ProviderCatalogEntry entry, ProviderPayload? payload)
    {
        if (payload?.Usage?.UpdatedAt is { } at && at != default)
        {
            return UsageFormatter.UpdatedString(at, DateTimeOffset.Now);
        }
        if (this.controller.Store.IsRefreshing)
        {
            return L("Refreshing");
        }
        return this.controller.Store.Error(entry.Provider) != null ? L("Unavailable") : L("Not fetched yet");
    }

    private static string StatusLabel(string indicator) => indicator switch
    {
        "none" => L("status_operational"),
        "minor" => L("status_partial_outage"),
        "major" => L("status_major_outage"),
        "critical" => L("status_critical_issue"),
        "maintenance" => L("status_maintenance"),
        _ => L("status_unknown"),
    };

    /// `ProviderMetricsInlineView` under the "Usage" header.
    private void UsageSection(FormBuilder form, ProviderCatalogEntry entry, CardModel model)
    {
        var usage = form.Section(L("Usage"));
        var hasContent = false;
        foreach (var metric in model.Metrics)
        {
            usage.Custom(this.MetricInlineRow(metric, model.ProgressColor));
            hasContent = true;
        }
        if (model.UsageNotes.Count > 0)
        {
            var notes = new StackPanel();
            foreach (var note in model.UsageNotes)
            {
                notes.Children.Add(MenuElements.Text(note, Typography.Footnote, this.palette.Secondary, wrapping: TextWrapping.Wrap, maxLines: 2));
            }
            usage.Custom(notes);
            hasContent = true;
        }
        if (model.CreditsText != null)
        {
            usage.Info(L("Credits"), model.CreditsText);
            hasContent = true;
        }
        if (model.LimitResetCredits is { } resetCredits)
        {
            usage.Custom(this.ResetCreditsInlineRow(resetCredits));
            hasContent = true;
        }
        if (model.ProviderCost is { } cost)
        {
            usage.Custom(this.CostInlineRow(cost, model.ProgressColor));
            hasContent = true;
        }
        if (model.TokenUsage is { } tokens)
        {
            usage.Custom(this.InlineTextRow(tokens.Header, tokens.SessionLine));
            usage.Custom(this.InlineTextRow("", tokens.MonthLine));
            hasContent = true;
        }
        if (!hasContent)
        {
            var placeholder = !entry.Enabled
                ? L("Disabled — no recent data")
                : this.controller.Store.IsRefreshing ? L("Refreshing") : model.Placeholder ?? L("No usage yet");
            usage.Text(placeholder);
        }
    }

    /// `ProviderMetricInlineRow`: title with percent, reset time on the right, bar, then meta and detail lines.
    private FrameworkElement MetricInlineRow(MetricModel metric, Color tint)
    {
        var row = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
        var header = new DockPanel { LastChildFill = true };
        var trailing = metric.StatusText ?? metric.ResetText;
        if (trailing != null)
        {
            var reset = MenuElements.Text(trailing, Typography.Footnote, this.palette.Secondary);
            reset.Margin = new Thickness(8, 0, 0, 0);
            reset.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(reset, Dock.Right);
            header.Children.Add(reset);
        }
        var title = metric.StatusText != null ? metric.Title : metric.TitleText;
        header.Children.Add(MenuElements.Text(title, Typography.Subheadline + 0.5, this.palette.Primary, FontWeights.SemiBold));
        row.Children.Add(header);
        if (metric.StatusText != null)
        {
            return row;
        }
        row.Children.Add(new UsageProgressBar
        {
            Percent = metric.Percent,
            Tint = tint,
            Track = this.palette.ProgressTrack,
            MarkerColor = Color.FromArgb(0xAD, this.palette.Primary.R, this.palette.Primary.G, this.palette.Primary.B),
            PacePercent = metric.PacePercent,
            PaceOnTop = metric.PaceOnTop,
            WarningMarkerPercents = metric.WarningMarkerPercents,
            Margin = new Thickness(0, 5, 0, 0),
        });
        if (metric.MetaText is { } meta)
        {
            var metaBlock = MenuElements.Text(meta, Typography.Footnote, this.palette.Secondary);
            metaBlock.Margin = new Thickness(0, 5, 0, 0);
            row.Children.Add(metaBlock);
        }
        if (metric.DetailText is { } detail && detail.Length > 0)
        {
            var detailBlock = MenuElements.Text(detail, Typography.Footnote, this.palette.Tertiary);
            detailBlock.Margin = new Thickness(0, 3, 0, 0);
            row.Children.Add(detailBlock);
        }
        return row;
    }

    /// `ProviderLimitResetCreditsInlineRow`: title with the available count, expiries right-aligned below.
    private FrameworkElement ResetCreditsInlineRow(LimitResetCreditsModel model)
    {
        var row = new StackPanel { Margin = new Thickness(0, 2, 0, 2), ToolTip = model.HelpText };
        var header = new DockPanel { LastChildFill = true };
        var count = MenuElements.Text(model.Text, Typography.Footnote, this.palette.Secondary);
        count.Margin = new Thickness(8, 0, 0, 0);
        count.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(count, Dock.Right);
        header.Children.Add(count);
        header.Children.Add(MenuElements.Text(L("Limit Reset Credits"), Typography.Subheadline + 0.5, this.palette.Primary, FontWeights.SemiBold));
        row.Children.Add(header);
        var expiries = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        var clock = MenuElements.Text("\uE823", Typography.Caption - 1, this.palette.Tertiary);
        clock.FontFamily = Typography.Symbols;
        clock.VerticalAlignment = VerticalAlignment.Center;
        clock.Margin = new Thickness(0, 1, 4, 0);
        expiries.Children.Add(clock);
        expiries.Children.Add(MenuElements.Text(model.ExpirySummary, Typography.Caption, this.palette.Tertiary));
        row.Children.Add(expiries);
        return row;
    }

    /// `ProviderMetricInlineCostRow`.
    private FrameworkElement CostInlineRow(ProviderCostSectionModel section, Color tint)
    {
        var row = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
        var header = new DockPanel { LastChildFill = true };
        if (section.PercentLine != null)
        {
            var percent = MenuElements.Text(section.PercentLine, Typography.Footnote, this.palette.Secondary);
            percent.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(percent, Dock.Right);
            header.Children.Add(percent);
        }
        header.Children.Add(MenuElements.Text(section.Title, Typography.Subheadline + 0.5, this.palette.Primary, FontWeights.SemiBold));
        row.Children.Add(header);
        if (section.PercentUsed is { } used)
        {
            row.Children.Add(new UsageProgressBar { Percent = used, Tint = tint, Track = this.palette.ProgressTrack, Margin = new Thickness(0, 5, 0, 0) });
        }
        var spend = MenuElements.Text(section.SpendLine, Typography.Footnote, this.palette.Secondary);
        spend.HorizontalAlignment = HorizontalAlignment.Right;
        spend.Margin = new Thickness(0, 5, 0, 0);
        row.Children.Add(spend);
        return row;
    }

    /// `ProviderMetricInlineTextRow`.
    private FrameworkElement InlineTextRow(string title, string value)
    {
        var row = new DockPanel { LastChildFill = true };
        var valueBlock = MenuElements.Text(value, Typography.Footnote, this.palette.Secondary);
        valueBlock.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(valueBlock, Dock.Right);
        row.Children.Add(valueBlock);
        row.Children.Add(MenuElements.Text(title, Typography.Subheadline + 0.5, this.palette.Primary, FontWeights.SemiBold));
        return row;
    }

    /// `ProviderErrorView`: title, the message (selectable) and a copy button.
    private FrameworkElement ErrorView(ProviderCatalogEntry entry, string message)
    {
        var panel = new StackPanel();
        var header = new DockPanel { LastChildFill = true };
        var copy = new Button
        {
            Content = L("Copy"),
            Padding = new Thickness(10, 2, 10, 2),
            FontFamily = Typography.Family,
            FontSize = Typography.Footnote,
        };
        copy.Click += (_, _) => Clipboard.SetText(message);
        DockPanel.SetDock(copy, Dock.Right);
        header.Children.Add(copy);
        var title = MenuElements.Text(L("last_fetch_failed_with_provider", entry.DisplayName), Typography.Body, this.palette.Primary, FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(title);
        panel.Children.Add(header);
        var body = MenuElements.Text(message, Typography.Footnote, this.palette.Secondary, wrapping: TextWrapping.Wrap, maxLines: 6);
        body.Margin = new Thickness(0, 6, 0, 0);
        body.ToolTip = message;
        panel.Children.Add(body);
        return panel;
    }
}
