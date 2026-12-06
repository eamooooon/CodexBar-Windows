using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CodexBar.Windows.Menu;
using CodexBar.Windows.Platform;

namespace CodexBar.Windows.Settings;

/// Grouped settings form in the style of the Mac `Form { Section {...} }.formStyle(.grouped)` panes.
public sealed class FormBuilder
{
    private readonly Palette palette;

    public FormBuilder(Palette palette)
    {
        this.palette = palette;
        this.Root = new StackPanel { Margin = new Thickness(28, 20, 28, 28), MaxWidth = 720 };
    }

    public StackPanel Root { get; }

    public void Title(string text)
    {
        var title = MenuElements.Text(text, 20, this.palette.Primary, FontWeights.SemiBold);
        title.Margin = new Thickness(2, 0, 0, 16);
        this.Root.Children.Add(title);
    }

    public Section Section(string? header = null, string? footer = null)
    {
        if (header != null)
        {
            var label = MenuElements.Text(header, Typography.Footnote + 1, this.palette.Secondary, FontWeights.SemiBold);
            label.Margin = new Thickness(4, 6, 0, 6);
            this.Root.Children.Add(label);
        }
        var section = new Section(this.palette);
        this.Root.Children.Add(section.Container);
        if (footer != null)
        {
            var note = MenuElements.Text(footer, Typography.Footnote, this.palette.Secondary, wrapping: TextWrapping.Wrap);
            note.Margin = new Thickness(4, 6, 4, 0);
            this.Root.Children.Add(note);
        }
        section.Container.Margin = new Thickness(0, 0, 0, footer == null ? 18 : 6);
        if (footer != null)
        {
            this.Root.Children.Add(new Border { Height = 12 });
        }
        return section;
    }

    public void Add(UIElement element) => this.Root.Children.Add(element);
}

public sealed class Section
{
    private readonly Palette palette;
    private readonly StackPanel rows = new();

    public Section(Palette palette)
    {
        this.palette = palette;
        this.Container = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = Palette.Brush(palette.GroupBackground),
            BorderBrush = Palette.Brush(palette.Separator),
            BorderThickness = new Thickness(1),
            Child = this.rows,
        };
    }

    public Border Container { get; }

    private void AddRow(FrameworkElement row)
    {
        if (this.rows.Children.Count > 0)
        {
            this.rows.Children.Add(new Border
            {
                Height = 1,
                Background = Palette.Brush(this.palette.Separator),
                Margin = new Thickness(12, 0, 0, 0),
            });
        }
        this.rows.Children.Add(row);
    }

    public FrameworkElement Row(string title, string? subtitle, FrameworkElement? control)
    {
        var grid = new Grid { Margin = new Thickness(12, 9, 12, 9), MinHeight = 22 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(MenuElements.Text(title, Typography.Body, this.palette.Primary, wrapping: TextWrapping.Wrap));
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            var detail = MenuElements.Text(subtitle, Typography.Footnote, this.palette.Secondary, wrapping: TextWrapping.Wrap);
            detail.Margin = new Thickness(0, 2, 0, 0);
            labels.Children.Add(detail);
        }
        grid.Children.Add(labels);
        if (control != null)
        {
            control.Margin = new Thickness(16, 0, 0, 0);
            control.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
        }
        this.AddRow(grid);
        return grid;
    }

    /// `LabeledContent` with a secondary value (`ProviderDetailInfoRow`).
    public FrameworkElement Info(string title, string value)
    {
        var text = MenuElements.Text(value, Typography.Body, this.palette.Secondary, wrapping: TextWrapping.Wrap, maxLines: 2);
        text.TextAlignment = TextAlignment.Right;
        text.MaxWidth = 380;
        text.ToolTip = value;
        return this.Row(title, null, text);
    }

    public ToggleSwitch Toggle(string title, string? subtitle, bool value, Action<bool> changed)
    {
        var toggle = new ToggleSwitch(value);
        toggle.Toggled += changed;
        this.Row(title, subtitle, toggle);
        return toggle;
    }

    public ComboBox Picker<T>(string title, string? subtitle, IEnumerable<(T Value, string Label)> options, T selected, Action<T> changed)
    {
        var items = options.ToList();
        var combo = new ComboBox { MinWidth = 150, FontFamily = Typography.Family, FontSize = Typography.Body };
        foreach (var (_, label) in items)
        {
            combo.Items.Add(label);
        }
        combo.SelectedIndex = Math.Max(0, items.FindIndex(item => EqualityComparer<T>.Default.Equals(item.Value, selected)));
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
            {
                changed(items[combo.SelectedIndex].Value);
            }
        };
        this.Row(title, subtitle, combo);
        return combo;
    }

    public void Text(string text, Color? color = null)
    {
        var block = MenuElements.Text(text, Typography.Footnote, color ?? this.palette.Secondary, wrapping: TextWrapping.Wrap);
        block.Margin = new Thickness(12, 9, 12, 9);
        this.AddRow(block);
    }

    public void Custom(FrameworkElement element)
    {
        element.Margin = new Thickness(12, 9, 12, 9);
        this.AddRow(element);
    }

    public Button Button(string title, string? subtitle, string buttonTitle, Action action)
    {
        var button = new Button
        {
            Content = buttonTitle,
            Padding = new Thickness(12, 3, 12, 3),
            FontFamily = Typography.Family,
            FontSize = Typography.Body,
        };
        button.Click += (_, _) => action();
        this.Row(title, subtitle, button);
        return button;
    }
}
