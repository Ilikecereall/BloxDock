using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BloxDock
{
    internal sealed class GlobalShortcuts
    {
        internal const int Grid = 9, Focus = 10, Minimize = 11, Refresh = 12;
        internal static readonly string[] Defaults = { "Alt+1", "Alt+2", "Alt+3", "Alt+4", "Alt+5",
            "Alt+6", "Alt+7", "Alt+8", "Alt+9", "Alt+G", "Alt+F", "Alt+M", "Alt+R" };
        internal static readonly string[] Labels = { "Session 1", "Session 2", "Session 3", "Session 4",
            "Session 5", "Session 6", "Session 7", "Session 8", "Session 9", "Toggle grid", "Toggle focus",
            "Minimize / show", "Refresh sessions" };

        [DllImport("user32")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        private Dictionary<int, int> actions = new Dictionary<int, int>();
        internal string Warning { get; private set; }

        internal bool Find(int id, out int action) { return actions.TryGetValue(id, out action); }

        // The registration ID encodes the chord, not the action. Swapping actions
        // never needs to release a working shortcut before its replacement is ready.
        private static int Chord(string text)
        {
            var parts = text.ToUpperInvariant().Split('+');
            int modifiers = 0;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                int flag;
                switch (parts[i].Trim())
                {
                    case "ALT": flag = 1; break;
                    case "CTRL": flag = 2; break;
                    case "SHIFT": flag = 4; break;
                    default: return 0;
                }
                if ((modifiers & flag) != 0) return 0;
                modifiers |= flag;
            }
            string last = parts[parts.Length - 1].Trim();
            if ((modifiers & 3) == 0 || last.Length != 1) return 0;
            char key = last[0];
            if (!(key >= 'A' && key <= 'Z') && !(key >= '0' && key <= '9')) return 0;
            return modifiers * 256 + key;
        }

        internal void Apply(IntPtr hwnd, DockSettings settings, bool startup)
        {
            var wanted = new Dictionary<int, int>();
            var added = new List<int>();
            var unavailable = new List<string>();
            try
            {
                for (int i = 0; settings.GlobalKeys && i < Defaults.Length; i++)
                {
                    string text = settings.Bindings[i];
                    if (String.IsNullOrWhiteSpace(text)) continue;
                    int id = Chord(text);
                    if (id == 0 || id == 7 * 256 + 'R' || wanted.ContainsKey(id))
                    {
                        if (startup) { unavailable.Add(Labels[i]); continue; }
                        throw new InvalidOperationException(Labels[i] + ": invalid, duplicate, or reserved shortcut.");
                    }
                    wanted.Add(id, i);
                }
                foreach (int id in new List<int>(wanted.Keys))
                {
                    if (actions.ContainsKey(id)) continue;
                    if (RegisterHotKey(hwnd, id, (uint)(0x4000 | id >> 8), (uint)(id & 255)))
                        added.Add(id);
                    else
                    {
                        string text = settings.Bindings[wanted[id]];
                        if (!startup) throw new InvalidOperationException(text + " is unavailable. Choose another shortcut or leave it blank.");
                        wanted.Remove(id); unavailable.Add(text);
                    }
                }
                if (!startup) settings.Save();
            }
            catch
            {
                foreach (int id in added) UnregisterHotKey(hwnd, id);
                throw;
            }
            foreach (int id in actions.Keys)
                if (!wanted.ContainsKey(id)) UnregisterHotKey(hwnd, id);
            actions = wanted;
            Warning = unavailable.Count == 0 ? "" : "Unavailable shortcuts: " + String.Join(", ", unavailable);
        }

        internal void Release(IntPtr hwnd)
        {
            foreach (int id in actions.Keys) UnregisterHotKey(hwnd, id);
            actions.Clear();
        }
    }
}
