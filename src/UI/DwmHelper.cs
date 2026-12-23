using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace AstaPSLauncher.UI
{
    /// <summary>
    /// Enables true GPU hardware-accelerated frameless windows with native Windows 11 DWM rounded corners
    /// and drop shadow (avoiding WPF AllowsTransparency=True CPU software blitting lag!).
    /// </summary>
    public static class DwmHelper
    {
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_DONOTROUND = 1;
        private const int DWMWCP_ROUND = 2;
        private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
        private const int DEFAULT_BORDER_COLOR_BGR = 0x00523928;

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

        public static void ConfigureHardwareRoundedWindow(Window window, bool allowMinimize)
        {
            window.WindowStyle = WindowStyle.None;
            window.AllowsTransparency = false;
            window.ResizeMode = allowMinimize ? ResizeMode.CanMinimize : ResizeMode.NoResize;
            window.Background = UiTheme.BrushFromHex("#FF0D1424");

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.CornerRadius = new CornerRadius(0);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.UseAeroCaptionButtons = false;
            WindowChrome.SetWindowChrome(window, chrome);

            window.SourceInitialized += (s, e) =>
            {
                ApplyDwmCornerAndFrame(window, false);
            };
        }

        public static void ApplyDwmCornerAndFrame(Window window, bool isFullscreen)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;

                int cornerPref = isFullscreen ? DWMWCP_DONOTROUND : DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

                int borderColorBgr = isFullscreen ? DWMWA_COLOR_NONE : DEFAULT_BORDER_COLOR_BGR;
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColorBgr, sizeof(int));

                MARGINS margins = isFullscreen
                    ? new MARGINS { cxLeftWidth = 0, cxRightWidth = 0, cyTopHeight = 0, cyBottomHeight = 0 }
                    : new MARGINS { cxLeftWidth = 1, cxRightWidth = 1, cyTopHeight = 1, cyBottomHeight = 1 };
                DwmExtendFrameIntoClientArea(hwnd, ref margins);
            }
            catch
            {
            }
        }
    }
}
