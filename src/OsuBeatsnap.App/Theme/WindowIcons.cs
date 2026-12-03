using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OsuBeatsnap.Core.Logging;

namespace OsuBeatsnap.App.Theme
{
    /// <summary>
    /// Gives a borderless window its taskbar / Alt+Tab icon. WinForms' Icon property is not reliably picked up for a window without
    /// a caption, so the icons are loaded from the exe's own icon resource (the one Explorer shows) at the sizes Windows asks for
    /// and handed to the window with WM_SETICON.
    /// </summary>
    internal static class WindowIcons
    {
        private const int WM_SETICON = 0x0080;
        private const int ICON_SMALL = 0;
        private const int ICON_BIG = 1;
        private const int ICON_SMALL2 = 2;
        private const int IMAGE_ICON = 1;
        private const int LR_DEFAULTCOLOR = 0;
        private const int SM_CXICON = 11, SM_CYICON = 12, SM_CXSMICON = 49, SM_CYSMICON = 50;
        private const int GCLP_HICON = -14, GCLP_HICONSM = -34;
        private static readonly IntPtr AppIconId = (IntPtr)32512; // the exe's icon group (ApplicationIcon)

        private static IntPtr _big, _small;

        /// <summary>Sets the window's small and big icons from the exe; returns false (and logs) when that was not possible.</summary>
        public static bool Apply(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                IntPtr module = GetModuleHandle(null);
                if (_big == IntPtr.Zero)
                    _big = LoadImage(module, AppIconId, IMAGE_ICON, GetSystemMetrics(SM_CXICON), GetSystemMetrics(SM_CYICON), LR_DEFAULTCOLOR);
                if (_small == IntPtr.Zero)
                    _small = LoadImage(module, AppIconId, IMAGE_ICON, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_DEFAULTCOLOR);
                if (_big == IntPtr.Zero || _small == IntPtr.Zero)
                {
                    AppLog.Warn("window icon: the exe's icon resource could not be loaded (error " + Marshal.GetLastWin32Error() + ")");
                    return false;
                }
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, _big);
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, _small);
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL2, _small);
                // the window class icon too: the taskbar falls back to it for windows without a caption
                if (IntPtr.Size == 8)
                {
                    SetClassLongPtr64(hwnd, GCLP_HICON, _big);
                    SetClassLongPtr64(hwnd, GCLP_HICONSM, _small);
                }
                return true;
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException || ex is DllNotFoundException)
            {
                return false; // not Windows (sandbox / Mono)
            }
        }

        /// <summary>The big icon the window currently reports (WM_GETICON), for the self-test.</summary>
        public static IntPtr CurrentBigIcon(IntPtr hwnd) => SendMessage(hwnd, 0x007F /* WM_GETICON */, (IntPtr)ICON_BIG, IntPtr.Zero);

        public static IntPtr LoadedBigIcon => _big;

        /// <summary>The exe's icon as a managed Icon (for Form.Icon), or null.</summary>
        public static Icon? FromExe()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is NotSupportedException || ex is System.ComponentModel.Win32Exception)
            {
                AppLog.Warn("window icon: could not read the exe's icon", ex);
                return null;
            }
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadImage(IntPtr hInst, IntPtr name, int type, int cx, int cy, int fuLoad);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW")]
        private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int index, IntPtr value);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string? moduleName);
    }
}
