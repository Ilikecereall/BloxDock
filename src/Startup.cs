using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace BloxDock
{
    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Entry = "BloxDock";
        private static string Command
        {
            get
            {
                using (var process = Process.GetCurrentProcess())
                {
                    string host = process.MainModule.FileName;
                    string command = "\"" + host + "\"";
                    if (String.Equals(Path.GetFileName(host), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
                        command += " \"" + typeof(Startup).Assembly.Location + "\"";
                    return command;
                }
            }
        }

        internal static bool Enabled
        {
            get
            {
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                        return key != null && String.Equals(key.GetValue(Entry) as string, Command, StringComparison.OrdinalIgnoreCase);
                }
                catch (UnauthorizedAccessException) { return false; }
                catch (System.Security.SecurityException) { return false; }
                catch (IOException) { return false; }
            }
        }

        internal static void SetEnabled(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) key.SetValue(Entry, Command);
                else key.DeleteValue(Entry, false);
            }
        }

        internal static readonly string UpdateUrl = ReadLink();
        private static string ReadLink()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "releases.url.txt");
                Uri link;
                if (File.Exists(path) && Uri.TryCreate(File.ReadAllText(path).Trim(), UriKind.Absolute, out link)
                    && link.Scheme == Uri.UriSchemeHttps && link.Host.Length > 0) return link.AbsoluteUri;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        internal static void Open(Window owner, string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(owner, ex.Message, "BloxDock"); }
        }

        internal static void OpenNotes(Window owner)
        {
            using (var stream = typeof(Startup).Assembly.GetManifestResourceStream("BloxDock.Notes"))
            using (var reader = new StreamReader(stream))
            {
                var notes = new System.Windows.Controls.TextBox { Text = reader.ReadToEnd(), IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap, Padding = new Thickness(16),
                    VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto };
                new Window { Owner = owner, Title = "BloxDock release notes", Icon = owner.Icon,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = 540, Height = 480,
                    Content = notes }.ShowDialog();
            }
        }
    }
}
