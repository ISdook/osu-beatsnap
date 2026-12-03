using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using OsuBeatsnap.Core.Hotkeys;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Platform.Windows.Hotkeys
{
    /// <summary>
    /// WH_KEYBOARD_LL hook. Modifier keys are read with GetAsyncKeyState and handed to <see cref="HotkeyMatcher"/> next to the
    /// untouched virtual-key code (the original ORed CapsLock into the key). The callback only decodes and posts to the UI thread;
    /// keys are always passed on, so a matched combination can never leave a modifier stuck.
    /// </summary>
    public sealed class LowLevelKeyboardHookManager : IGlobalHotkeyManager
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode, scanCode, flags, time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);

        private readonly SynchronizationContext _context;
        private readonly LowLevelKeyboardProc _proc; // kept in a field: the GC must not collect the delegate while the hook is installed
        private IntPtr _hook = IntPtr.Zero;
        private volatile HotkeyBindings _bindings = new HotkeyBindings();

        public LowLevelKeyboardHookManager(SynchronizationContext? context = null)
        {
            _context = context ?? SynchronizationContext.Current ?? new SynchronizationContext();
            _proc = HookCallback;
        }

        public event Action<HotkeyAction>? HotkeyPressed;

        public void SetBindings(HotkeyBindings bindings) => _bindings = bindings ?? new HotkeyBindings();

        public bool Enabled
        {
            get => _hook != IntPtr.Zero;
            set
            {
                if (value == Enabled) return;
                if (value)
                {
                    using (Process process = Process.GetCurrentProcess())
                    using (ProcessModule module = process.MainModule!)
                        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(module.ModuleName), 0);
                    // failing to hook (policy / AV) only disables the hotkeys; the buttons keep working
                }
                else
                {
                    UnhookWindowsHookEx(_hook);
                    _hook = IntPtr.Zero;
                }
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                try
                {
                    var data = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT))!;
                    bool ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                    bool shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
                    bool alt = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                    HotkeyAction? action = HotkeyMatcher.Match((int)data.vkCode, ctrl, shift, alt, _bindings);
                    if (action.HasValue)
                    {
                        HotkeyAction a = action.Value;
                        _context.Post(_ => HotkeyPressed?.Invoke(a), null);
                    }
                }
                catch (Exception)
                {
                    // never let an exception escape into the OS hook chain
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose() => Enabled = false;
    }
}
