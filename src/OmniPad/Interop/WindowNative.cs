using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace OmniPad.Interop;

public static partial class WindowNative
{
    private const int SW_RESTORE = 9;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int nCmdShow);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hWnd);

    public static void BringToForeground(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != nint.Zero)
        {
            if (IsIconic(hwnd))
                ShowWindow(hwnd, SW_RESTORE);
            SetForegroundWindow(hwnd);
        }

        window.Activate();
        bool wasTopmost = window.Topmost;
        if (!wasTopmost)
        {
            window.Topmost = true;
            window.Topmost = false;
        }
    }
}
