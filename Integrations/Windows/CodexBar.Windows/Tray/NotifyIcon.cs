using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using CodexBar.Windows.Platform;

namespace CodexBar.Windows.Tray;

/// One notification-area icon (the Windows counterpart of an NSStatusItem).
public sealed class NotifyIcon : IDisposable
{
    private const int CallbackMessage = NativeMethods.WM_USER + 0x42;
    private static int nextId = 1;
    private static readonly int TaskbarCreated = NativeMethods.RegisterWindowMessageW("TaskbarCreated");

    private readonly HwndSource window;
    private readonly int id;
    private IntPtr icon;
    private string tooltip = "CodexBar";
    private bool added;

    public NotifyIcon()
    {
        this.id = nextId++;
        // A hidden top-level window (not HWND_MESSAGE) so TaskbarCreated and theme broadcasts arrive.
        var parameters = new HwndSourceParameters("CodexBarTray" + this.id)
        {
            Width = 0,
            Height = 0,
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = 0x00000080,
        };
        this.window = new HwndSource(parameters);
        this.window.AddHook(this.WindowProc);
    }

    /// Raised for left click, keyboard selection and the context-menu gesture alike: like the Mac status item,
    /// every activation opens the same menu.
    public event Action? Activated;

    public event Action? DisplaySettingsChanged;

    public string ProviderKey { get; set; } = "";

    public void Update(IntPtr newIcon, string newTooltip)
    {
        var previous = this.icon;
        this.icon = newIcon;
        this.tooltip = newTooltip.Length > 127 ? newTooltip[..127] : newTooltip;
        var data = this.Data(NativeMethods.NIF_ICON | NativeMethods.NIF_TIP | NativeMethods.NIF_MESSAGE | NativeMethods.NIF_SHOWTIP);
        if (!this.added)
        {
            this.added = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data);
            data.uVersion = NativeMethods.NOTIFYICON_VERSION_4;
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_SETVERSION, ref data);
        }
        else
        {
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
        }
        if (previous != IntPtr.Zero && previous != newIcon)
        {
            NativeMethods.DestroyIcon(previous);
        }
    }

    /// Screen rectangle of the icon in physical pixels, when the shell exposes it.
    public Rect? IconRect()
    {
        var identifier = new NativeMethods.NOTIFYICONIDENTIFIER
        {
            cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONIDENTIFIER>(),
            hWnd = this.window.Handle,
            uID = this.id,
        };
        if (NativeMethods.Shell_NotifyIconGetRect(ref identifier, out var rect) != 0)
        {
            return null;
        }
        return new Rect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    public IntPtr Handle => this.window.Handle;

    private NativeMethods.NOTIFYICONDATAW Data(int flags) => new()
    {
        cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
        hWnd = this.window.Handle,
        uID = this.id,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = this.icon,
        szTip = this.tooltip,
        szInfo = "",
        szInfoTitle = "",
    };

    private IntPtr WindowProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == CallbackMessage)
        {
            var eventCode = unchecked((int)(lParam.ToInt64() & 0xFFFF));
            switch (eventCode)
            {
                case NativeMethods.NIN_SELECT:
                case NativeMethods.NIN_KEYSELECT:
                case NativeMethods.WM_CONTEXTMENU:
                    this.Activated?.Invoke();
                    handled = true;
                    break;
            }
        }
        else if (message == TaskbarCreated)
        {
            // Explorer restarted: re-register the icon.
            this.added = false;
            this.Update(this.icon, this.tooltip);
        }
        else if (message == NativeMethods.WM_SETTINGCHANGE || message == NativeMethods.WM_DPICHANGED)
        {
            this.DisplaySettingsChanged?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (this.added)
        {
            var data = this.Data(0);
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
            this.added = false;
        }
        if (this.icon != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(this.icon);
            this.icon = IntPtr.Zero;
        }
        this.window.Dispose();
    }
}
