using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using PomoCat.Core;

namespace PomoCat
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
            public Rectangle Rectangle => Rectangle.FromLTRB(Left, Top, Right, Bottom);
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant, Colors;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MONITORINFOEX
        {
            public int Size;
            public RECT Monitor, Work;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }
        private delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

        public const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
        public const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;

        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref POINT at, ref SIZE size, IntPtr source, ref POINT from, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
        [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, int usage, out IntPtr bits, IntPtr section, int offset);

        public static string Title(IntPtr hwnd)
        {
            var text = new StringBuilder(512);
            GetWindowText(hwnd, text, text.Capacity);
            return text.ToString();
        }

        /// The window as seen, without the invisible border Windows adds around it.
        public static Rectangle VisibleBounds(IntPtr hwnd) =>
            DwmGetWindowAttribute(hwnd, 9, out var r, Marshal.SizeOf(typeof(RECT))) == 0 ? r.Rectangle : Rectangle.Empty;

        /// A game or another exclusive full-screen program is in front.
        public static bool GameIsFullScreen => SHQueryUserNotificationState(out var state) == 0 && state == 3;

        /// Puts a window above other always-on-top windows, without taking the keyboard.
        public static void Raise(IntPtr hwnd) => SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10);

        public static List<Display> Displays()
        {
            var all = new List<Display>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, dc, rect, data) =>
            {
                var info = new MONITORINFOEX { Size = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                if (!GetMonitorInfo(monitor, ref info)) return true;
                double scale = 1;
                if (GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0) scale = dpi / 96.0;
                all.Add(new Display(info.Device, (info.Flags & 1) != 0, info.Monitor.Rectangle, info.Work.Rectangle, scale));
                return true;
            }, IntPtr.Zero);
            return all;
        }
    }

    internal sealed class Display
    {
        public string Id { get; }
        public bool IsMain { get; }
        public Rectangle Bounds { get; }
        /// The part the taskbar doesn't cover.
        public Rectangle Work { get; }
        /// 1 at 100% display scaling, 1.5 at 150%.
        public double Scale { get; }

        public Display(string id, bool isMain, Rectangle bounds, Rectangle work, double scale) { Id = id; IsMain = isMain; Bounds = bounds; Work = work; Scale = scale; }

        /// Whole screen pixels per interface pixel.
        public int UiScale => Math.Max(1, (int)Math.Floor(Scale + 0.5));
        /// Where the cat may go, with y pointing up.
        public Area CatArea => new Area(Work.Left, -Work.Bottom, Work.Width, Work.Height);
        public string Name => "DISPLAY " + Id.Substring(Id.LastIndexOf('Y') + 1) + (IsMain ? " (MAIN)" : "");

        public static Display Containing(Point p)
        {
            var all = Native.Displays();
            return all.Find(d => d.Bounds.Contains(p)) ?? all.Find(d => d.IsMain) ?? all[0];
        }
    }
}
