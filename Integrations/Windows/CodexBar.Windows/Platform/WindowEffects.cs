using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CodexBar.Windows.Platform;

/// Native window helpers: Mica for Settings, tool-window styling and monitor metrics. Menus draw their own
/// material (`FlyoutSurface`) because DWM corners are smaller than the Mac menu's.
public static class WindowEffects
{
    public static bool SupportsSystemBackdrop => Environment.OSVersion.Version.Build >= 22621;

    public static void ApplyMica(Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }
        var darkMode = dark ? 1 : 0;
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));
        if (!SupportsSystemBackdrop)
        {
            return;
        }
        if (HwndSource.FromHwnd(handle) is { CompositionTarget: { } target })
        {
            target.BackgroundColor = Colors.Transparent;
        }
        var margins = new NativeMethods.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        NativeMethods.DwmExtendFrameIntoClientArea(handle, ref margins);
        var mica = 2;
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE, ref mica, sizeof(int));
    }

    public static void HideFromAltTab(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        style = (style | NativeMethods.WS_EX_TOOLWINDOW) & ~NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
    }

    /// Work area (physical pixels) and DPI scale of the monitor containing `point`.
    public static (Rect WorkArea, double Scale) MonitorAt(Point physicalPoint)
    {
        var point = new NativeMethods.POINT { X = (int)physicalPoint.X, Y = (int)physicalPoint.Y };
        var monitor = NativeMethods.MonitorFromPoint(point, 2);
        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        NativeMethods.GetMonitorInfoW(monitor, ref info);
        var scale = 1.0;
        if (NativeMethods.GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 && dpiX > 0)
        {
            scale = dpiX / 96.0;
        }
        var work = info.rcWork;
        return (new Rect(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top), scale);
    }
}
