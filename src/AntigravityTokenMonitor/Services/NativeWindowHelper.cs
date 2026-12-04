using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AntigravityTokenMonitor.Services;

public static class NativeWindowHelper
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUNDSMALL = 3;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex)
        => IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        => IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));

    public static void ApplyToolWindowStyle(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle |= WS_EX_TOOLWINDOW;
        exStyle &= ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
    }

    public static void ApplyDwmWindowStyling(Window window, bool isDark, uint borderColorRef)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            int darkVal = isDark ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));

            int cornerPref = DWMWCP_ROUNDSMALL;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

            int borderColor = unchecked((int)borderColorRef);
            _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions that do not support DWM attributes 33/34
        }
    }

    public static void BringToForeground(Window window)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
                _ = SetForegroundWindow(hwnd);
        }
        catch
        {
            // Ignore
        }
    }

    public static (double dpiX, double dpiY) GetDpiScale(Visual? visual)
    {
        if (visual is not null)
        {
            var dpi = VisualTreeHelper.GetDpi(visual);
            if (dpi.DpiScaleX > 0 && dpi.DpiScaleY > 0)
                return (dpi.DpiScaleX, dpi.DpiScaleY);
        }

        return (1.0, 1.0);
    }

    public static Rect GetMonitorWorkingAreaDips(Window window, double dipX, double dipY)
    {
        var (scaleX, scaleY) = GetDpiScale(window);
        var pt = new System.Drawing.Point(
            (int)Math.Round(dipX * scaleX),
            (int)Math.Round(dipY * scaleY));

        var screen = System.Windows.Forms.Screen.FromPoint(pt);
        var wa = screen.WorkingArea;
        return new Rect(wa.Left / scaleX, wa.Top / scaleY, wa.Width / scaleX, wa.Height / scaleY);
    }

    public static Rect GetPrimaryWorkingAreaDips(Window window)
    {
        var (scaleX, scaleY) = GetDpiScale(window);
        var wa = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea
                 ?? new System.Drawing.Rectangle(0, 0, 1920, 1040);
        return new Rect(wa.Left / scaleX, wa.Top / scaleY, wa.Width / scaleX, wa.Height / scaleY);
    }

    public static bool IsRectVisibleOnAnyScreen(Window window, double dipLeft, double dipTop, double dipWidth, double dipHeight)
    {
        var (scaleX, scaleY) = GetDpiScale(window);
        var target = new Rect(dipLeft, dipTop, Math.Max(20, dipWidth), Math.Max(20, dipHeight));

        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var wa = screen.WorkingArea;
            var screenRect = new Rect(wa.Left / scaleX, wa.Top / scaleY, wa.Width / scaleX, wa.Height / scaleY);
            if (screenRect.IntersectsWith(target))
            {
                var intersection = Rect.Intersect(screenRect, target);
                if (intersection.Width >= 24 && intersection.Height >= 16)
                    return true;
            }
        }

        return false;
    }
}
