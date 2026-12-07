using System.Runtime.InteropServices;
using Avalonia;

namespace KeyvalusStudio.App.Utils;

/// <summary>
/// The mouse as Windows sees it. Dragging a window by its title bar runs Windows' own move loop, which
/// sends the window no pointer events, so the dock guides (Window > Float) ask Windows directly where
/// the cursor is and whether the button is still down.
/// Windows only: elsewhere the button never reads as down, so a torn-off tab opens under the cursor
/// without carrying on the drag, and there is no dock guide (Window > Dock still docks).
/// </summary>
internal static class NativeMouse
{
    private const int VkLButton = 0x01;
    private const int VkRButton = 0x02;
    private const int SmSwapButton = 23;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    /// <summary>The primary button (left, unless the buttons are swapped) is held down.</summary>
    public static bool IsPrimaryButtonDown =>
        OperatingSystem.IsWindows() &&
        (GetAsyncKeyState(GetSystemMetrics(SmSwapButton) != 0 ? VkRButton : VkLButton) & 0x8000) != 0;

    /// <summary>The cursor, in screen pixels (Windows; read only while <see cref="IsPrimaryButtonDown"/>).</summary>
    public static PixelPoint CursorPosition => OperatingSystem.IsWindows() && GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : default;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    private const int WmNcLButtonDown = 0xA1;
    private const int HtCaption = 2;

    /// <summary>
    /// Hands the drag in progress to Windows as a drag of <paramref name="hwnd"/>'s title bar, as if the
    /// user had pressed there: the window then follows the mouse until the button is released. A tab torn
    /// off the tab strip keeps moving this way, in its new window, without a second press.
    /// </summary>
    public static void BeginTitleBarDrag(IntPtr hwnd)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        ReleaseCapture();
        SendMessage(hwnd, WmNcLButtonDown, HtCaption, IntPtr.Zero);
    }
}
