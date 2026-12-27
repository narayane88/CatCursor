using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CatCursor.Utilities;

public static class Win32Interop
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int HTTRANSPARENT = -1;
    private const int MA_NOACTIVATE = 3;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public static void MakeClickThroughOverlay(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int extendedStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

        if (HwndSource.FromHwnd(hwnd) is { } source)
        {
            source.AddHook(ClickThroughWndProc);
        }
    }

    private static IntPtr ClickThroughWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_NCHITTEST)
        {
            handled = true;
            return new IntPtr(HTTRANSPARENT);
        }
        if (msg == WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Returns the global mouse position in WPF device-independent pixels relative to the overlay window,
    /// accurately across any screen resolution, Windows DPI scale (100%-250%), and multi-monitor layout.
    /// </summary>
    public static System.Windows.Point GetCursorPositionInWindow(Window overlayWindow)
    {
        if (!GetCursorPos(out var pt))
        {
            return new System.Windows.Point(0, 0);
        }

        var hwnd = new WindowInteropHelper(overlayWindow).Handle;
        if (hwnd != IntPtr.Zero && ScreenToClient(hwnd, ref pt))
        {
            var dpi = VisualTreeHelper.GetDpi(overlayWindow);
            double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            return new System.Windows.Point(pt.X / scaleX, pt.Y / scaleY);
        }

        var source = PresentationSource.FromVisual(overlayWindow);
        if (source?.CompositionTarget != null)
        {
            Matrix transform = source.CompositionTarget.TransformFromDevice;
            var dipScreenPoint = transform.Transform(new System.Windows.Point(pt.X, pt.Y));
            return new System.Windows.Point(
                dipScreenPoint.X - overlayWindow.Left,
                dipScreenPoint.Y - overlayWindow.Top);
        }

        return new System.Windows.Point(pt.X - overlayWindow.Left, pt.Y - overlayWindow.Top);
    }

    public static bool IsLeftMouseDown() => (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;

    public static bool IsRightMouseDown() => (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
}
