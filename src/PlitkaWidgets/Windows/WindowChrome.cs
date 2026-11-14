using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PlitkaWidgets.Interop;

namespace PlitkaWidgets.Windows;

/// <summary>
/// Оформление обычных окон (менеджер, настройки) под Windows 11: тёмный заголовок и подложка Mica.
/// На Windows 10 Mica нет — окно остаётся с плотным тёмным фоном.
/// </summary>
internal static class WindowChrome
{
    private static readonly bool IsWin11 = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    public static void ApplyDarkMica(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            Win32.SetDwm(hwnd, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, 1);
            if (!IsWin11)
            {
                window.Background = (Brush)Application.Current.Resources["WindowBg"];
                return;
            }

            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
            {
                target.BackgroundColor = Colors.Transparent;
            }

            var margins = new Win32.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            Win32.DwmExtendFrameIntoClientArea(hwnd, ref margins);
            Win32.SetDwm(hwnd, Win32.DWMWA_SYSTEMBACKDROP_TYPE, Win32.DWMSBT_MAINWINDOW);
            window.Background = (Brush)Application.Current.Resources["WindowBgGlass"];
        };
    }
}
