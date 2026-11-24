using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Mars.ExternalAppAgent
{
    internal static class NativeMethods
    {
        internal const int SwMaximize = 3;
        internal static readonly IntPtr HwndTopmost = new IntPtr(-1);
        private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new IntPtr(-4);
        internal const uint SwpNoSize = 0x0001;
        internal const uint SwpNoMove = 0x0002;
        internal const uint MouseEventfLeftDown = 0x0002;
        internal const uint MouseEventfLeftUp = 0x0004;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        internal static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool AllowSetForegroundWindow(uint dwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int x,
            int y,
            int cx,
            int cy,
            uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        internal static IntPtr FindTopLevelWindow(int processId)
        {
            return FindTopLevelWindow(processId, titleMatches: null);
        }

        /// <summary>
        /// Finds a visible top-level window for the process. When <paramref name="titleMatches"/>
        /// is provided, returns the first window whose title satisfies the predicate
        /// (needed for WINWORD, which can own multiple document windows).
        /// </summary>
        internal static IntPtr FindTopLevelWindow(int processId, Func<string, bool> titleMatches)
        {
            var targetProcessId = unchecked((uint)processId);
            var result = IntPtr.Zero;
            EnumWindows((windowHandle, _) =>
            {
                GetWindowThreadProcessId(windowHandle, out var windowProcessId);
                if (windowProcessId != targetProcessId || !IsWindowVisible(windowHandle))
                {
                    return true;
                }

                if (titleMatches != null && !titleMatches(GetWindowTitle(windowHandle)))
                {
                    return true;
                }

                result = windowHandle;
                return false;
            }, IntPtr.Zero);

            return result;
        }

        internal static string GetWindowTitle(IntPtr windowHandle)
        {
            var text = new System.Text.StringBuilder(512);
            GetWindowText(windowHandle, text, text.Capacity);
            return text.ToString();
        }

        internal static IntPtr EnablePerMonitorDpiAwareness()
        {
            try
            {
                return SetThreadDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2);
            }
            catch (EntryPointNotFoundException)
            {
                return IntPtr.Zero;
            }
        }

        internal static void RestoreDpiAwareness(IntPtr previousContext)
        {
            if (previousContext != IntPtr.Zero)
            {
                SetThreadDpiAwarenessContext(previousContext);
            }
        }

        internal static Rectangle GetVirtualScreenBounds()
        {
            const int SmXVirtualScreen = 76;
            const int SmYVirtualScreen = 77;
            const int SmCxVirtualScreen = 78;
            const int SmCyVirtualScreen = 79;

            return new Rectangle(
                GetSystemMetrics(SmXVirtualScreen),
                GetSystemMetrics(SmYVirtualScreen),
                GetSystemMetrics(SmCxVirtualScreen),
                GetSystemMetrics(SmCyVirtualScreen));
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    }
}
