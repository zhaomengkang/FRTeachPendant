using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FRTeachPendant
{
    /// <summary>
    /// Blocks mouse wheel input over registered browser controls.
    ///
    /// IE frames run in a separate iexplore.exe process, so subclassing their
    /// child windows from this process cannot replace their WndProc. WebView2
    /// also dispatches wheel input inside its own browser process. A low-level
    /// mouse hook is the only control-level mechanism that reliably suppresses
    /// WM_MOUSEWHEEL before it reaches either browser, without touching the
    /// registry. It only swallows wheel messages whose cursor position lies
    /// inside a registered control's client rectangle.
    /// </summary>
    internal static class WheelInputGuard
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_MOUSEWHEEL = 0x020A;
        private const int WM_MOUSEHWHEEL = 0x020E;

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(
            int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(
            IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

        private static readonly object sync = new object();
        private static readonly HashSet<Control> targets = new HashSet<Control>();
        private static volatile Control[] snapshot = new Control[0];
        private static LowLevelMouseProc hookProc;
        private static IntPtr hookHandle = IntPtr.Zero;

        public static void Install()
        {
            lock (sync)
            {
                if (hookHandle != IntPtr.Zero)
                    return;
                try
                {
                    hookProc = OnMouse;
                    hookHandle = SetWindowsHookEx(
                        WH_MOUSE_LL, hookProc, GetModuleHandle(null), 0);
                    if (hookHandle == IntPtr.Zero)
                        DiagnosticLog.Warn("Failed to install mouse wheel guard hook");
                    else
                        DiagnosticLog.Info("Installed mouse wheel guard hook");
                }
                catch (Exception ex)
                {
                    DiagnosticLog.Warn(ex, "Failed to install mouse wheel guard hook");
                }
            }
        }

        public static void Uninstall()
        {
            lock (sync)
            {
                if (hookHandle == IntPtr.Zero)
                    return;
                try { UnhookWindowsHookEx(hookHandle); }
                catch { }
                hookHandle = IntPtr.Zero;
                hookProc = null;
            }
        }

        public static void Register(Control control)
        {
            if (control == null)
                return;
            lock (sync)
            {
                if (targets.Add(control))
                    snapshot = new List<Control>(targets).ToArray();
            }
        }

        public static void Unregister(Control control)
        {
            if (control == null)
                return;
            lock (sync)
            {
                if (targets.Remove(control))
                    snapshot = new List<Control>(targets).ToArray();
            }
        }

        private static IntPtr OnMouse(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_MOUSEWHEEL || msg == WM_MOUSEHWHEEL)
                {
                    try
                    {
                        MSLLHOOKSTRUCT info =
                            (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                        Control[] controls = snapshot;
                        for (int i = 0; i < controls.Length; i++)
                        {
                            Control c = controls[i];
                            if (c == null || c.IsDisposed)
                                continue;
                            IntPtr hWnd = c.Handle;
                            if (hWnd == IntPtr.Zero || !IsWindow(hWnd))
                                continue;
                            RECT rect;
                            if (!GetClientRect(hWnd, out rect))
                                continue;
                            POINT origin = new POINT(0, 0);
                            if (!ClientToScreen(hWnd, ref origin))
                                continue;
                            if (info.pt.X >= origin.X &&
                                info.pt.X < origin.X + rect.Right &&
                                info.pt.Y >= origin.Y &&
                                info.pt.Y < origin.Y + rect.Bottom)
                            {
                                return new IntPtr(1);
                            }
                        }
                    }
                    catch { }
                }
            }
            return CallNextHookEx(hookHandle, nCode, wParam, lParam);
        }
    }
}
