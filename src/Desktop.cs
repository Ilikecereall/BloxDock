using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace BloxDock
{
    // All rectangles passed to Win32 are in device pixels.
    [StructLayout(LayoutKind.Sequential)]
    public struct Bounds
    {
        public int Left, Top, Right, Bottom;
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }

        public Bounds(int x, int y, int width, int height)
        {
            Left = x; Top = y; Right = x + width; Bottom = y + height;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Placement
    {
        public int Length, Flags, Show, MinX, MinY, MaxX, MaxY;
        public Bounds Normal;
    }

    internal static class Desktop
    {
        internal const int Style = -16, ExStyle = -20, Owner = -8;
        internal const int NoActivate = 0x10, NoOwnerOrder = 0x200, FrameChanged = 0x20;
        internal const int NoMove = 2, NoSize = 1, NoZOrder = 4;
        internal const int NoSendChanging = 0x400;
        internal static readonly IntPtr Topmost = new IntPtr(-1), NonTopmost = new IntPtr(-2);

        private delegate bool WindowVisitor(IntPtr hwnd, IntPtr data);
        [DllImport("user32")] private static extern bool EnumWindows(WindowVisitor visit, IntPtr data);
        [DllImport("user32")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int capacity);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32")] internal static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32")] internal static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
        [DllImport("user32")] internal static extern bool ShowWindow(IntPtr hwnd, int show);
        [DllImport("user32")] internal static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32", SetLastError = true)] internal static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32", SetLastError = true)] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
        [DllImport("user32")] internal static extern int GetSystemMetrics(int index);
        [DllImport("user32")] private static extern IntPtr MonitorFromRect(ref Bounds rect, int flags);
        [DllImport("user32")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public Bounds Monitor, Work;
            public int Flags;
        }

        internal static Bounds PreviewPosition(int width, int height)
        {
            int right = GetSystemMetrics(76) + GetSystemMetrics(78);
            var edge = new Bounds(right - 1, GetSystemMetrics(77), 1, GetSystemMetrics(79));
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (GetMonitorInfo(MonitorFromRect(ref edge, 2), ref info))
                return new Bounds(info.Monitor.Right - 1, info.Monitor.Bottom - 1, width, height);
            return new Bounds(right - 1, edge.Bottom - 1, width, height);
        }
        [DllImport("user32")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32")] internal static extern IntPtr GetForegroundWindow();

        internal static Rect FitToMonitor(Rect bounds, System.Windows.Media.Matrix scale)
        {
            int x = (int)Math.Round(bounds.X * scale.M11), y = (int)Math.Round(bounds.Y * scale.M22);
            var area = new Bounds(x, y, (int)Math.Round(bounds.Width * scale.M11), (int)Math.Round(bounds.Height * scale.M22));
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromRect(ref area, 2), ref info)) return SystemParameters.WorkArea;
            Rect work = new Rect(info.Work.Left / scale.M11, info.Work.Top / scale.M22,
                info.Work.Width / scale.M11, info.Work.Height / scale.M22);
            double width = Math.Min(bounds.Width, work.Width), height = Math.Min(bounds.Height, work.Height);
            return new Rect(Math.Max(work.Left, Math.Min(bounds.Left, work.Right - width)),
                Math.Max(work.Top, Math.Min(bounds.Top, work.Bottom - height)), width, height);
        }
        [DllImport("user32")] private static extern IntPtr GetWindow(IntPtr hwnd, int relation);
        internal static IntPtr WindowOwner(IntPtr hwnd) { return GetWindow(hwnd, 4); }
        [DllImport("user32", EntryPoint = "GetWindowLongW")] internal static extern int GetStyle(IntPtr hwnd, int index);
        [DllImport("user32", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern IntPtr SetLong64(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32", EntryPoint = "SetWindowLongW", SetLastError = true)] private static extern int SetLong32(IntPtr hwnd, int index, int value);
        [DllImport("kernel32")] private static extern void SetLastError(uint error);

        internal static void SetLong(IntPtr hwnd, int index, IntPtr value)
        {
            SetLastError(0);
            IntPtr old = IntPtr.Size == 8 ? SetLong64(hwnd, index, value) :
                new IntPtr(SetLong32(hwnd, index, value.ToInt32()));
            int error = Marshal.GetLastWin32Error();
            if (old == IntPtr.Zero && error != 0) throw new Win32Exception(error);
        }

        internal static List<IntPtr> Discover()
        {
            var processes = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName("RobloxPlayerBeta"))
                using (process) processes.Add(process.Id);
            var result = new List<IntPtr>();
            if (processes.Count == 0) return result;
            EnumWindows(delegate(IntPtr hwnd, IntPtr data)
            {
                int pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (!processes.Contains(pid) || !IsWindowVisible(hwnd) || WindowOwner(hwnd) != IntPtr.Zero
                    || (GetStyle(hwnd, ExStyle) & 0x80) != 0) return true;
                // A borderless player still has the game window class. Don't
                // admit unrelated captionless windows from the same process.
                if ((GetStyle(hwnd, Style) & 0x00C00000) == 0)
                {
                    var name = new StringBuilder(256);
                    GetClassName(hwnd, name, name.Capacity);
                    if (!String.Equals(name.ToString(), "WINDOWSCLIENT", StringComparison.OrdinalIgnoreCase)) return true;
                }
                result.Add(hwnd);
                return true;
            }, IntPtr.Zero);
            return result;
        }
    }

    internal sealed class GameWindow : IDisposable
    {
        public readonly IntPtr Handle;
        private readonly int pid, style, exStyle;
        private Placement original;
        private Bounds? lastBounds;
        private bool? pinned;
        private readonly WindowSnapshot snapshot;
        private string recoveryKey;
        internal int ProcessId { get { return pid; } }
        private readonly string fallback;
        private string manualName, caption, lastTitle;
        internal bool Disconnected { get; private set; }
        internal bool SkipIdle;
        internal int IdleMinutes;
        internal bool IdleClick;
        public string Label { get { return manualName ?? caption ?? fallback; } set { manualName = value; } }
        internal string Elapsed
        {
            get
            {
                var time = DateTime.UtcNow - new DateTime(snapshot.StartTime, DateTimeKind.Utc);
                if (time < TimeSpan.Zero) time = TimeSpan.Zero;
                return String.Format("{0:00}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds);
            }
        }

        internal bool RefreshCaption()
        {
            var text = new StringBuilder(256);
            if (Desktop.GetWindowText(Handle, text, text.Capacity) == 0) return false;
            string title = text.ToString().Trim();
            if (title == lastTitle) return false;
            lastTitle = title;
            string previous = Label;
            Disconnected = System.Text.RegularExpressions.Regex.IsMatch(title,
                @"^(Roblox\s*[-:|]\s*)?(Disconnected|Connection lost|Lost connection)(\b|$)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!Disconnected)
            {
                title = System.Text.RegularExpressions.Regex.Replace(title,
                    @"^Roblox\s+[-|:]\s*|\s+[-|:]\s*Roblox$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                caption = String.IsNullOrWhiteSpace(title) || title.Equals("Roblox", StringComparison.OrdinalIgnoreCase)
                    ? null : title;
            }
            return Label != previous;
        }
        private GamePreview preview;
        internal void ConfigurePreview(bool enabled, int fps)
        {
            if (preview == null && enabled) preview = new GamePreview(Handle);
            if (preview != null) preview.Configure(enabled, fps);
        }
        internal System.Windows.Media.Brush Preview
        {
            get
            {
                if (preview == null) preview = new GamePreview(Handle);
                return preview.Brush;
            }
        }

        public GameWindow(IntPtr hwnd, IntPtr manager, string label)
        {
            Handle = hwnd;
            fallback = label;
            RefreshCaption();
            Desktop.GetWindowThreadProcessId(hwnd, out pid);
            style = Desktop.GetStyle(hwnd, Desktop.Style);
            exStyle = Desktop.GetStyle(hwnd, Desktop.ExStyle);
            original.Length = Marshal.SizeOf(typeof(Placement));
            if (!Desktop.GetWindowPlacement(hwnd, ref original))
                throw new InvalidOperationException("Could not save window position.");
            using (var process = Process.GetProcessById(pid))
                snapshot = new WindowSnapshot { Handle = hwnd.ToInt64(), Pid = pid,
                    StartTime = process.StartTime.ToUniversalTime().Ticks, Placement = original, Style = style, ExStyle = exStyle };
            recoveryKey = Recovery.Save(snapshot);
            // Discovery only accepts unowned top-level windows. Ownership keeps the
            // real input surface above the manager without making it a child HWND.
            try
            {
                if (Desktop.IsIconic(hwnd) || Desktop.IsZoomed(hwnd))
                {
                    var restored = original;
                    restored.Show = 4; // SW_SHOWNOACTIVATE, normal placement
                    restored.Flags = 0;
                    if (!Desktop.SetWindowPlacement(hwnd, ref restored))
                        throw new InvalidOperationException("Could not restore the player window.");
                }
                Desktop.SetLong(hwnd, Desktop.Owner, manager);
                // Restoring a window clears WS_MINIMIZE/WS_MAXIMIZE. Editing the
                // pre-restore style would silently put it back in that state.
                int restoredStyle = Desktop.GetStyle(hwnd, Desktop.Style);
                Desktop.SetLong(hwnd, Desktop.Style, new IntPtr(restoredStyle & ~0x00CF0000));
            }
            catch { Dispose(); throw; }
        }

        public bool Exists
        {
            get
            {
                int current;
                return Desktop.GetWindowThreadProcessId(Handle, out current) != 0 && current == pid;
            }
        }

        public void Position(Bounds bounds, bool onTop, bool verify)
        {
            if (bounds.Width < 1 || bounds.Height < 1) return;
            if (lastBounds.HasValue && lastBounds.Value.Equals(bounds) && pinned == onTop)
            {
                if (!verify) return;
                Bounds actual;
                if (!Desktop.IsIconic(Handle) && !Desktop.IsZoomed(Handle)
                    && Desktop.GetWindowRect(Handle, out actual) && actual.Equals(bounds)) return;
            }
            if (Desktop.IsIconic(Handle) || Desktop.IsZoomed(Handle)) Desktop.ShowWindow(Handle, 9);
            // The player's normal resize handler enforces a desktop-sized minimum.
            // Apply the already measured tile directly; WM_SIZE is still delivered.
            int flags = Desktop.NoActivate | Desktop.NoOwnerOrder | Desktop.NoSendChanging;
            if (!lastBounds.HasValue) flags |= Desktop.FrameChanged;
            if (pinned == onTop) flags |= Desktop.NoZOrder;
            if (Desktop.SetWindowPos(Handle, onTop ? Desktop.Topmost : Desktop.NonTopmost,
                bounds.Left, bounds.Top, bounds.Width, bounds.Height, flags))
            {
                lastBounds = bounds;
                pinned = onTop;
            }
        }

        public void Dispose()
        {
            if (preview != null) { preview.Dispose(); preview = null; }
            if (recoveryKey == null) return;
            Recovery.Restore(snapshot, recoveryKey);
            recoveryKey = null;
        }
    }
}
