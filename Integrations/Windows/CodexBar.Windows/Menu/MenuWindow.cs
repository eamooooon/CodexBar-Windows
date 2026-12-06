using System;
using System.Collections.Generic;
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

/// The status item menu. Section order follows `StatusItemController.rebuildMenuContent` and
/// `MenuDescriptor.build`: switcher → card → contextual actions → Refresh/Settings/About/Quit.
public sealed class MenuWindow : Window
{
    private const double ScreenMargin = 8;
    private readonly AppController controller;
    private readonly StackPanel content = new();
    private const double Shadow = FlyoutSurface.ShadowMargin;
    private readonly ScrollViewer scroller;
    private readonly FlyoutSurface chrome;
    private Rect? anchor;
    private bool suppressDeactivate;

    public MenuWindow(AppController controller)
    {
        this.controller = controller;
        this.WindowStyle = WindowStyle.None;
        this.AllowsTransparency = true;
        this.Background = Brushes.Transparent;
        this.ResizeMode = ResizeMode.NoResize;
        this.ShowInTaskbar = false;
        this.Topmost = true;
        this.ShowActivated = true;
        this.SizeToContent = SizeToContent.Height;
        this.Width = MenuElements.MenuWidth + 2 + Shadow * 2;
        this.UseLayoutRounding = true;
        this.Title = "CodexBar";
        this.scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = this.content,
            Focusable = false,
        };
        this.chrome = new FlyoutSurface(new Thickness(0, 5, 0, 5)) { Content = this.scroller };
        this.Content = this.chrome;

