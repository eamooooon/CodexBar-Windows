using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CodexBar.Windows.Platform;
using CodexBar.Windows.Presentation;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows.Menu;

/// WPF rendering of `UsageMenuCardView` (Sources/CodexBar/MenuCardView.swift) with `UsageMenuCardLayout` metrics.
public static class CardView
{
    private const double HorizontalPadding = 20;
    private const double HeaderOnlyVerticalPadding = 6;
    private const double HeaderContentSpacing = 6;
    private const double SectionTopPadding = 6;
    private const double UsageSectionTopPadding = 10;
    private const double SectionBottomPadding = 6;
    private const double HeaderLineSpacing = 4;
    private const double HeaderColumnSpacing = 12;

    public static FrameworkElement Build(CardModel model, Palette palette, bool compact = false, System.Action<string?>? openUsageDetails = null)
    {
        var root = new StackPanel
        {
            Width = MenuElements.MenuWidth,
            Margin = new Thickness(
                0,
                model.HasDetails ? SectionTopPadding : HeaderOnlyVerticalPadding,
                0,
                model.HasDetails ? SectionBottomPadding : HeaderOnlyVerticalPadding),
        };
        var content = new StackPanel { Margin = new Thickness(HorizontalPadding, 0, HorizontalPadding, 0) };
        root.Children.Add(content);
        content.Children.Add(Header(model, palette));

        if (!model.HasDetails)
        {
            return root;
        }

        var divider = MenuElements.Divider(palette);
        divider.Margin = new Thickness(
            0,
            HeaderContentSpacing,
            0,
            model.HasUsageContent ? SectionBottomPadding + UsageSectionTopPadding : SectionBottomPadding);
        content.Children.Add(divider);

        var sections = new StackPanel();
        content.Children.Add(sections);
        void AddSection(FrameworkElement element)
        {
            if (sections.Children.Count > 0)
            {
                element.Margin = new Thickness(0, 12, 0, 0);
            }
            sections.Children.Add(element);
        }
        void AddDivider()
        {
            if (sections.Children.Count > 0)
            {
                AddSection(MenuElements.Divider(palette));
            }
        }

        if (model.HasUsageContent)
        {
            var usage = new StackPanel();
            foreach (var metric in model.Metrics)
            {
                var row = MetricRow(metric, model.ProgressColor, palette, compact);
                if (usage.Children.Count > 0)
                {
                    row.Margin = new Thickness(0, 12, 0, 0);
                }
                usage.Children.Add(row);
            }
            if (model.LimitResetCredits is { } resetCredits)
            {
                if (usage.Children.Count > 0)
                {
                    var resetDivider = MenuElements.Divider(palette);
                    resetDivider.Margin = new Thickness(0, 12, 0, 0);
                    usage.Children.Add(resetDivider);
                }
                var block = LimitResetCredits(resetCredits, palette);
                block.Margin = new Thickness(0, usage.Children.Count > 0 ? 12 : 0, 0, 0);
                usage.Children.Add(block);
            }
            if (model.Placeholder != null)
            {
                usage.Children.Add(MenuElements.Text(model.Placeholder, Typography.Subheadline, palette.Secondary));
            }
            foreach (var note in model.UsageNotes)
            {
                usage.Children.Add(MenuElements.Text(note, Typography.Footnote, palette.Secondary, wrapping: TextWrapping.Wrap, maxLines: 2));
            }
            if (!compact && model.InlineDashboard != null)
            {
                var dashboard = InlineDashboardView.Build(model.InlineDashboard, model.ProgressColor, palette, openUsageDetails);
                if (usage.Children.Count > 0)
                {
                    dashboard.Margin = new Thickness(0, 12, 0, 0);
                }
                usage.Children.Add(dashboard);
            }
            AddSection(usage);
        }

        if (!compact)
        {
            if (model.DetailRows.Count > 0)
            {
                var details = new StackPanel();
                foreach (var (label, value) in model.DetailRows)
                {
                    details.Children.Add(MenuElements.Text($"{label}: {value}", Typography.Footnote, palette.Secondary, wrapping: TextWrapping.Wrap));
                }
                AddSection(details);
            }
            if (model.CreditsText != null)
            {
                AddDivider();
                AddSection(Credits(model, palette));
            }
            if (model.ProviderCost != null)
            {
                AddDivider();
                AddSection(ProviderCost(model.ProviderCost, model.ProgressColor, palette));
            }
            if (model.TokenUsage != null)
            {
                AddDivider();
                AddSection(TokenUsage(model.TokenUsage, palette));
            }
        }
        return root;
    }

