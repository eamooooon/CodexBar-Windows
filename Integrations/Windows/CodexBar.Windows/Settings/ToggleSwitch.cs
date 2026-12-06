using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CodexBar.Windows.Platform;

namespace CodexBar.Windows.Settings;

/// Compact switch matching the Mac settings toggles (accent track when on, white knob).
public sealed class ToggleSwitch : FrameworkElement
{
    private const double TrackWidth = 32;
    private const double TrackHeight = 18;
    private bool isOn;

    public ToggleSwitch(bool isOn)
    {
        this.isOn = isOn;
        this.Width = TrackWidth;
        this.Height = TrackHeight;
        this.Cursor = Cursors.Hand;
        this.Focusable = true;
        this.VerticalAlignment = VerticalAlignment.Center;
    }

    public event Action<bool>? Toggled;

    public bool IsOn
    {
        get => this.isOn;
        set
        {
            if (this.isOn == value)
            {
                return;
            }
            this.isOn = value;
            this.InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!this.IsEnabled)
        {
            return;
        }
        this.IsOn = !this.IsOn;
        this.Toggled?.Invoke(this.IsOn);
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key is Key.Space or Key.Enter)
        {
            this.IsOn = !this.IsOn;
            this.Toggled?.Invoke(this.IsOn);
            e.Handled = true;
        }
    }

    protected override void OnRender(DrawingContext context)
    {
        var palette = Palette.Current;
        var opacity = this.IsEnabled ? 1.0 : 0.45;
        context.PushOpacity(opacity);
        var track = this.isOn
            ? palette.Accent
            : palette.IsDark ? Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x26, 0x00, 0x00, 0x00);
        context.DrawRoundedRectangle(new SolidColorBrush(track), null, new Rect(0, 0, TrackWidth, TrackHeight), TrackHeight / 2, TrackHeight / 2);
        var knobRadius = TrackHeight / 2 - 2;
        var knobX = this.isOn ? TrackWidth - TrackHeight / 2 : TrackHeight / 2;
        var shadow = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0));
        context.DrawEllipse(shadow, null, new Point(knobX, TrackHeight / 2 + 0.5), knobRadius + 0.5, knobRadius + 0.5);
        context.DrawEllipse(Brushes.White, null, new Point(knobX, TrackHeight / 2), knobRadius, knobRadius);
        context.Pop();
    }
}
