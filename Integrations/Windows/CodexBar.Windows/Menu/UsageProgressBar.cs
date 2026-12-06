using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace CodexBar.Windows.Menu;

/// Port of `UsageProgressBar` (Sources/CodexBar/UsageProgressBar.swift): 6pt capsule track, brand fill, quota
/// warning punch-outs and the pace tip stripe (green in reserve, red in deficit).
public sealed class UsageProgressBar : FrameworkElement
{
    private const double BarHeight = 6;
    private const double PaceStripeWidth = 2;
    private const double PacePunchWidth = PaceStripeWidth * 3;
    private const double WarningPunchWidth = 5;
    private const double WarningStripeWidth = 1;

    public double Percent { get; init; }
    public Color Tint { get; init; }
    public Color Track { get; init; }
    public Color MarkerColor { get; init; }
    public double? PacePercent { get; init; }
    public bool PaceOnTop { get; init; } = true;
    public IReadOnlyList<double> WarningMarkerPercents { get; init; } = Array.Empty<double>();

    public UsageProgressBar()
    {
        this.Height = BarHeight;
        this.SnapsToDevicePixels = true;
    }

    /// Sub-0.5% renders empty and 99.5%+ full so the bar agrees with the rounded label.
    private static double RenderedFill(double percent)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        var display = Math.Round(clamped);
        return display <= 0 ? 0 : display >= 100 ? 100 : clamped;
    }

    protected override void OnRender(DrawingContext context)
    {
        var width = this.ActualWidth;
        var height = this.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }
        var radius = height / 2;
        var rect = new Rect(0, 0, width, height);
        Geometry bar = new RectangleGeometry(rect, radius, radius);

        var punches = new List<Rect>();
        var markers = this.WarningMarkerPercents
            .Select(value => Math.Clamp(value, 0, 100))
            .Where(value => value > 0 && value < 100)
            .Distinct()
            .ToList();
        foreach (var marker in markers)
        {
            var x = width * marker / 100;
            punches.Add(new Rect(Math.Round(x - WarningPunchWidth / 2), 0, WarningPunchWidth, height));
        }
        double? paceX = null;
        if (this.PacePercent is { } pace)
        {
            paceX = width * Math.Clamp(pace, 0, 100) / 100;
            punches.Add(new Rect(Math.Round(paceX.Value - PacePunchWidth / 2), 0, PacePunchWidth, height));
        }
        foreach (var punch in punches)
        {
            bar = Geometry.Combine(bar, new RectangleGeometry(punch), GeometryCombineMode.Exclude, null);
        }

        context.PushClip(bar);
        context.DrawRectangle(new SolidColorBrush(this.Track), null, rect);
        var fillWidth = width * RenderedFill(this.Percent) / 100;
        if (fillWidth > 0)
        {
            context.DrawRoundedRectangle(
                new SolidColorBrush(this.Tint), null, new Rect(0, 0, Math.Min(fillWidth, width), height), radius, radius);
        }
        context.Pop();

        foreach (var marker in markers)
        {
            var x = width * marker / 100;
            context.DrawRectangle(
                new SolidColorBrush(this.MarkerColor), null,
                new Rect(Math.Round(x - WarningStripeWidth / 2), 0, WarningStripeWidth, height));
        }
        if (paceX is { } stripeX)
        {
            var color = this.PaceOnTop ? Color.FromRgb(0x34, 0xC7, 0x59) : Color.FromRgb(0xFF, 0x3B, 0x30);
            context.DrawRectangle(
                new SolidColorBrush(color), null,
                new Rect(Math.Round(stripeX - PaceStripeWidth / 2), 0, PaceStripeWidth, height));
        }
    }
}
