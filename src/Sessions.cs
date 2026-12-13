using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BloxDock
{
    internal sealed partial class DockWindow
    {
        private Window dashboard;
        private readonly StackPanel rows = new StackPanel();
        private readonly Dictionary<GameWindow, TextBlock> readings = new Dictionary<GameWindow, TextBlock>();
        private readonly TextBlock summary = new TextBlock { Margin = new Thickness(4, 8, 4, 12) };
        private readonly System.Windows.Threading.DispatcherTimer alertTimer =
            new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        private int startupSlot = -1;

        private void Notify(string message)
        {
            if (!settings.NotifySessions || closing || paused || !EnableTray()) return;
            trayIcon.ShowBalloonTip(8000, "BloxDock", message, System.Windows.Forms.ToolTipIcon.Info);
            alertTimer.Stop();
            alertTimer.Start();
        }

        private void OpenSessions()
        {
            if (dashboard != null) { dashboard.Activate(); return; }
            var root = new DockPanel { Margin = new Thickness(16) };
            var heading = new TextBlock { Text = "Sessions", FontSize = 22, FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
            DockPanel.SetDock(summary, Dock.Top); root.Children.Add(summary);
            var viewer = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            root.Children.Add(viewer);
            dashboard = new Window { Owner = this, Title = "BloxDock sessions", Icon = Icon,
                Background = ColorBrush("#0B192E"), Foreground = Brushes.White, Content = root,
                Width = 565, Height = 420, MinWidth = 400, MinHeight = 220,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            dashboard.Closed += delegate
            {
                dashboard = null;
                readings.Clear(); rows.Children.Clear();
                viewer.Content = null;
                root.Children.Remove(summary);
            };
            dashboard.Show();
            UpdateUsage();
        }

        private void UpdateSessions(string usageText)
        {
            summary.Text = games.Count == 0 ? "No docked sessions." : usageText;
            if (readings.Count != games.Count || games.Exists(g => !readings.ContainsKey(g)))
            {
                readings.Clear(); rows.Children.Clear();
                foreach (var game in games)
                {
                    var row = new DockPanel { Margin = new Thickness(6) };
                    var options = new Button { Content = "Anti-AFK…", VerticalAlignment = VerticalAlignment.Center };
                    options.Click += delegate { EditIdle(game, dashboard); };
                    DockPanel.SetDock(options, Dock.Right); row.Children.Add(options);
                    var text = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
                    readings.Add(game, text); row.Children.Add(text);
                    rows.Children.Add(new Border { Background = ColorBrush("#14283F"), CornerRadius = new CornerRadius(8),
                        Margin = new Thickness(0, 0, 4, 6), Child = row });
                }
            }
            foreach (var game in games)
            {
                string idle = !settings.AntiAfkEnabled ? "Off globally" : game.SkipIdle ? "Off" :
                    game.IdleMinutes == 0 ? "Default" : (game.IdleClick ? "Click" : "Space") + " / " + game.IdleMinutes + " min";
                readings[game].Text = game.Label + (game.Disconnected ? " · Disconnected" : "") +
                    "\nRunning " + game.Elapsed + "   ·   PID " + game.ProcessId + "   ·   " + usage.For(game.ProcessId) +
                    "\nAnti-AFK: " + idle;
            }
        }

        private void EditIdle(GameWindow game, Window owner)
        {
            var panel = new StackPanel { Margin = new Thickness(18) };
            var dialog = new Window { Owner = owner, Title = "Session anti-AFK", Icon = Icon, Content = panel,
                Background = ColorBrush("#0B192E"), Foreground = Brushes.White, Width = 350,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.Height };
            panel.Children.Add(new TextBlock { Text = game.Label, FontSize = 18, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = "Applies until undocked. Enable anti-AFK in Settings first.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12) });
            var action = new ComboBox { ItemsSource = new[] { "Use dock settings", "Off for this session", "Space", "Left click" },
                SelectedIndex = game.SkipIdle ? 1 : game.IdleMinutes == 0 ? 0 : game.IdleClick ? 3 : 2 };
            panel.Children.Add(action);
            panel.Children.Add(new TextBlock { Text = "Minutes (1–120)", Margin = new Thickness(0, 10, 0, 4) });
            var interval = new TextBox { Text = (game.IdleMinutes > 0 ? game.IdleMinutes : settings.AntiAfkMinutes).ToString(),
                IsEnabled = action.SelectedIndex >= 2 };
            action.SelectionChanged += delegate { interval.IsEnabled = action.SelectedIndex >= 2; };
            panel.Children.Add(interval);
            var save = new Button { Content = "Apply", IsDefault = true, Margin = new Thickness(0, 12, 0, 0) };
            save.Click += delegate
            {
                int value = 0;
                if (interval.IsEnabled && (!Int32.TryParse(interval.Text, out value) ||
                    value < DockSettings.MinIdleMinutes || value > DockSettings.MaxIdleMinutes))
                {
                    MessageBox.Show(dialog, "Enter a whole number from 1 to 120."); return;
                }
                if (games.Contains(game))
                {
                    game.SkipIdle = action.SelectedIndex == 1;
                    game.IdleMinutes = value;
                    game.IdleClick = action.SelectedIndex == 3;
                    antiAfk.Reschedule(game); UpdateIdleStatus();
                    if (dashboard != null) UpdateSessions(summary.Text);
                }
                dialog.Close();
            };
            panel.Children.Add(save);
            dialog.ShowDialog();
        }
    }
}