    private static FrameworkElement Header(CardModel model, Palette palette)
    {
        var header = new StackPanel();
        var first = new DockPanel { LastChildFill = true };
        var email = MenuElements.Text(model.Email, Typography.Subheadline, palette.Secondary);
        email.Margin = new Thickness(HeaderColumnSpacing, 0, 0, 0);
        email.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(email, Dock.Right);
        first.Children.Add(email);
        first.Children.Add(MenuElements.Text(model.ProviderName, Typography.Headline, palette.Primary, FontWeights.SemiBold));
        header.Children.Add(first);

        var second = new DockPanel { LastChildFill = true, Margin = new Thickness(0, HeaderLineSpacing, 0, 0) };
        if (model.PlanText != null)
        {
            var plan = MenuElements.Text(model.PlanText, Typography.Footnote, palette.Secondary);
            plan.Margin = new Thickness(HeaderColumnSpacing, 0, 0, 0);
            plan.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(plan, Dock.Right);
            second.Children.Add(plan);
        }
        var isError = model.SubtitleStyle == SubtitleStyle.Error;
        var subtitleText = model.IsStale && !isError ? $"{model.SubtitleText} {L("windows_tray_tooltip_stale")}" : model.SubtitleText;
        var subtitle = MenuElements.Text(
            subtitleText,
            Typography.Footnote,
            isError ? palette.Error : palette.Secondary,
            wrapping: isError ? TextWrapping.Wrap : TextWrapping.NoWrap,
            maxLines: isError ? 4 : 1);
        if (isError)
        {
            subtitle.ToolTip = model.SubtitleText;
            subtitle.MouseLeftButtonUp += (_, _) => Clipboard.SetText(model.SubtitleText);
        }
        second.Children.Add(subtitle);
        header.Children.Add(second);
        return header;
    }

    /// `MetricRow` + `MetricRowHeader` (MenuCardMetricRow.swift, UsageMenuCardHeaderAndUsageSectionView.swift).
    private static FrameworkElement MetricRow(MetricModel metric, Color tint, Palette palette, bool compact)
    {
        var row = new StackPanel();
        if (metric.StatusText != null)
        {
            row.Children.Add(MenuElements.Text(metric.Title, Typography.Body, palette.Primary, FontWeights.Medium));
            var status = MenuElements.Text(metric.StatusText, Typography.Footnote, palette.Secondary);
            status.Margin = new Thickness(0, 6, 0, 0);
            row.Children.Add(status);
            return row;
        }

        var header = new DockPanel { LastChildFill = true };
        if (!compact && metric.ResetText != null)
        {
            var reset = MenuElements.Text(metric.ResetText, Typography.Footnote, palette.Secondary, wrapping: TextWrapping.Wrap, maxLines: 2);
            reset.TextAlignment = TextAlignment.Right;
            reset.Margin = new Thickness(8, 0, 0, 0);
            reset.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(reset, Dock.Right);
            header.Children.Add(reset);
        }
        header.Children.Add(MenuElements.Text(metric.TitleText, Typography.Body, palette.Primary, FontWeights.Medium));
        row.Children.Add(header);

        row.Children.Add(new UsageProgressBar
        {
            Percent = metric.Percent,
            Tint = tint,
            Track = palette.ProgressTrack,
            MarkerColor = Color.FromArgb(0xAD, palette.Primary.R, palette.Primary.G, palette.Primary.B),
            PacePercent = metric.PacePercent,
            PaceOnTop = metric.PaceOnTop,
            WarningMarkerPercents = metric.WarningMarkerPercents,
            Margin = new Thickness(0, 6, 0, 0),
        });

        if (!compact && metric.MetaText is { } meta)
        {
            var metaBlock = MenuElements.Text(meta, Typography.Footnote, palette.Secondary, wrapping: TextWrapping.Wrap, maxLines: 2);
            metaBlock.Margin = new Thickness(0, 6, 0, 0);
            row.Children.Add(metaBlock);
        }
        if (!compact && metric.DetailText is { } detail)
        {
            var detailBlock = MenuElements.Text(detail, Typography.Footnote, palette.Secondary);
            detailBlock.Margin = new Thickness(0, 6, 0, 0);
            row.Children.Add(detailBlock);
        }
        return row;
    }

