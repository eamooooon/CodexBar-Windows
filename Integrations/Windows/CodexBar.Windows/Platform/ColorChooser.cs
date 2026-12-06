using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CodexBar.Windows.Platform;

/// The system color dialog (`ChooseColorW`), standing in for SwiftUI's `ColorPicker`.
public static class ColorChooser
{
    private const int CC_RGBINIT = 0x1;
    private const int CC_FULLOPEN = 0x2;

    private static readonly int[] CustomColors = new int[16];

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CHOOSECOLOR
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public int rgbResult;
        public IntPtr lpCustColors;
        public int Flags;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public IntPtr lpTemplateName;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChooseColorW")]
    private static extern bool ChooseColor(ref CHOOSECOLOR choose);

    public static Color? Show(Window owner, Color initial)
    {
        var custom = GCHandle.Alloc(CustomColors, GCHandleType.Pinned);
        try
        {
            var choose = new CHOOSECOLOR
            {
                lStructSize = Marshal.SizeOf<CHOOSECOLOR>(),
                hwndOwner = new WindowInteropHelper(owner).Handle,
                rgbResult = initial.R | (initial.G << 8) | (initial.B << 16),
                lpCustColors = custom.AddrOfPinnedObject(),
                Flags = CC_RGBINIT | CC_FULLOPEN,
            };
            if (!ChooseColor(ref choose))
            {
                return null;
            }
            var rgb = choose.rgbResult;
            return Color.FromRgb((byte)(rgb & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)((rgb >> 16) & 0xFF));
        }
        finally
        {
            custom.Free();
        }
    }
}