        this.SourceInitialized += (_, _) =>
        {
            WindowEffects.HideFromAltTab(this);
            this.ApplyMaterial();
        };
        this.Deactivated += (_, _) =>
        {
            if (this.suppressDeactivate)
            {
                return;
            }
            // Clicking inside the submenu activates it; that must not dismiss the menu.
            this.Dispatcher.BeginInvoke(() =>
            {
                if (!this.IsActive && this.submenu?.IsActive != true)
                {
                    this.Hide();
                }
            }, System.Windows.Threading.DispatcherPriority.Background);
        };
        this.IsVisibleChanged += (_, _) =>
        {
            if (!this.IsVisible)
            {
                this.CloseSubmenu();
            }
        };
        this.PreviewKeyDown += this.OnKeyDown;
    }

    private SubmenuWindow? submenu;

    private void OpenSubmenu(string key, FrameworkElement row, Func<FrameworkElement> content)
    {
        if (this.submenu == null)
        {
            this.submenu = new SubmenuWindow();
            this.submenu.Deactivated += (_, _) => this.Dispatcher.BeginInvoke(() =>
            {
                if (!this.IsActive && this.submenu?.IsActive != true)
                {
                    this.Hide();
                }
            }, System.Windows.Threading.DispatcherPriority.Background);
            this.submenu.PreviewKeyDown += (_, args) =>
            {
                if (args.Key == Key.Escape)
                {
                    args.Handled = true;
                    this.CloseSubmenu();
                    this.Activate();
                }
            };
        }
        this.submenu.ShowBeside(key, content(), this, row);
    }

    private void CloseSubmenu()
    {
        this.submenu?.Hide();
    }

    /// Clicking the card's chart expands the detailed usage beside the menu; the "Usage details" link toggles it.
    private void ToggleUsageDetails(ProviderCatalogEntry entry, FrameworkElement card, string? date)
    {
        var key = "details:" + entry.Provider;
        if (date == null && this.submenu?.IsVisible == true && this.submenu.Key == key)
        {
            this.CloseSubmenu();
            return;
        }
        if (this.controller.Store.Cost(entry.Provider) is not { } cost)
        {
            return;
        }
        var (work, scale) = WindowEffects.MonitorAt(new Point((this.Left + this.ActualWidth / 2) * this.DpiScale(), (this.Top + 10) * this.DpiScale()));
        var maxHeight = Math.Min(780, work.Height / scale - ScreenMargin * 2 - 12);
        this.OpenSubmenu(key, card, () => new UsageDetailPanel(entry, cost, this.controller.Store, Palette.Current, date, maxHeight));
    }

    private double DpiScale() => VisualTreeHelper.GetDpi(this).DpiScaleX;

    public string SourceKey { get; private set; } = AppController.MergedIconKey;

    private Palette palette = Palette.Current;

    private void ApplyMaterial()
    {
        this.palette = Palette.Current;
        this.chrome.Apply(this.palette);
    }

    public void ShowFor(string sourceKey, Rect? iconRect)
    {
        this.SourceKey = sourceKey;
        this.anchor = iconRect;
        this.Rebuild();
        this.suppressDeactivate = true;
        this.Show();
        this.ApplyMaterial();
        this.UpdateLayout();
        this.Position();
        this.Activate();
        if (new System.Windows.Interop.WindowInteropHelper(this).Handle is var handle && handle != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(handle);
        }
        this.suppressDeactivate = false;
    }

    public void RebuildIfVisible()
    {
        // Rebuilding would detach the row that owns an open submenu.
        if (this.IsVisible && this.submenu?.IsVisible != true)
        {
            var offset = this.scroller.VerticalOffset;
            this.Rebuild();
            this.UpdateLayout();
            this.scroller.ScrollToVerticalOffset(offset);
            this.Position();
        }
    }

    /// Opens above the notification area like a Windows flyout, clamped to the monitor's work area.
    private void Position()
    {
        Point physical;
        if (this.anchor is { } rect)
        {
            physical = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        }
        else
        {
            NativeMethods.GetCursorPos(out var cursor);
            physical = new Point(cursor.X, cursor.Y);
        }
        var (work, scale) = WindowEffects.MonitorAt(physical);
        var workArea = new Rect(work.X / scale, work.Y / scale, work.Width / scale, work.Height / scale);
        var point = new Point(physical.X / scale, physical.Y / scale);
        this.scroller.MaxHeight = Math.Max(200, workArea.Height - ScreenMargin * 2 - 10);
        // Lay out the visible surface; the window itself extends `Shadow` beyond it on every side.
        var width = (this.ActualWidth > 0 ? this.ActualWidth : this.Width) - Shadow * 2;
        var height = this.ActualHeight - Shadow * 2;

        var left = point.X - width / 2;
        double top;
        if (point.Y >= workArea.Bottom - 1)
        {
            top = workArea.Bottom - height - ScreenMargin;
        }
        else if (point.Y <= workArea.Top + 1)
        {
            top = workArea.Top + ScreenMargin;
        }
        else
        {
            top = point.Y - height - ScreenMargin;
        }
        if (point.X >= workArea.Right - 1)
        {
            left = workArea.Right - width - ScreenMargin;
        }
        else if (point.X <= workArea.Left + 1)
        {
            left = workArea.Left + ScreenMargin;
        }
        this.Left = Math.Clamp(left, workArea.Left + ScreenMargin, Math.Max(workArea.Left + ScreenMargin, workArea.Right - width - ScreenMargin)) - Shadow;
        this.Top = Math.Clamp(top, workArea.Top + ScreenMargin, Math.Max(workArea.Top + ScreenMargin, workArea.Bottom - height - ScreenMargin)) - Shadow;
    }

    private void OnKeyDown(object sender, KeyEventArgs args)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (args.Key == Key.Escape)
        {
            this.Hide();
        }
        else if (ctrl && args.Key == Key.R)
        {
            this.controller.Refresh();
        }
        else if (ctrl && args.Key == Key.OemComma)
        {
            this.controller.OpenSettings();
        }
        else if (ctrl && args.Key == Key.Q)
        {
            this.controller.Quit();
        }
        else
        {
            return;
        }
        args.Handled = true;
    }

    // MARK: - Content

    private void Rebuild()
    {
        var palette = this.palette = Palette.Current;
        this.content.Children.Clear();
        var store = this.controller.Store;
        var enabled = store.EnabledProviders();

        if (store.Catalog.Count == 0 && store.CatalogError != null)
        {
            this.content.Children.Add(MenuElements.SecondaryTextRow(palette, store.CatalogError));
            this.content.Children.Add(MenuElements.Separator(palette));
            this.AddMetaSection(palette);
            return;
        }

        var merged = this.SourceKey == AppController.MergedIconKey && this.controller.ShouldMergeIcons;
        ProviderCatalogEntry? current;
        var showOverview = false;
        if (merged)
        {
            showOverview = this.controller.OverviewSelected;
            var selected = this.controller.SelectedProvider;
            current = enabled.FirstOrDefault(entry => entry.Provider == selected) ?? enabled.FirstOrDefault();
            this.AddSwitcher(palette, enabled, showOverview ? ProviderSwitcher.OverviewKey : current?.Provider ?? "");
        }
        else
        {
            current = enabled.FirstOrDefault(entry => entry.Provider == this.SourceKey) ?? enabled.FirstOrDefault();
        }

        if (current == null)
        {
            this.content.Children.Add(MenuElements.SecondaryTextRow(palette, L("No usage configured.")));
            this.content.Children.Add(MenuElements.Separator(palette));
        }
        else if (showOverview)
        {
            this.AddOverview(palette, enabled);
        }
        else
        {
            FrameworkElement? card = null;
            var entry = current;
            card = CardView.Build(this.controller.BuildCard(current, palette), palette,
                openUsageDetails: date => this.ToggleUsageDetails(entry, card!, date));
            this.content.Children.Add(card);
            this.content.Children.Add(MenuElements.Separator(palette));
        }

        if (current != null && this.AddActionsSection(palette, current))
        {
            this.content.Children.Add(MenuElements.Separator(palette));
        }
        this.AddMetaSection(palette);
    }

    private void AddSwitcher(Palette palette, IReadOnlyList<ProviderCatalogEntry> enabled, string selectedKey)
    {
        var segments = new List<SwitcherSegment> { new(ProviderSwitcher.OverviewKey, L("Overview"), null, palette.Accent, null) };
        foreach (var entry in enabled)
        {
            var usage = this.controller.Store.Payload(entry.Provider)?.Usage;
            var remaining = usage?.Secondary?.RemainingPercent ?? usage?.Primary?.RemainingPercent;
            segments.Add(new SwitcherSegment(entry.Provider, entry.ShortDisplayName, entry.IconResourceName, CardModelBuilder.BrandColor(entry), remaining));
        }
        this.content.Children.Add(ProviderSwitcher.Build(segments, selectedKey, this.controller.Settings.SwitcherShowsIcons, palette, key =>
        {
            if (key == ProviderSwitcher.OverviewKey)
            {
                this.controller.OverviewSelected = true;
            }
            else
            {
                this.controller.SelectedProvider = key;
            }
            this.CloseSubmenu();
            this.controller.UpdateTrayIcons();
            this.RebuildIfVisible();
        }));
        this.content.Children.Add(MenuElements.Separator(palette));
    }

    /// Overview rows: compact cards; clicking one selects that provider (`selectOverviewProvider`).
    private void AddOverview(Palette palette, IReadOnlyList<ProviderCatalogEntry> enabled)
    {
        for (var index = 0; index < enabled.Count; index++)
        {
            var entry = enabled[index];
            var card = CardView.Build(this.controller.BuildCard(entry, palette), palette, compact: true);
            var row = new Border { Background = Brushes.Transparent, Child = card, Cursor = Cursors.Arrow };
            row.MouseEnter += (_, _) => row.Background = Palette.Brush(palette.Fill);
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, _) =>
            {
                this.controller.SelectedProvider = entry.Provider;
                this.controller.UpdateTrayIcons();
                this.RebuildIfVisible();
            };
            this.content.Children.Add(row);
            this.content.Children.Add(MenuElements.Separator(palette));
        }
    }

    /// `MenuDescriptor.actionsSection`.
    private bool AddActionsSection(Palette palette, ProviderCatalogEntry entry)
    {
        var added = false;
        var payload = this.controller.Store.Payload(entry.Provider);
        if (AppController.LoginCommand(entry.Provider) != null)
        {
            var email = payload?.Usage?.Identity?.AccountEmail ?? payload?.Usage?.AccountEmail;
            var hasAccount = !string.IsNullOrWhiteSpace(email);
            var glyph = hasAccount ? MenuElements.Glyphs.SwitchAccount : MenuElements.Glyphs.AddAccount;
            this.content.Children.Add(MenuElements.ActionRow(
                palette, L(hasAccount ? "Switch Account..." : "Add Account..."), glyph, null, () =>
                {
                    this.Hide();
                    this.controller.RunLogin(entry);
                }));
            added = true;
        }
        if (entry.DashboardURL != null)
        {
            this.content.Children.Add(MenuElements.ActionRow(palette, L("Usage Dashboard"), MenuElements.Glyphs.Dashboard, null, () =>
            {
                this.Hide();
                AppController.OpenUrl(entry.DashboardURL);
            }));
            added = true;
        }
        var statusURL = entry.StatusPageURL ?? entry.StatusLinkURL;
        if (statusURL != null)
        {
            this.content.Children.Add(MenuElements.ActionRow(palette, L("Status Page"), MenuElements.Glyphs.StatusPage, null, () =>
            {
                this.Hide();
                AppController.OpenUrl(statusURL);
            }));
            added = true;
        }
        if (this.controller.Settings.ProviderChangelogLinksEnabled && entry.ChangelogURL != null)
        {
            this.content.Children.Add(MenuElements.ActionRow(palette, L("Changelog"), MenuElements.Glyphs.Changelog, null, () =>
            {
                this.Hide();
                AppController.OpenUrl(entry.ChangelogURL);
            }));
            added = true;
        }
        // A failed status fetch arrives as "unknown" carrying the transport error; the Mac menu only lists real incidents.
        if (payload?.Status is { } status && status.Indicator is not ("none" or "unknown"))
        {
            var label = !string.IsNullOrWhiteSpace(status.Description) ? status.Description!.Trim() : StatusLabel(status.Indicator);
            if (status.UpdatedAt is { } updated)
            {
                label = $"{label} — {UsageFormatter.UpdatedString(updated, DateTimeOffset.Now)}";
            }
            this.content.Children.Add(MenuElements.SecondaryTextRow(palette, label));
            added = true;
        }
        return added;
    }

    private static string StatusLabel(string indicator) => indicator switch
    {
        "minor" => L("status_partial_outage"),
        "major" => L("status_major_outage"),
        "critical" => L("status_critical_issue"),
        "maintenance" => L("status_maintenance"),
        _ => L("status_unknown"),
    };

    /// `MenuDescriptor.metaSection`.
    private void AddMetaSection(Palette palette)
    {
        var refreshTitle = this.controller.Store.IsRefreshing ? $"{L("Refreshing")}…" : L("Refresh");
        this.content.Children.Add(MenuElements.ActionRow(palette, refreshTitle, MenuElements.Glyphs.Refresh, "Ctrl+R", this.controller.Refresh));
        this.content.Children.Add(MenuElements.ActionRow(palette, L("Settings..."), MenuElements.Glyphs.Settings, "Ctrl+,", () => this.controller.OpenSettings()));
        this.content.Children.Add(MenuElements.ActionRow(palette, $"{L("About CodexBar")} (v{AppController.Version})", MenuElements.Glyphs.About, null,
            () => this.controller.OpenSettings("about")));
        this.content.Children.Add(MenuElements.ActionRow(palette, L("Quit"), MenuElements.Glyphs.Quit, "Ctrl+Q", this.controller.Quit));
    }
}