    /// `LimitResetCreditsContent`: title, then "N available" and the clock-prefixed expiries on one line.
    public static FrameworkElement LimitResetCredits(LimitResetCreditsModel model, Palette palette)
    {
        var panel = new StackPanel { ToolTip = model.HelpText };
        panel.Children.Add(MenuElements.Text(L("Limit Reset Credits"), Typography.Body, palette.Primary, FontWeights.Medium));
        var line = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 4, 0, 0) };
        var expiries = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
        var clock = MenuElements.Text("\uE823", Typography.Caption - 1, palette.Secondary);
        clock.FontFamily = Typography.Symbols;
        clock.VerticalAlignment = VerticalAlignment.Center;
        clock.Margin = new Thickness(0, 1, 4, 0);
        expiries.Children.Add(clock);
        expiries.Children.Add(MenuElements.Text(model.ExpirySummary, Typography.Caption, palette.Secondary));
        DockPanel.SetDock(expiries, Dock.Right);
        line.Children.Add(expiries);
        line.Children.Add(MenuElements.Text(model.Text, Typography.Footnote, palette.Primary, FontWeights.SemiBold));
        panel.Children.Add(line);
        return panel;
    }

    private static FrameworkElement Credits(CardModel model, Palette palette)
    {
        var panel = new StackPanel();
        panel.Children.Add(MenuElements.Text(L("Credits"), Typography.Body, palette.Primary, FontWeights.Medium));
        var text = MenuElements.Text(model.CreditsText!, Typography.Caption, palette.Primary);
        text.Margin = new Thickness(0, 6, 0, 0);
        panel.Children.Add(text);
        if (model.CreditsHintText != null)
        {
            var hint = MenuElements.Text(model.CreditsHintText, Typography.Footnote, palette.Secondary, wrapping: TextWrapping.Wrap, maxLines: 4);
            hint.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(hint);
        }
        return panel;
    }

    /// `ProviderCostContent` (MenuCardView+Costs.swift).
    private static FrameworkElement ProviderCost(ProviderCostSectionModel section, Color tint, Palette palette)
    {
        if (section.InlineValue)
        {
            var inline = new DockPanel { LastChildFill = true };
            var value = MenuElements.Text(section.SpendLine, Typography.Footnote, palette.Primary);
            value.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(value, Dock.Right);
            inline.Children.Add(value);
            inline.Children.Add(MenuElements.Text(section.Title, Typography.Body, palette.Primary, FontWeights.Medium));
            return inline;
        }

        var panel = new StackPanel();
        var titleRow = new DockPanel { LastChildFill = true };
        if (section.BalanceLine != null)
        {
            var balance = MenuElements.Text(section.BalanceLine, Typography.Footnote, palette.Secondary);
            balance.Margin = new Thickness(8, 0, 0, 0);
            balance.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(balance, Dock.Right);
            titleRow.Children.Add(balance);
        }
        titleRow.Children.Add(MenuElements.Text(section.Title, Typography.Body, palette.Primary, FontWeights.Medium));
        panel.Children.Add(titleRow);
        if (section.PercentUsed is { } percent)
        {
            panel.Children.Add(new UsageProgressBar
            {
                Percent = percent,
                Tint = tint,
                Track = palette.ProgressTrack,
                Margin = new Thickness(0, 6, 0, 0),
            });
        }
        var spendRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 6, 0, 0) };
        if (section.PercentLine != null)
        {
            var percentLine = MenuElements.Text(section.PercentLine, Typography.Footnote, palette.Secondary);
            DockPanel.SetDock(percentLine, Dock.Right);
            spendRow.Children.Add(percentLine);
        }
        spendRow.Children.Add(MenuElements.Text(section.SpendLine, Typography.Footnote, palette.Primary));
        panel.Children.Add(spendRow);
        if (section.PersonalSpendLine != null)
        {
            var personal = MenuElements.Text(section.PersonalSpendLine, Typography.Footnote, palette.Secondary);
            personal.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(personal);
        }
        return panel;
    }

    /// `TokenUsageSectionContent` (MenuCardView.swift).
    private static FrameworkElement TokenUsage(TokenUsageSectionModel section, Palette palette)
    {
        var panel = new StackPanel();
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(MenuElements.Text(section.Header, Typography.Body, palette.Primary, FontWeights.Medium));
        if (section.IsRefreshing)
        {
            var spinner = MenuElements.Text("\uE895", 11, palette.Secondary);
            spinner.FontFamily = Typography.Symbols;
            spinner.Margin = new Thickness(6, 0, 0, 0);
            spinner.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(spinner);
        }
        panel.Children.Add(header);
        void Line(string text, Color color, bool wrap = false)
        {
            var block = MenuElements.Text(text, Typography.Footnote, color, wrapping: wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, maxLines: wrap ? 4 : 1);
            block.Margin = new Thickness(0, 6, 0, 0);
            panel.Children.Add(block);
        }
        Line(section.SessionLine, palette.Primary);
        Line(section.MonthLine, palette.Primary);
        if (!string.IsNullOrEmpty(section.MeteredLine))
        {
            Line(section.MeteredLine, palette.Primary);
        }
        if (!string.IsNullOrEmpty(section.HintLine))
        {
            Line(section.HintLine, palette.Secondary, wrap: true);
        }
        if (!string.IsNullOrEmpty(section.ErrorLine))
        {
            Line(section.ErrorLine, palette.Error, wrap: true);
        }
        return panel;
    }
}
