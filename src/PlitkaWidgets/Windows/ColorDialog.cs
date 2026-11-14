using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PlitkaWidgets.Interop;

namespace PlitkaWidgets.Windows;

/// <summary>Системный диалог выбора цвета (comdlg32). Альфа-канал сохраняется из исходного цвета.</summary>
internal static class ColorDialog
{
    private static readonly int[] CustomColors = Enumerable.Repeat(0x00FFFFFF, 16).ToArray();

    public static Color? Pick(Window owner, Color initial)
    {
        var custom = Marshal.AllocCoTaskMem(16 * sizeof(int));
        try
        {
            Marshal.Copy(CustomColors, 0, custom, 16);
            var cc = new Win32.CHOOSECOLORW
            {
                lStructSize = Marshal.SizeOf<Win32.CHOOSECOLORW>(),
                hwndOwner = new WindowInteropHelper(owner).Handle,
                rgbResult = initial.R | (initial.G << 8) | (initial.B << 16),
                lpCustColors = custom,
                Flags = Win32.CC_RGBINIT | Win32.CC_FULLOPEN | Win32.CC_ANYCOLOR,
            };
            if (!Win32.ChooseColor(ref cc)) return null;
            Marshal.Copy(custom, CustomColors, 0, 16);
            return Color.FromArgb(initial.A, (byte)(cc.rgbResult & 0xFF), (byte)((cc.rgbResult >> 8) & 0xFF), (byte)((cc.rgbResult >> 16) & 0xFF));
        }
        finally
        {
            Marshal.FreeCoTaskMem(custom);
        }
    }
}
