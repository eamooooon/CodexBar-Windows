using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodexBar.Windows.Platform;

namespace CodexBar.Windows.Tray;

/// Port of the Mac menu bar meter (Sources/CodexBar/IconRenderer.swift): two capsule bars on an 18pt canvas —
/// the primary window on top (12px at 2×), the weekly window below (8px) — drawn monochrome like a template image.
public static class TrayIconRenderer
{
    private const double Canvas = 18;
    private const double CreditsCap = 1000;

    private readonly record struct Bar(double X, double Y, double Width, double Height);

    // Mac pixel rects at 2× (bottom-up) converted to top-down points on the 18pt canvas.
    private static readonly Bar TopBar = new(1.5, 18 - 15.5, 15, 6);
    private static readonly Bar BottomBar = new(1.5, 18 - 6.5, 15, 4);
    private static readonly Bar CreditsBar = new(1.5, 18 - 15, 15, 8);
    private static readonly Bar CreditsBottomBar = new(1.5, 18 - 5, 15, 3);

    public static IntPtr CreateIcon(
        double? primaryRemaining,
        double? weeklyRemaining,
        double? creditsRemaining,
        bool stale,
        int pixelSize)
    {
        var baseColor = Colors.White;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var scale = pixelSize / Canvas;
            context.PushTransform(new ScaleTransform(scale, scale));
            Draw(context, baseColor, primaryRemaining, weeklyRemaining, creditsRemaining, stale, scale);
            context.Pop();
        }
        var bitmap = new RenderTargetBitmap(pixelSize, pixelSize, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return ToIcon(bitmap, pixelSize);
    }

    private static void Draw(
        DrawingContext context,
        Color baseColor,
        double? top,
        double? weekly,
        double? credits,
        bool stale,
        double scale)
    {
        var trackFillAlpha = stale ? 0.18 : 0.28;
        var trackStrokeAlpha = stale ? 0.28 : 0.44;
        var fillAlpha = stale ? 0.55 : 1.0;
        var creditsRatio = credits.HasValue ? Math.Min(credits.Value / CreditsCap * 100, 100) : (double?)null;
        var hasWeekly = weekly.HasValue;
        var weeklyAvailable = hasWeekly && weekly!.Value > 0;

        void DrawBar(Bar bar, double? remaining, double alpha = 1)
        {
            var rect = new Rect(bar.X, bar.Y, bar.Width, bar.Height);
            var radius = bar.Height / 2;
            context.DrawRoundedRectangle(Brush(baseColor, trackFillAlpha * alpha), null, rect, radius, radius);
            const double strokeWidth = 1;
            var inset = strokeWidth / 2;
            var strokeRect = new Rect(rect.X + inset, rect.Y + inset, Math.Max(0, rect.Width - strokeWidth), Math.Max(0, rect.Height - strokeWidth));
            context.DrawRoundedRectangle(null, new Pen(Brush(baseColor, trackStrokeAlpha * alpha), strokeWidth), strokeRect, radius - inset, radius - inset);
            if (remaining is { } value)
            {
                var fillWidth = rect.Width * Math.Clamp(value, 0, 100) / 100;
                if (fillWidth > 0)
                {
                    context.PushClip(new RectangleGeometry(rect, radius, radius));
                    context.DrawRectangle(Brush(baseColor, fillAlpha * alpha), null, new Rect(rect.X, rect.Y, fillWidth, rect.Height));
                    context.Pop();
                }
            }
        }

        if (weekly is > 0 && top == null)
        {
            // Some providers surface their only meaningful quota in the secondary slot.
            DrawBar(CreditsBar, weekly);
        }
        else if (weeklyAvailable)
        {
            DrawBar(TopBar, top);
            DrawBar(BottomBar, weekly);
        }
        else if (!hasWeekly)
        {
            if (top == null && creditsRatio is { } ratio)
            {
                DrawBar(CreditsBar, ratio);
                DrawBar(CreditsBottomBar, null, 0.45);
            }
            else if (top is { } value)
            {
                // One meaningful quota reads as one meter instead of a half-empty two-lane icon.
                DrawBar(CreditsBar, value);
            }
            else
            {
                DrawBar(TopBar, null);
                DrawBar(BottomBar, null, 0.45);
            }
        }
        else
        {
            // Weekly exhausted: credits (or the primary window) on top, weekly below.
            if (creditsRatio is { } ratio)
            {
                DrawBar(CreditsBar, ratio);
            }
            else
            {
                DrawBar(TopBar, top);
            }
            DrawBar(CreditsBottomBar, weekly);
        }
    }

    private static SolidColorBrush Brush(Color color, double alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * Math.Clamp(alpha, 0, 1)), color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    public static IntPtr ToIcon(BitmapSource source, int size)
    {
        var stride = size * 4;
        var pixels = new byte[stride * size];
        source.CopyPixels(pixels, stride, 0);
        // Pbgra32 is premultiplied; icons expect straight alpha.
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            if (alpha is > 0 and < 255)
            {
                pixels[i] = (byte)Math.Min(255, pixels[i] * 255 / alpha);
                pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] * 255 / alpha);
                pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] * 255 / alpha);
            }
        }
        var header = new NativeMethods.BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
            biWidth = size,
            biHeight = -size,
            biPlanes = 1,
            biBitCount = 32,
        };
        var color = NativeMethods.CreateDIBSection(IntPtr.Zero, ref header, 0, out var bits, IntPtr.Zero, 0);
        if (color == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }
        Marshal.Copy(pixels, 0, bits, pixels.Length);
        var mask = NativeMethods.CreateBitmap(size, size, 1, 1, IntPtr.Zero);
        var info = new NativeMethods.ICONINFO { fIcon = true, hbmColor = color, hbmMask = mask };
        var icon = NativeMethods.CreateIconIndirect(ref info);
        NativeMethods.DeleteObject(color);
        NativeMethods.DeleteObject(mask);
        return icon;
    }
}
