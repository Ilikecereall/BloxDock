using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml.Serialization;

namespace BloxDock
{
    public sealed class WindowSnapshot
    {
        public long Handle, StartTime;
        public int Pid, Style, ExStyle;
        public Placement Placement;
    }

    internal static class Recovery
    {
        internal const string MutexName = "Local\\BloxDock.WindowManager";
        private static readonly string Folder = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "BloxDock", "recovery",
            Process.GetCurrentProcess().SessionId.ToString());
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(WindowSnapshot));

        [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetProp(IntPtr hwnd, string key, IntPtr value);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr hwnd, string key);
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern IntPtr RemoveProp(IntPtr hwnd, string key);

        internal static string Save(WindowSnapshot snapshot)
        {
            Directory.CreateDirectory(Folder);
            string key = "BloxDock-" + Guid.NewGuid().ToString("N");
            string path = Path.Combine(Folder, key + ".xml");
            using (var stream = File.Create(path + ".tmp"))
            {
                Serializer.Serialize(stream, snapshot);
                stream.Flush(true);
            }
            File.Move(path + ".tmp", path);
            // A window property disappears when that HWND is destroyed. Even a
            // replacement window in the same Roblox process won't inherit it.
            if (!SetProp(new IntPtr(snapshot.Handle), key, new IntPtr(1)))
            {
                var error = new Win32Exception(Marshal.GetLastWin32Error());
                File.Delete(path);
                throw error;
            }
            return key;
        }

        internal static void Restore(WindowSnapshot snapshot, string key)
        {
            var hwnd = new IntPtr(snapshot.Handle);
            int pid;
            if (Desktop.GetWindowThreadProcessId(hwnd, out pid) != 0 && pid == snapshot.Pid
                && GetProp(hwnd, key) == new IntPtr(1))
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (p.StartTime.ToUniversalTime().Ticks != snapshot.StartTime ||
                        !p.ProcessName.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Window identity changed during recovery.");
                }
                // Windows can clear ownership itself when the manager dies.
                if (Desktop.WindowOwner(hwnd) != IntPtr.Zero)
                    Desktop.SetLong(hwnd, Desktop.Owner, IntPtr.Zero);
                const int stateBits = 0x21000000;
                Desktop.SetLong(hwnd, Desktop.Style, new IntPtr((snapshot.Style & ~stateBits)
                    | (Desktop.GetStyle(hwnd, Desktop.Style) & stateBits)));
                if (!Desktop.SetWindowPos(hwnd, (snapshot.ExStyle & 8) != 0 ? Desktop.Topmost : Desktop.NonTopmost,
                    0, 0, 0, 0, Desktop.FrameChanged | Desktop.NoMove | Desktop.NoSize | Desktop.NoActivate)
                    || !Desktop.SetWindowPlacement(hwnd, ref snapshot.Placement))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                RemoveProp(hwnd, key);
            }
            File.Delete(Path.Combine(Folder, key + ".xml"));
        }

        internal static void RestorePending()
        {
            if (!Directory.Exists(Folder)) return;
            Exception failure = null;
            foreach (var path in Directory.GetFiles(Folder, "BloxDock-*.xml"))
            {
                try
                {
                    WindowSnapshot entry;
                    using (var stream = File.OpenRead(path)) entry = (WindowSnapshot)Serializer.Deserialize(stream);
                    Restore(entry, Path.GetFileNameWithoutExtension(path));
                }
                catch (Exception error) { failure = error; }
            }
            if (failure != null) throw new InvalidOperationException("Could not restore all windows: " + failure.Message, failure);
        }

        internal static bool Acquire(Mutex mutex)
        {
            try { return mutex.WaitOne(0); }
            catch (AbandonedMutexException) { return true; }
        }

        internal static void StartWatcher()
        {
            using (var parent = Process.GetCurrentProcess())
            {
                string host = parent.MainModule.FileName;
                string args = "--watch " + parent.Id + " " + parent.StartTime.ToUniversalTime().Ticks;
                if (Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                    args = "\"" + typeof(Recovery).Assembly.Location + "\" " + args;
                using (Process.Start(new ProcessStartInfo(host, args) { UseShellExecute = false, CreateNoWindow = true })) { }
            }
        }

        internal static void Watch(string[] args)
        {
            int pid;
            long started;
            if (args.Length != 3 || !int.TryParse(args[1], out pid) || !long.TryParse(args[2], out started)) return;
            try
            {
                using (var parent = Process.GetProcessById(pid))
                    if (parent.StartTime.ToUniversalTime().Ticks == started) parent.WaitForExit();
            }
            catch (ArgumentException) { } // Parent already exited.
            catch (InvalidOperationException) { }
            using (var mutex = new Mutex(false, MutexName))
            {
                if (!Acquire(mutex)) return; // A new manager will recover before docking.
                try { RestorePending(); }
                catch (Exception) { /* Keep unresolved records for the next launch. */ }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
