using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace BloxDock
{
    internal sealed partial class DockWindow : Window
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--watch") { Recovery.Watch(args); return; }
            using (var mutex = new Mutex(false, Recovery.MutexName))
            {
                if (!Recovery.Acquire(mutex)) { MessageBox.Show("BloxDock is already running or restoring windows."); return; }
                try { Recovery.RestorePending(); Recovery.StartWatcher(); }
                catch (Exception error)
                {
                    MessageBox.Show("Docking could not start safely.\n" + error.Message, "BloxDock recovery");
                    mutex.ReleaseMutex();
                    return;
                }
                var app = new Application();
                using (var portraits = typeof(DockWindow).Assembly.GetManifestResourceStream("BloxDock.Characters.xml"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Load(portraits));
                using (var theme = typeof(DockWindow).Assembly.GetManifestResourceStream("BloxDock.Theme.xml"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Load(theme));
                app.Run(new DockWindow());
                mutex.ReleaseMutex();
            }
        }

        private static readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
        private static Brush ColorBrush(string color)
        {
            Brush brush;
            if (!brushes.TryGetValue(color, out brush))
            {
                brush = (Brush)new BrushConverter().ConvertFromString(color);
                brush.Freeze();
                brushes.Add(color, brush);
            }
            return brush;
        }

        private readonly List<GameWindow> games = new List<GameWindow>();
        private readonly Dictionary<GameWindow, FrameworkElement> surfaces = new Dictionary<GameWindow, FrameworkElement>();
        private readonly HashSet<IntPtr> rejected = new HashSet<IntPtr>();
        private readonly StackPanel strip = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly ScrollViewer scroll = new ScrollViewer();
        private readonly Grid board = new Grid();
        private readonly TextBlock status = new TextBlock();
        private readonly ComboBox layout = new ComboBox();
        private readonly Button mode = new Button();
        private readonly Button focus = new Button();
        private readonly GlobalShortcuts shortcuts = new GlobalShortcuts();
        private enum View { Tabs, Grid, Focus }
        private View view, beforeFocus, beforePlay;
        private DockSettings settings = DockSettings.Load();
        private readonly Button back = new Button { Content = "Back to dock", Visibility = Visibility.Collapsed };
        private bool playing;
        private WindowState previousState;
        private readonly Button restore = new Button { Content = "Restore all" };
        private readonly ResourceUsage usage = new ResourceUsage();
        private readonly SessionAudio mixer = new SessionAudio();
        private readonly HashSet<GameWindow> muted = new HashSet<GameWindow>();
        private GameWindow heard;
        private readonly CheckBox pin = new CheckBox { Content = "On top", Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5) };
        private readonly AntiAfk antiAfk = new AntiAfk();
        private readonly TextBlock idleStatus = new TextBlock { Visibility = Visibility.Collapsed,
            Background = ColorBrush("#DD102838"), Padding = new Thickness(6, 2, 6, 2) };
        private readonly TextBlock totals = new TextBlock { Visibility = Visibility.Collapsed,
            Background = ColorBrush("#DD102838"), Padding = new Thickness(6, 2, 6, 2) };
        private bool paused, hotkey;
        private const int RestoreKey = 41;
        [System.Runtime.InteropServices.DllImport("user32")]
        private static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
        [System.Runtime.InteropServices.DllImport("user32")]
        private static extern bool UnregisterHotKey(IntPtr handle, int id);
        private readonly DispatcherTimer scan = new DispatcherTimer();
        private GameWindow active;
        private IntPtr manager;
        private int sequence;
        private bool closing, rendering, compact;
        private System.Windows.Forms.NotifyIcon trayIcon;
        private bool gridMode { get { return view == View.Grid; } }
        private bool focusMode { get { return view == View.Focus; } }

        public DockWindow()
        {
            Title = "BloxDock"; Width = 940; Height = 620; MinWidth = 300; MinHeight = 230;
            UseLayoutRounding = true;
            using (var logo = typeof(DockWindow).Assembly.GetManifestResourceStream("BloxDock.Logo.png"))
                Icon = System.Windows.Media.Imaging.BitmapFrame.Create(logo,
                    System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (Array.IndexOf(Characters.Names, settings.Character) < 0) settings.Character = Characters.Default;
            Background = Characters.Background(settings.Character); Foreground = Brushes.White;
            if (!String.IsNullOrEmpty(settings.Wallpaper))
            {
                try { Background = DockSettings.WallpaperBrush(settings.Wallpaper); }
                catch (Exception) { settings.Wallpaper = ""; }
            }
            var root = new DockPanel { Margin = new Thickness(10) };
            Content = root;
            var bar = new WrapPanel();
            var header = new Border { Background = ColorBrush("#F50B192E"), CornerRadius = new CornerRadius(11),
                BorderBrush = ColorBrush("#294960"), BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4), Child = bar };
            DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0) };
            brand.Children.Add(new Image { Width = 34, Height = 34, Source = Icon });
            brand.Children.Add(new TextBlock { Text = "BloxDock", FontSize = 19, FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            bar.Children.Add(brand);
            mode.BorderBrush = ColorBrush("#54E6DA");
            layout.ToolTip = "Grid columns";
            idleStatus.Foreground = ColorBrush("#92F4EB");
            mode.Click += delegate { ToggleMode(); };
            bar.Children.Add(mode);
            focus.Click += delegate { ToggleFocus(); };
            bar.Children.Add(focus);
            layout.Items.Add("Auto grid"); layout.Items.Add("2 columns"); layout.Items.Add("3 columns");
            layout.Items.Add("4 columns"); layout.SelectedIndex = 0;
            layout.Margin = new Thickness(5, 0, 5, 0);
            layout.SelectionChanged += delegate { Render(); };
            bar.Children.Add(layout);
            pin.Click += delegate { Topmost = pin.IsChecked == true; Align(); };
            bar.Children.Add(pin);
            var profiles = new Button { Content = "Layouts" };
            profiles.Click += delegate { OpenLayouts(profiles); };
            bar.Children.Add(profiles);
            var audio = new Button { Content = "Audio" };
            audio.Click += delegate { OpenAudio(audio); };
            bar.Children.Add(audio);
            var sessions = new Button { Content = "Sessions", ToolTip = "Session timers, CPU, RAM and anti-AFK" };
            sessions.Click += delegate { OpenSessions(); };
            bar.Children.Add(sessions);
            var preferences = new Button { Content = "Settings" };
            bar.Children.Add(preferences);
            bar.Children.Add(restore);
            restore.Click += delegate
            {
                if (paused && games.Count == 0)
                {
                    try { Recovery.RestorePending(); }
                    catch (Exception error) { MessageBox.Show(this, error.Message, "Recovery"); return; }
                    paused = false; Refresh(); Render();
                }
                else RestoreAll();
            };
            preferences.Click += delegate
            {
                var dialog = new SettingsDialog(this, settings, Background, shortcuts.Warning,
                    choices => shortcuts.Apply(manager, choices, false));
                if (dialog.ShowDialog() != true) return;
                if (settings.AntiAfkEnabled != dialog.Choices.AntiAfkEnabled ||
                    settings.AntiAfkMinutes != dialog.Choices.AntiAfkMinutes ||
                    settings.AntiAfkClick != dialog.Choices.AntiAfkClick) antiAfk.Reset();
                settings = dialog.Choices; Background = dialog.Wallpaper;
                preferences.Content = "Settings"; preferences.ToolTip = "Dock settings";
                Render();
                UpdateUsage();
                UpdateIdleStatus();
            };
            bar.Children.Add(back);
            back.Click += delegate { EndPlay(); };
            scroll.Content = strip; scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            DockPanel.SetDock(scroll, Dock.Top); root.Children.Add(scroll);
            status.Background = ColorBrush("#DD102838"); status.Foreground = ColorBrush("#C2DEEC");
            status.Padding = new Thickness(6, 2, 6, 2); status.Margin = new Thickness(2, 6, 0, 0);
            DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
            DockPanel.SetDock(totals, Dock.Bottom); root.Children.Add(totals);
            DockPanel.SetDock(idleStatus, Dock.Bottom); root.Children.Add(idleStatus);
            root.Children.Add(board);
            SourceInitialized += delegate
            {
                manager = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(manager).AddHook(WindowMessage);
                hotkey = RegisterHotKey(manager, RestoreKey, 0x4007, 0x52);
                shortcuts.Apply(manager, settings, true);
                if (!String.IsNullOrEmpty(shortcuts.Warning)) preferences.Content = "Settings ⚠";
                preferences.ToolTip = String.IsNullOrEmpty(shortcuts.Warning) ? "Dock settings" : shortcuts.Warning;
                restore.ToolTip = hotkey ? "Restore windows and pause docking (Ctrl+Alt+Shift+R)" :
                    "Restore windows and pause docking. The emergency shortcut is in use.";
            };
            StateChanged += delegate
            {
                ConfigurePreviews();
                if (closing) return;
                if (WindowState == WindowState.Minimized && settings.MinimizeToTray)
                {
                    if (EnableTray()) Hide();
                }
                else if (trayIcon != null) trayIcon.Visible = false;
            };
            alertTimer.Tick += delegate
            {
                alertTimer.Stop();
                if (trayIcon != null && IsVisible) trayIcon.Visible = false;
            };
            Loaded += StartDock;
            scan.Interval = TimeSpan.FromSeconds(2); scan.Tick += delegate { Refresh(); };
            LayoutUpdated += delegate { Align(); };
            LocationChanged += delegate { Align(); };
            SizeChanged += delegate
            {
                bool narrow = ActualWidth < 500;
                if (compact == narrow) return;
                compact = narrow;
                Render();
            };
            scroll.ScrollChanged += delegate { ConfigurePreviews(); Align(); };
            PreviewKeyDown += Keys;
        }

        private void StartDock(object sender, RoutedEventArgs args)
        {
            Loaded -= StartDock;
            var profile = Array.Find(settings.Layouts, p => String.Equals(p.Name, settings.StartupLayout, StringComparison.OrdinalIgnoreCase));
            if (profile != null)
            {
                ApplyLayout(profile);
                startupSlot = Math.Max(0, profile.Selected);
            }
            Refresh(); Render(); scan.Start();
            if (settings.StartMinimized) WindowState = WindowState.Minimized;
        }

        private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr key, IntPtr data, ref bool handled)
        {
            if (msg == 0x0312 && key.ToInt32() == RestoreKey && !closing)
            {
                handled = true;
                Dispatcher.BeginInvoke(new Action(RestoreAll));
            }
            else if (msg == 0x0312 && !closing && IsEnabled)
            {
                int action;
                if (shortcuts.Find(key.ToInt32(), out action))
                {
                    handled = true;
                    RunShortcut(action);
                }
            }
            return IntPtr.Zero;
        }

        private bool EnableTray()
        {
            if (trayIcon == null)
            {
                System.Drawing.Icon icon;
                try { icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Windows.Forms.Application.ExecutablePath); }
                catch (Exception) { return false; }
                if (icon == null) return false;
                var menu = new System.Windows.Forms.ContextMenuStrip();
                menu.Items.Add("Open BloxDock", null, delegate { ShowDock(); });
                menu.Items.Add("Restore all", null, delegate { ShowDock(); RestoreAll(); });
                menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                menu.Items.Add("Exit BloxDock", null, delegate { ShowDock(); Close(); });
                trayIcon = new System.Windows.Forms.NotifyIcon { Icon = icon, Text = "BloxDock", ContextMenuStrip = menu };
                trayIcon.MouseClick += delegate(object sender, System.Windows.Forms.MouseEventArgs e)
                {
                    if (e.Button == System.Windows.Forms.MouseButtons.Left) ShowDock();
                };
            }
            trayIcon.Visible = true;
            return true;
        }

        private void ShowDock()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) Desktop.ShowWindow(manager, 9);
            Activate();
        }

        private void RunShortcut(int action)
        {
            if (action == GlobalShortcuts.Minimize)
            {
                if (WindowState == WindowState.Minimized) ShowDock();
                else WindowState = WindowState.Minimized;
                return;
            }
            if (paused) return;
            if (action == GlobalShortcuts.Refresh) { Refresh(); return; }
            if (action < GlobalShortcuts.Grid && action >= games.Count) return;
            ShowDock();
            if (action == GlobalShortcuts.Grid || action == GlobalShortcuts.Focus)
            {
                if (playing) EndPlay();
                if (action == GlobalShortcuts.Grid) ToggleMode();
                else ToggleFocus();
            }
            else Select(games[action]);
        }

        private void RestoreAll()
        {
            if (closing) return;
            if (!IsVisible) ShowDock();
            paused = true;
            antiAfk.Reset(); UpdateIdleStatus();
            if (playing) EndPlay();
            string failure = ReleaseGames();
            active = games.Count == 0 ? null : games[0];
            Render(); UpdateUsage();
            if (failure != null) MessageBox.Show(this, failure, "Could not restore every window");
        }

        private string ReleaseGames()
        {
            muted.Clear(); heard = null;
            mixer.Apply(new HashSet<int>());
            string failure = null;
            for (int i = games.Count - 1; i >= 0; i--)
            {
                try { games[i].Dispose(); games.RemoveAt(i); }
                catch (Exception error) { failure = error.Message; }
            }
            return failure;
        }

        private void ConfigurePreviews()
        {
            bool visible = !paused && !closing && WindowState != WindowState.Minimized;
            int index = 0;
            foreach (var game in games)
            {
                bool fitted = FitEnabled && (gridMode || game == active);
                bool stripLive = false;
                if (visible && (!focusMode || game != active) && index < strip.Children.Count)
                {
                    var tab = (Button)strip.Children[index++];
                    if (focusMode || (!compact && (!settings.PauseBackground || game == active)))
                    {
                        Point origin = tab.TranslatePoint(new Point(), scroll);
                        stripLive = origin.X < scroll.ActualWidth && origin.Y < scroll.ActualHeight &&
                            origin.X + tab.ActualWidth > 0 && origin.Y + tab.ActualHeight > 0;
                    }
                }
                game.ConfigurePreview(visible && (fitted || stripLive), settings.PreviewFps);
            }
        }

        private void UpdateUsage()
        {
            totals.Visibility = settings.ShowUsage && games.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (WindowState == WindowState.Minimized || (dashboard == null && totals.Visibility != Visibility.Visible)) return;
            string currentUsage = usage.Update(games);
            if (dashboard != null) UpdateSessions(currentUsage);
            if (!settings.ShowUsage) return;
            totals.Text = currentUsage;
            foreach (Button tab in strip.Children)
            {
                var game = (GameWindow)tab.Tag;
                tab.ToolTip = game.Label + " · " + usage.For(game.ProcessId);
            }
        }

        private void Refresh()
        {
            if (paused || closing) return;
            bool changed = false;
            var alerts = new List<string>();
            for (int i = games.Count - 1; i >= 0; --i)
            {
                var game = games[i];
                if (!game.Exists)
                {
                    try { game.Dispose(); }
                    catch (System.IO.IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    alerts.Add(game.Label + " closed");
                    antiAfk.Reschedule(game);
                    games.RemoveAt(i); changed = true;
                    continue;
                }
                bool disconnected = game.Disconnected;
                if (game.RefreshCaption()) changed = true;
                if (!disconnected && game.Disconnected) alerts.Add(game.Label + " disconnected");
            }
            if (alerts.Count > 0) Notify(String.Join("\n", alerts));
            var candidates = Desktop.Discover();
            int previousErrors = rejected.Count;
            rejected.RemoveWhere(delegate(IntPtr hwnd) { return !candidates.Contains(hwnd); });
            foreach (IntPtr hwnd in candidates)
            {
                if (games.Exists(g => g.Handle == hwnd)) continue;
                try
                {
                    games.Add(new GameWindow(hwnd, manager, "Session " + (sequence + 1)));
                    rejected.Remove(hwnd);
                    sequence++; changed = true;
                }
                catch (System.IO.IOException) { rejected.Add(hwnd); }
                catch (UnauthorizedAccessException) { rejected.Add(hwnd); }
                catch (ArgumentException) { rejected.Add(hwnd); }
                catch (Win32Exception) { rejected.Add(hwnd); }
                catch (InvalidOperationException) { rejected.Add(hwnd); }
            }
            if (startupSlot >= 0 && games.Count > 0)
            {
                active = games[Math.Min(startupSlot, games.Count - 1)];
                startupSlot = -1;
            }
            if (!games.Contains(active)) active = games.Count == 0 ? null : games[0];
            if (playing && active == null) EndPlay();
            if (changed || previousErrors != rejected.Count) Render();
            else Align(true);
            UpdateUsage();
            SyncAudio();
            if (settings.AntiAfkEnabled && WindowState != WindowState.Minimized && IsEnabled &&
                (dashboard == null || dashboard.IsEnabled))
                antiAfk.Tick(manager, games, settings.AntiAfkMinutes, settings.AntiAfkClick, PrepareClick);
            UpdateIdleStatus();
        }

        private Action PrepareClick(GameWindow game)
        {
            if (paused || closing || playing || FitEnabled || !games.Contains(game)) return null;
            if (gridMode || game == active) return delegate { };
            // Reveal a parked session in the playable pane for the click, then put
            // the user's selected session back exactly as it was.
            GameWindow selected = active;
            Select(game);
            return delegate
            {
                if (paused || closing || active != game || !games.Contains(selected)) return;
                active = selected;
                Render();
                heard = active;
                SyncAudio(false);
            };
        }

        private void UpdateIdleStatus()
        {
            idleStatus.Visibility = settings.AntiAfkEnabled && !paused && games.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (idleStatus.Visibility != Visibility.Visible) return;
            string custom = games.Exists(g => g.SkipIdle || g.IdleMinutes > 0) ? "Per-session settings · " : "";
            idleStatus.Text = "Anti-AFK · " + custom + (antiAfk.Status ?? ("default every " + settings.AntiAfkMinutes +
                " min · " + (settings.AntiAfkClick ? "click" : "Space")));
        }

        private void ToggleMode() { if (!playing) { view = gridMode ? View.Tabs : View.Grid; Render(); } }

        private void ToggleFocus()
        {
            if (playing) return;
            if (focusMode) view = beforeFocus;
            else { beforeFocus = view; view = View.Focus; }
            Render();
            if (focusMode && active != null && !paused) Desktop.SetForegroundWindow(active.Handle);
        }

        private bool FitEnabled { get { return !playing && !focusMode && (gridMode ? !settings.InteractiveGrid : settings.FitTabs); } }

        private void Play(GameWindow game)
        {
            beforePlay = view; previousState = WindowState;
            playing = true; view = View.Tabs;
            WindowState = WindowState.Maximized;
            Select(game);
        }

        private void EndPlay()
        {
            playing = false; view = beforePlay; WindowState = previousState;
            Render();
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            if (e.Key == Key.G) ToggleMode();
            else if (e.Key == Key.Tab && games.Count > 0)
            {
                int step = (Keyboard.Modifiers & ModifierKeys.Shift) == 0 ? 1 : -1;
                Select(games[(games.IndexOf(active) + games.Count + step) % games.Count]);
            }
            else return;
            e.Handled = true;
        }

        private void Select(GameWindow game)
        {
            active = game; Render();
            board.UpdateLayout(); Align();
            if (!FitEnabled) Desktop.SetForegroundWindow(game.Handle);
            heard = game; SyncAudio(false);
        }

        private void SyncAudio(bool observeFocus = true)
        {
            muted.RemoveWhere(g => !games.Contains(g));
            if (!games.Contains(heard) || !gridMode || FitEnabled) heard = active;
            if (observeFocus && gridMode && !FitEnabled && settings.FocusAudio)
            {
                IntPtr foreground = Desktop.GetForegroundWindow();
                var focused = games.Find(g => g.Handle == foreground);
                if (focused != null) heard = focused;
            }
            var quiet = new HashSet<int>();
            if (!paused && !closing)
                foreach (var g in games)
                    if (muted.Contains(g) || (settings.FocusAudio && heard != null && g.ProcessId != heard.ProcessId))
                        quiet.Add(g.ProcessId);
            mixer.Apply(quiet);
        }

        private MenuItem MuteItem(GameWindow game)
        {
            var item = new MenuItem { Header = "Mute " + game.Label, IsCheckable = true, IsChecked = muted.Contains(game) };
            item.Click += delegate
            {
                if (item.IsChecked) muted.Add(game); else muted.Remove(game);
                SyncAudio();
            };
            return item;
        }

        private void OpenAudio(Button button)
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            var solo = new MenuItem { Header = "Only hear the focused game", IsCheckable = true, IsChecked = settings.FocusAudio };
            solo.Click += delegate
            {
                bool previous = settings.FocusAudio;
                settings.FocusAudio = solo.IsChecked;
                try { settings.Save(); }
                catch (Exception error) { settings.FocusAudio = previous; MessageBox.Show(this, error.Message, "Audio settings"); }
                SyncAudio();
            };
            menu.Items.Add(solo);
            if (games.Count > 0) menu.Items.Add(new Separator());
            foreach (var game in games) menu.Items.Add(MuteItem(game));
            if (mixer.LastError != null)
                menu.Items.Add(new MenuItem { Header = "Audio unavailable: " + mixer.LastError, IsEnabled = false });
            menu.IsOpen = true;
        }

        private void OpenLayouts(Button button)
        {
            var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
            var save = new MenuItem { Header = "Save current layout…", IsEnabled = !playing };
            save.Click += delegate
            {
                string name = PromptName("Save current layout", "");
                if (name == null) return;
                var entries = new List<LayoutProfile>(settings.Layouts);
                int index = entries.FindIndex(p => String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                if (index >= 0 && MessageBox.Show(this, "Replace the layout “" + name + "”?", "Save layout",
                    MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                Rect rect = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
                var entry = new LayoutProfile { Name = name, Mode = view.ToString(), Columns = layout.SelectedIndex,
                    Left = rect.X, Top = rect.Y, Width = rect.Width, Height = rect.Height, OnTop = Topmost,
                    Maximized = WindowState == WindowState.Maximized, Selected = Math.Max(0, games.IndexOf(active)) };
                if (index < 0) entries.Add(entry); else entries[index] = entry;
                StoreLayouts(entries);
            };
            menu.Items.Add(save);
            if (settings.Layouts.Length > 0) menu.Items.Add(new Separator());
            var remove = new MenuItem { Header = "Delete layout" };
            foreach (var profile in settings.Layouts)
            {
                var apply = new MenuItem { Header = profile.Name };
                apply.Click += delegate { ApplyLayout(profile); };
                menu.Items.Add(apply);
                var delete = new MenuItem { Header = profile.Name };
                delete.Click += delegate
                {
                    if (MessageBox.Show(this, "Delete “" + profile.Name + "”?", "Layouts", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    var entries = new List<LayoutProfile>(settings.Layouts);
                    entries.Remove(profile); StoreLayouts(entries);
                };
                remove.Items.Add(delete);
            }
            if (remove.Items.Count > 0) { menu.Items.Add(new Separator()); menu.Items.Add(remove); }
            menu.IsOpen = true;
        }

        private void StoreLayouts(List<LayoutProfile> entries)
        {
            var previous = settings.Layouts;
            var startup = settings.StartupLayout;
            settings.Layouts = entries.ToArray();
            if (!entries.Exists(p => String.Equals(p.Name, startup, StringComparison.OrdinalIgnoreCase))) settings.StartupLayout = "";
            try { settings.Save(); }
            catch (Exception error) { settings.Layouts = previous; settings.StartupLayout = startup; MessageBox.Show(this, error.Message, "Could not save layouts"); }
        }

        private void ApplyLayout(LayoutProfile profile)
        {
            if (playing) EndPlay();
            View next;
            if (!Enum.TryParse(profile.Mode, out next) || !Enum.IsDefined(typeof(View), next)) next = View.Tabs;
            if (next == View.Focus && !focusMode) beforeFocus = view;
            view = next;
            WindowState = WindowState.Normal;
            var rect = Desktop.FitToMonitor(new Rect(profile.Left, profile.Top, Math.Max(MinWidth, profile.Width),
                Math.Max(MinHeight, profile.Height)), HwndSource.FromHwnd(manager).CompositionTarget.TransformToDevice);
            Width = rect.Width; Height = rect.Height; Left = rect.Left; Top = rect.Top;
            Topmost = profile.OnTop; pin.IsChecked = Topmost;
            if (games.Count > 0) active = games[Math.Max(0, Math.Min(profile.Selected, games.Count - 1))];
            layout.SelectedIndex = Math.Max(0, Math.Min(layout.Items.Count - 1, profile.Columns));
            if (profile.Maximized) WindowState = WindowState.Maximized;
            Render(); heard = active; SyncAudio(false);
        }

        private void Render()
        {
            if (manager == IntPtr.Zero || closing) return;
            rendering = true;
            try
            {
                strip.Children.Clear(); board.Children.Clear(); surfaces.Clear();
                board.RowDefinitions.Clear(); board.ColumnDefinitions.Clear();
                mode.Content = gridMode ? "Switch to tabs" : "Switch to grid";
                mode.IsEnabled = !playing;
                focus.Content = focusMode ? "Leave focus" : "Focus";
                focus.IsEnabled = !playing;
                strip.Orientation = focusMode ? Orientation.Vertical : Orientation.Horizontal;
                DockPanel.SetDock(scroll, focusMode ? Dock.Right : Dock.Top);
                scroll.HorizontalScrollBarVisibility = focusMode ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
                scroll.VerticalScrollBarVisibility = focusMode ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
                scroll.Visibility = focusMode && games.Count < 2 ? Visibility.Collapsed : Visibility.Visible;
                back.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
                mode.Padding = new Thickness(8, 2, 8, 2);
                layout.Visibility = gridMode ? Visibility.Visible : Visibility.Collapsed;
                restore.Content = paused ? (games.Count == 0 ? "Resume docking" : "Retry restore") : "Restore all";
                status.Text = paused ? "Docking paused." : rejected.Count > 0 ? "Could not save or group a window. Check permissions and local storage." :
                    games.Count + " session" + (games.Count == 1 ? "" : "s") + "   ·   " +
                    view + (focusMode ? "   ·   Playing " + (active == null ? "—" : active.Label) :
                    FitEnabled ? "   ·   Click a game to play in a larger view." : "   ·   Click inside a game to control it.");
                foreach (var game in games)
                    if (!focusMode || game != active) AddTab(game);
                if (active == null)
                {
                    var welcome = new StackPanel();
                    welcome.Children.Add(new Image { Source = Icon, Width = 48, Height = 48 });
                    welcome.Children.Add(new TextBlock { Text = paused ? "Docking paused" : "Ready to dock",
                        FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4),
                        TextAlignment = TextAlignment.Center });
                    welcome.Children.Add(new TextBlock { Text = paused ? "Choose Resume docking to group your games again." :
                        "Open Roblox in windowed mode.\nYour games will appear here automatically.",
                        TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                        Foreground = ColorBrush("#BBD0E4"), FontSize = 13 });
                    board.Children.Add(new Border { Child = welcome, Background = ColorBrush("#ED0B192E"),
                        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                        CornerRadius = new CornerRadius(16), Padding = new Thickness(26, 18, 26, 18) });
                    return;
                }
                int count = gridMode ? games.Count : 1;
                int columns = gridMode && layout.SelectedIndex > 0 ? layout.SelectedIndex + 1 : (int)Math.Ceiling(Math.Sqrt(count));
                columns = Math.Min(count, columns);
                for (int i = 0; i < columns; i++) board.ColumnDefinitions.Add(new ColumnDefinition());
                for (int i = 0; i * columns < count; i++) board.RowDefinitions.Add(new RowDefinition());
                for (int i = 0; i < count; i++)
                {
                    GameWindow game = gridMode ? games[i] : active;
                    var tile = new DockPanel { Margin = new Thickness(3) };
                    Grid.SetRow(tile, i / columns); Grid.SetColumn(tile, i % columns);
                    board.Children.Add(tile);
                    if (gridMode)
                    {
                        var caption = new TextBlock { Text = game.Label, TextTrimming = TextTrimming.CharacterEllipsis,
                            Background = ColorBrush("#E0193448"), Padding = new Thickness(5, 1, 5, 1) };
                        DockPanel.SetDock(caption, Dock.Top); tile.Children.Add(caption);
                    }
                    var surface = new Border { Background = Brushes.Black };
                    if (FitEnabled)
                    {
                        surface.Cursor = Cursors.Hand;
                        var layers = new Grid();
                        layers.Children.Add(new TextBlock { Text = "Waiting for a game frame · Click to play",
                            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                            TextWrapping = TextWrapping.Wrap });
                        layers.Children.Add(new Border { Background = game.Preview });
                        surface.Child = layers;
                        surface.MouseLeftButtonUp += delegate { Play(game); };
                    }
                    tile.Children.Add(surface); surfaces.Add(game, surface);
                }
            }
            finally { rendering = false; }
            board.UpdateLayout();
            ConfigurePreviews();
            Align(true);
        }

        private void AddTab(GameWindow game)
        {
            var tab = new Button { Margin = new Thickness(2, 7, 2, 6), Width = compact ? 80 : 112,
                Background = game == active ? ColorBrush("#16454F") : ColorBrush("#102339"),
                BorderBrush = game == active ? ColorBrush("#54E6DA") : ColorBrush("#375469"),
                Padding = new Thickness(3),
                AllowDrop = true, Tag = game, ToolTip = settings.ShowUsage ?
                    game.Label + " · " + usage.For(game.ProcessId) : game.Label + " — drag to reorder" };
            var contents = new StackPanel();
            var preview = new Border { Width = 92, Height = 46, Background = ColorBrush("#263245") };
            if (!compact || focusMode)
            {
                if (compact) preview.Width = 66;
                if (!focusMode && settings.PauseBackground && active != game && !(FitEnabled && gridMode))
                    preview.Child = new TextBlock { Text = "Paused", HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center };
                else preview.Background = game.Preview;
                contents.Children.Add(preview);
            }
            contents.Children.Add(new TextBlock { Text = game.Label, HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = 100, TextTrimming = TextTrimming.CharacterEllipsis });
            tab.Content = contents;
            tab.Click += delegate { Select(game); };
            var menu = new ContextMenu();
            var rename = new MenuItem { Header = "Rename tab…" };
            rename.Click += delegate { Rename(game); };
            menu.Items.Add(rename); tab.ContextMenu = menu;
            var idle = new MenuItem { Header = "Session anti-AFK…" };
            idle.Click += delegate { EditIdle(game, this); };
            menu.Items.Add(idle);
            var mute = MuteItem(game);
            menu.Items.Add(mute);
            menu.Opened += delegate { mute.IsChecked = muted.Contains(game); };
            Point start = new Point();
            tab.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { start = e.GetPosition(tab); };
            tab.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                var position = e.GetPosition(tab);
                bool dragged = focusMode ? Math.Abs(position.Y - start.Y) >= SystemParameters.MinimumVerticalDragDistance :
                    Math.Abs(position.X - start.X) >= SystemParameters.MinimumHorizontalDragDistance;
                if (e.LeftButton == MouseButtonState.Pressed && dragged)
                    DragDrop.DoDragDrop(tab, new DataObject("BloxDock.tab", game.Handle.ToInt64()), DragDropEffects.Move);
            };
            tab.Drop += delegate(object sender, DragEventArgs e)
            {
                object data = e.Data.GetData("BloxDock.tab");
                if (!(data is long)) return;
                var source = games.Find(g => g.Handle.ToInt64() == (long)data);
                if (source == null || source == game) return;
                int index = games.IndexOf(game);
                games.Remove(source); games.Insert(index, source); Render();
            };
            strip.Children.Add(tab);
        }

        private void Rename(GameWindow game)
        {
            string label = PromptName("Rename tab", game.Label);
            if (label != null) { game.Label = label; Render(); }
        }

        private string PromptName(string title, string current)
        {
            var prompt = new Window { Owner = this, Title = title, Width = 290, SizeToContent = SizeToContent.Height,
                Background = ColorBrush("#0B192E"), Icon = Icon,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new StackPanel { Margin = new Thickness(12) };
            var input = new TextBox { Text = current, MaxLength = 48 };
            var save = new Button { Content = "Save", IsDefault = true, Margin = new Thickness(0, 8, 0, 0) };
            save.Click += delegate { prompt.DialogResult = true; };
            panel.Children.Add(input); panel.Children.Add(save); prompt.Content = panel;
            prompt.Loaded += delegate { input.Focus(); input.SelectAll(); };
            return prompt.ShowDialog() == true && !String.IsNullOrWhiteSpace(input.Text) ? input.Text.Trim() : null;
        }

        private static Bounds ScreenBounds(FrameworkElement element)
        {
            Point a = element.PointToScreen(new Point());
            Point b = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
            return new Bounds((int)Math.Round(a.X), (int)Math.Round(a.Y),
                (int)Math.Round(b.X) - (int)Math.Round(a.X), (int)Math.Round(b.Y) - (int)Math.Round(a.Y));
        }

        private void Align(bool verify = false)
        {
            if (games.Count == 0 || paused || closing || rendering || !IsLoaded || WindowState == WindowState.Minimized || !board.IsArrangeValid) return;
            // A DirectX swap chain entirely outside every monitor can stop presenting.
            // Use the outer edge, so the parked windows cannot cover a second display.
            Bounds parked = Desktop.PreviewPosition(settings.PreviewHeight * 16 / 9, settings.PreviewHeight);
            foreach (var game in games)
            {
                FrameworkElement surface;
                bool visible = surfaces.TryGetValue(game, out surface);
                Bounds tile = visible ? ScreenBounds(surface) : new Bounds();
                Bounds target = visible && !FitEnabled ? tile : parked;
                game.Position(target, Topmost, verify);
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel) return;
            closing = true; scan.Stop();
            string failure = ReleaseGames();
            e.Cancel = failure != null;
            if (e.Cancel)
            {
                paused = true; closing = false; active = games.Count == 0 ? null : games[0];
                Render();
                scan.Start();
                MessageBox.Show("Use Retry restore before exiting.\n" + failure);
            }
            else
            {
                shortcuts.Release(manager);
                alertTimer.Stop();
                if (trayIcon != null)
                {
                    trayIcon.Visible = false;
                    trayIcon.ContextMenuStrip.Dispose();
                    trayIcon.Icon.Dispose();
                    trayIcon.Dispose();
                }
                if (hotkey) UnregisterHotKey(manager, RestoreKey);
            }
        }
    }
}
