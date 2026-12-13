using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BloxDock
{
    internal sealed class AntiAfk
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput { public uint Size, Time; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] public KeyboardInput Keyboard;
            [FieldOffset(0)] public MouseInput Mouse;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public uint Type; public InputData Data; }
        [StructLayout(LayoutKind.Sequential)]
        private struct ClientRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenPoint { public int X, Y; }

        [DllImport("user32")] private static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32")] private static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
        [DllImport("user32")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool value);
        [DllImport("user32")] private static extern bool GetClientRect(IntPtr hwnd, out ClientRect rect);
        [DllImport("user32")] private static extern bool ClientToScreen(IntPtr hwnd, ref ScreenPoint point);
        [DllImport("user32")] private static extern bool GetCursorPos(out ScreenPoint point);
        [DllImport("user32")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32")] private static extern IntPtr WindowFromPoint(ScreenPoint point);
        [DllImport("user32")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        private const uint InputMouse = 0, InputKeyboard = 1;
        private const uint LeftDown = 0x0002, LeftUp = 0x0004;
        private const ushort SpaceKey = 0x20;
        private const uint Root = 2;
        private const long RetrySeconds = 30;

        private readonly Dictionary<GameWindow, long> due = new Dictionary<GameWindow, long>();
        private uint? lastOwnInput;
        private int minutes;
        internal string Status { get; private set; }

        internal void Reset()
        {
            due.Clear(); lastOwnInput = null; Status = null;
        }

        internal void Reschedule(GameWindow game)
        {
            due.Remove(game);
            Status = null;
        }

        private static bool LastInputTime(out uint time)
        {
            var info = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            bool available = GetLastInputInfo(ref info);
            time = info.Time; return available;
        }

        private static bool KeyHeld()
        {
            for (int key = 1; key < 255; key++)
                if (GetAsyncKeyState(key) < 0) return true;
            return false;
        }

        private static bool FocusWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (GetForegroundWindow() == hwnd) return true;
            Desktop.SetForegroundWindow(hwnd);
            if (GetForegroundWindow() == hwnd) return true;
            // Windows can refuse a background process's foreground request. Share
            // the foreground thread's input queue for just long enough to retry.
            IntPtr front = GetForegroundWindow();
            if (front == IntPtr.Zero) return false;
            int ignored;
            uint source = GetWindowThreadProcessId(front, out ignored);
            uint mine = GetCurrentThreadId();
            bool attached = source != 0 && source != mine && AttachThreadInput(mine, source, true);
            try
            {
                if (attached) Desktop.SetForegroundWindow(hwnd);
                return GetForegroundWindow() == hwnd;
            }
            finally
            {
                if (attached) AttachThreadInput(mine, source, false);
            }
        }

        private static uint SendSpace()
        {
            var press = new Input { Type = InputKeyboard };
            press.Data.Keyboard = new KeyboardInput { Key = SpaceKey };
            var release = press;
            release.Data.Keyboard.Flags = 2;
            return SendInput(2, new[] { press, release }, Marshal.SizeOf(typeof(Input)));
        }

        private static uint SendClick()
        {
            var down = new Input { Type = InputMouse };
            down.Data.Mouse.Flags = LeftDown;
            var up = down;
            up.Data.Mouse.Flags = LeftUp;
            return SendInput(2, new[] { down, up }, Marshal.SizeOf(typeof(Input)));
        }

        private static IntPtr RootWindow(ScreenPoint point)
        {
            IntPtr window = WindowFromPoint(point);
            return window == IntPtr.Zero ? window : GetAncestor(window, Root);
        }

        private static bool CursorAt(ScreenPoint point)
        {
            ScreenPoint current;
            return GetCursorPos(out current) && current.X == point.X && current.Y == point.Y;
        }

        private uint SendClick(GameWindow game, uint input)
        {
            IntPtr target = game.Handle;
            // Clicking a parked window is impossible: Windows delivers mouse input
            // to the window under the real cursor. Only click a game whose client
            // area is actually on screen and is the top window at that point.
            ClientRect area;
            ScreenPoint point, original;
            if (!GetClientRect(target, out area) || area.Right <= area.Left || area.Bottom <= area.Top) return 0;
            point = new ScreenPoint { X = (area.Left + area.Right) / 2, Y = (area.Top + area.Bottom) / 2 };
            if (!ClientToScreen(target, ref point) || RootWindow(point) != target || !GetCursorPos(out original)) return 0;
            uint latest;
            if (!IsWindowEnabled(target) || !LastInputTime(out latest) || latest != input ||
                !SetCursorPos(point.X, point.Y)) return 0;
            try
            {
                // Leave the Windows pointer visible on the game before clicking.
                // A user taking the mouse back must cancel the pending click.
                System.Threading.Thread.Sleep(150);
                if (!game.Exists || !IsWindowEnabled(target) || GetForegroundWindow() != target ||
                    KeyHeld() || !LastInputTime(out latest) || latest != input ||
                    !CursorAt(point) || RootWindow(point) != target) return 0;
                uint sent = SendClick();
                if (sent == 2)
                {
                    if (LastInputTime(out latest)) lastOwnInput = latest;
                    // Keep the playable pane in place until the click is consumed.
                    System.Threading.Thread.Sleep(150);
                }
                return sent;
            }
            finally
            {
                if (GetForegroundWindow() == target && CursorAt(point) && !KeyHeld())
                    SetCursorPos(original.X, original.Y);
            }
        }

        internal void Tick(IntPtr manager, List<GameWindow> games, int interval, bool click, Func<GameWindow, Action> prepareClick)
        {
            if (interval != minutes) { Reset(); minutes = interval; }
            long now = Stopwatch.GetTimestamp();
            long retry = RetrySeconds * Stopwatch.Frequency;
            GameWindow target = null;
            long earliest = 0;
            foreach (var game in games)
            {
                if (game.SkipIdle || game.Disconnected) { due.Remove(game); continue; }
                int delay = game.IdleMinutes > 0 ? game.IdleMinutes : interval;
                if (!due.ContainsKey(game)) due.Add(game, now + delay * 60L * Stopwatch.Frequency);
                else if (due[game] <= now)
                {
                    if (game.Exists && !Desktop.IsIconic(game.Handle))
                    {
                        // Service the session that has waited longest. Taking the
                        // first due game in list order can starve later sessions
                        // when several are overdue at the same time.
                        if (target == null || due[game] < earliest) { target = game; earliest = due[game]; }
                    }
                    // A minimized game cannot be focused. Retry it later instead of
                    // letting it block every other due session.
                    else due[game] = now + retry;
                }
            }
            if (target == null) return;
            if (target.IdleMinutes > 0) { interval = target.IdleMinutes; click = target.IdleClick; }
            long period = interval * 60L * Stopwatch.Frequency;

            IntPtr previous = GetForegroundWindow();
            uint input;
            if (!IsWindowEnabled(manager) || !LastInputTime(out input) ||
                (previous != manager && !games.Exists(delegate(GameWindow g) { return g.Handle == previous; })) ||
                (input != lastOwnInput && unchecked((uint)Environment.TickCount - input) < 60000))
            {
                Status = "waiting for an idle dock";
                return;
            }
            if (KeyHeld()) { Status = "waiting for input to stop"; return; }
            if (!target.Exists) { due.Remove(target); return; }
            if (Desktop.IsIconic(target.Handle)) { due[target] = now + retry; return; }

            Action restore = null;
            try
            {
                if (click && prepareClick != null)
                {
                    restore = prepareClick(target);
                    if (restore == null)
                    {
                        due[target] = now + retry;
                        Status = "click needs a playable view";
                        return;
                    }
                }
                if (previous != target.Handle && !FocusWindow(target.Handle))
                {
                    due[target] = now + retry;
                    Status = "Windows declined focus";
                    return;
                }
                uint latest;
                if (!LastInputTime(out latest) || latest != input || KeyHeld())
                {
                    Status = "waiting for input to stop";
                    return;
                }
                if (!target.Exists)
                {
                    due.Remove(target);
                    return;
                }
                if (GetForegroundWindow() != target.Handle)
                {
                    due[target] = now + retry;
                    Status = "Windows declined focus";
                    return;
                }
                uint sent = click ? SendClick(target, input) : SendSpace();
                if (!click && sent == 2 && LastInputTime(out latest)) lastOwnInput = latest;
                due[target] = now + (sent == 2 ? period : retry);
                Status = sent == 2 ? (click ? "Click sent to " : "Space sent to ") + target.Label :
                    (click ? "Click skipped for " + target.Label : "Windows declined input");
            }
            finally
            {
                if (restore != null) restore();
                if (previous != IntPtr.Zero && previous != target.Handle && GetForegroundWindow() == target.Handle)
                {
                    // Click mode already waited before restoring the pane.
                    if (!click) System.Threading.Thread.Sleep(150);
                    if (GetForegroundWindow() == target.Handle) FocusWindow(previous);
                }
            }
        }
    }
}
