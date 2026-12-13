using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace BloxDock
{
    public sealed class LayoutProfile
    {
        public string Name, Mode;
        public double Left, Top, Width, Height;
        public int Columns, Selected;
        public bool Maximized, OnTop;
    }

    public sealed class DockSettings
    {
        public bool InteractiveGrid = true;
        public bool FitTabs = true;
        public bool MinimizeToTray;
        public bool StartMinimized;
        public bool NotifySessions;
        public string StartupLayout = "";
        internal static readonly int[] Rates = { 1, 5, 8, 10, 15, 30 };
        internal static readonly int[] Heights = { 360, 540, 720 };
        public int PreviewFps = 8;
        public int PreviewHeight = 720;
        public bool PauseBackground;
        public bool ShowUsage;
        public bool FocusAudio;
        public LayoutProfile[] Layouts = new LayoutProfile[0];
        public bool AntiAfkEnabled;
        public int AntiAfkMinutes = 10;
        public bool AntiAfkClick;
        internal static readonly int[] IdleIntervals = { 5, 10, 15 };
        internal const int MinIdleMinutes = 1, MaxIdleMinutes = 120;
        public bool GlobalKeys;
        public string[] Bindings = (string[])GlobalShortcuts.Defaults.Clone();
        public string Wallpaper = "";
        public string Character = Characters.Default;
        private static readonly string PathName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloxDock", "settings.xml");

        internal static DockSettings Load()
        {
            try
            {
                using (var file = File.OpenRead(PathName))
                {
                    var settings = (DockSettings)new XmlSerializer(typeof(DockSettings)).Deserialize(file);
                    if (Array.IndexOf(Rates, settings.PreviewFps) < 0) settings.PreviewFps = 8;
                    if (Array.IndexOf(Heights, settings.PreviewHeight) < 0) settings.PreviewHeight = 720;
                    if (settings.AntiAfkMinutes < MinIdleMinutes || settings.AntiAfkMinutes > MaxIdleMinutes) settings.AntiAfkMinutes = 10;
                    if (settings.Bindings == null || settings.Bindings.Length != GlobalShortcuts.Defaults.Length)
                        settings.Bindings = (string[])GlobalShortcuts.Defaults.Clone();
                    settings.Layouts = Array.FindAll(settings.Layouts ?? new LayoutProfile[0], p => p != null &&
                        !String.IsNullOrWhiteSpace(p.Name) && p.Width > 0 && p.Height > 0 &&
                        !Double.IsInfinity(p.Width) && !Double.IsInfinity(p.Height) &&
                        !Double.IsNaN(p.Left) && !Double.IsInfinity(p.Left) && !Double.IsNaN(p.Top) && !Double.IsInfinity(p.Top));
                    return settings;
                }
            }
            catch (IOException) { }
            catch (InvalidOperationException) { }
            catch (UnauthorizedAccessException) { }
            return new DockSettings();
        }

        internal void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            string temp = PathName + ".tmp";
            using (var file = File.Create(temp)) new XmlSerializer(typeof(DockSettings)).Serialize(file, this);
            if (File.Exists(PathName)) File.Replace(temp, PathName, null);
            else File.Move(temp, PathName);
        }

        internal static Brush WallpaperBrush(string path)
        {
            var image = new BitmapImage();
            using (var file = File.OpenRead(path))
            {
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 1920;
                image.StreamSource = file;
                image.EndInit();
            }
            image.Freeze();
            return new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        }
    }

    internal static class Characters
    {
        internal const string Default = "Rimuru Tempest";
        internal static readonly string[] Names = { Default, "Naruto Uzumaki", "Nezuko Kamado" };

        internal static Drawing Portrait(string name)
        {
            return (Drawing)Application.Current.FindResource(Array.IndexOf(Names, name) < 0 ? Default : name);
        }

        internal static Brush Background(string name)
        {
            Color glow = name == Names[1] ? Color.FromRgb(163, 88, 48) :
                name == Names[2] ? Color.FromRgb(128, 70, 107) : Color.FromRgb(49, 110, 143);
            var scene = new DrawingGroup();
            using (var dc = scene.Open())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(12, 26, 43), glow, 20),
                    null, new Rect(0, 0, 900, 540));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(36, 233, 242, 255)), null,
                    new Point(657, 269), 190, 190);
                dc.DrawImage(new DrawingImage(Portrait(name)), new Rect(429, 68, 472, 472));
            }
            scene.Freeze();
            return new DrawingBrush(scene) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right };
        }
    }

    internal sealed class SettingsDialog : Window
    {
        internal readonly DockSettings Choices;
        internal Brush Wallpaper;
        private readonly TextBlock filename = new TextBlock();
        private readonly Border preview = new Border { Height = 100, Margin = new Thickness(0, 8, 0, 3) };
        private readonly ComboBox characters = new ComboBox();
        private static readonly Random Shuffle = new Random();

        public SettingsDialog(Window owner, DockSettings current, Brush currentBrush, string keyWarning, Action<DockSettings> saveSettings)
        {
            Owner = owner; Icon = owner.Icon; Title = "BloxDock settings"; Width = 500; SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(Color.FromRgb(11, 25, 46)); Foreground = Brushes.White;
            Choices = new DockSettings { InteractiveGrid = current.InteractiveGrid, FitTabs = current.FitTabs,
                Wallpaper = current.Wallpaper, Character = current.Character, Layouts = current.Layouts,
                FocusAudio = current.FocusAudio, AntiAfkEnabled = current.AntiAfkEnabled,
                AntiAfkMinutes = current.AntiAfkMinutes, AntiAfkClick = current.AntiAfkClick };
            Wallpaper = currentBrush;
            MaxHeight = Math.Min(810, SystemParameters.WorkArea.Height - 16);
            MaxWidth = SystemParameters.WorkArea.Width;
            var root = new DockPanel { Margin = new Thickness(16, 14, 16, 12) };
            Content = root;
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            header.Children.Add(new Image { Source = Icon, Width = 36, Height = 36 });
            header.Children.Add(new TextBlock { Text = "Dock settings", FontSize = 22, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
            var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            var sections = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = sections, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var panel = Section(sections, "Game windows");
            var tray = Option("Minimize to system tray", current.MinimizeToTray);
            panel.Children.Add(tray);
            panel.Children.Add(new TextBlock { Text = "Click the tray icon to reopen. Previews and anti-AFK pause while minimized.",
                Foreground = Brushes.LightSteelBlue, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 6) });
            var grid = Option("Play directly in grid", Choices.InteractiveGrid);
            panel.Children.Add(grid);
            panel.Children.Add(new TextBlock { Text = "Turn off for whole-game previews that open a larger play view.",
                Foreground = Brushes.LightSteelBlue, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 0, 8) });
            var tabs = Option("Fit the whole game in Tabs", Choices.FitTabs);
            panel.Children.Add(tabs);
            var notify = Option("Notify when a session closes or reports a disconnect", current.NotifySessions);
            panel.Children.Add(notify);
            panel = Section(sections, "Startup");
            bool registered = Startup.Enabled;
            var launch = Option("Open BloxDock when I sign in to Windows", registered);
            var minimized = Option("Start minimized", current.StartMinimized);
            panel.Children.Add(launch); panel.Children.Add(minimized);
            var names = new string[current.Layouts.Length + 1];
            names[0] = "Default";
            int selectedLayout = 0;
            for (int i = 0; i < current.Layouts.Length; i++)
            {
                names[i + 1] = current.Layouts[i].Name;
                if (String.Equals(names[i + 1], current.StartupLayout, StringComparison.OrdinalIgnoreCase)) selectedLayout = i + 1;
            }
            var startupLayout = Choice(panel, "Open with layout", names, selectedLayout);
            panel = Section(sections, "Anti-AFK");
            var idle = Option("Keep docked sessions active while I’m away", current.AntiAfkEnabled);
            panel.Children.Add(idle);
            panel.Children.Add(new TextBlock { Text = "Use Sessions to customize or disable this for individual games.",
                Foreground = Brushes.LightSteelBlue, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = "After a minute without input, briefly focus each due game and send Space or a click. Click mode needs a playable Tabs, Focus, or Grid view; fitted previews cannot receive clicks. Only runs with BloxDock or a docked game in front.",
                Foreground = Brushes.LightSteelBlue, TextWrapping = TextWrapping.Wrap });
            var action = Choice(panel, "Action", new[] { "Space (jump)", "Left click (Windows cursor)" },
                current.AntiAfkClick ? 1 : 0);
            var idleMinutes = MinutesChoice(panel, "Interval per game (minutes, 1–120)", current.AntiAfkMinutes);
            Action updateIdle = delegate
            {
                bool enabled = idle.IsChecked == true;
                action.IsEnabled = enabled; idleMinutes.IsEnabled = enabled;
            };
            idle.Checked += delegate { updateIdle(); };
            idle.Unchecked += delegate { updateIdle(); };
            updateIdle();
            panel = Section(sections, "Performance");
            var fps = NumberChoice(panel, "Preview refresh (FPS)", DockSettings.Rates, current.PreviewFps);
            var height = NumberChoice(panel, "Preview render height (pixels)", DockSettings.Heights, current.PreviewHeight);
            var pause = Option("Pause inactive tab-strip previews", current.PauseBackground);
            var usage = Option("Show Roblox CPU and RAM usage", current.ShowUsage);
            panel.Children.Add(pause); panel.Children.Add(usage);
            panel = Section(sections, "Global shortcuts");
            var shortcuts = Option("Enable system-wide shortcuts", current.GlobalKeys);
            panel.Children.Add(shortcuts);
            var fields = new TextBox[GlobalShortcuts.Defaults.Length];
            var editor = new StackPanel { Margin = new Thickness(8, 4, 0, 8) };
            editor.Children.Add(new TextBlock { Text = "Use Alt or Ctrl (optionally Shift) + a letter or digit. Leave blank to disable an action.",
                TextWrapping = TextWrapping.Wrap });
            for (int i = 0; i < fields.Length; i++)
            {
                var row = new DockPanel();
                fields[i] = new TextBox { Text = current.Bindings[i], Width = 125, Margin = new Thickness(2) };
                DockPanel.SetDock(fields[i], Dock.Right); row.Children.Add(fields[i]);
                row.Children.Add(new Label { Content = GlobalShortcuts.Labels[i], Target = fields[i], Foreground = Brushes.White });
                editor.Children.Add(row);
            }
            panel.Children.Add(new Expander { Header = "Customize shortcuts", Foreground = Brushes.White, Content = editor });
            if (!String.IsNullOrEmpty(keyWarning))
                panel.Children.Add(new TextBlock { Text = keyWarning, Foreground = Brushes.Wheat, TextWrapping = TextWrapping.Wrap });
            panel = Section(sections, "Background");
            characters.ItemsSource = Characters.Names;
            characters.SelectedItem = String.IsNullOrEmpty(current.Wallpaper) ? current.Character : null;
            characters.SelectionChanged += delegate
            {
                string name = characters.SelectedItem as string;
                if (name == null) return;
                Choices.Character = name; Choices.Wallpaper = "";
                Wallpaper = Characters.Background(name); UpdatePreview();
            };
            panel.Children.Add(characters);
            panel.Children.Add(preview);
            filename.TextTrimming = TextTrimming.CharacterEllipsis; panel.Children.Add(filename);
            UpdatePreview();
            var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 12) };
            var choose = new Button { Content = "Choose image…" };
            choose.Click += ChooseImage;
            var random = new Button { Content = "Random character" };
            random.Click += delegate
            {
                int count = Characters.Names.Length;
                int currentIndex = characters.SelectedIndex;
                characters.SelectedIndex = currentIndex < 0 ? Shuffle.Next(count) :
                    (currentIndex + 1 + Shuffle.Next(count - 1)) % count;
            };
            actions.Children.Add(choose); actions.Children.Add(random); panel.Children.Add(actions);
            panel = Section(sections, "About BloxDock");
            panel.Children.Add(new TextBlock { Text = "Version " + typeof(DockWindow).Assembly.GetName().Version.ToString(3) +
                "\nCreated by the BloxDock team. Independent of Roblox Corporation.", TextWrapping = TextWrapping.Wrap });
            var notes = new Button { Content = "Release notes" };
            notes.Click += delegate { Startup.OpenNotes(this); };
            panel.Children.Add(notes);
            if (Startup.UpdateUrl != null)
            {
                var updates = new Button { Content = "Visit releases" };
                updates.Click += delegate { Startup.Open(this, Startup.UpdateUrl); };
                panel.Children.Add(updates);
            }
            footer.Children.Add(new Button { Content = "Cancel", IsCancel = true });
            var save = new Button { Content = "Save settings", IsDefault = true };
            save.Click += delegate
            {
                int idleValue;
                bool idleValid = Int32.TryParse((idleMinutes.Text ?? "").Trim(), out idleValue) &&
                    idleValue >= DockSettings.MinIdleMinutes && idleValue <= DockSettings.MaxIdleMinutes;
                if (idle.IsChecked == true && !idleValid)
                {
                    MessageBox.Show(this, "Enter a whole number from 1 to 120 minutes for the anti-AFK interval.", "Dock settings");
                    idleMinutes.Focus();
                    return;
                }
                Choices.InteractiveGrid = grid.IsChecked == true; Choices.FitTabs = tabs.IsChecked == true;
                Choices.MinimizeToTray = tray.IsChecked == true;
                Choices.StartMinimized = minimized.IsChecked == true;
                Choices.NotifySessions = notify.IsChecked == true;
                Choices.StartupLayout = startupLayout.SelectedIndex > 0 ? names[startupLayout.SelectedIndex] : "";
                Choices.AntiAfkEnabled = idle.IsChecked == true;
                Choices.AntiAfkMinutes = idleValid ? idleValue : current.AntiAfkMinutes;
                Choices.AntiAfkClick = action.SelectedIndex == 1;
                Choices.PreviewFps = (int)fps.SelectedItem; Choices.PreviewHeight = (int)height.SelectedItem;
                Choices.PauseBackground = pause.IsChecked == true; Choices.ShowUsage = usage.IsChecked == true;
                Choices.GlobalKeys = shortcuts.IsChecked == true;
                for (int i = 0; i < fields.Length; i++) Choices.Bindings[i] = fields[i].Text.Trim();
                bool changeStartup = registered != (launch.IsChecked == true);
                try
                {
                    if (changeStartup) Startup.SetEnabled(!registered);
                    try { saveSettings(Choices); }
                    catch
                    {
                        if (changeStartup) Startup.SetEnabled(registered);
                        throw;
                    }
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not save settings"); return; }
                DialogResult = true;
            };
            footer.Children.Add(save);
        }

        private static StackPanel Section(Panel parent, string text)
        {
            var panel = new StackPanel();
            parent.Children.Add(new Border { Child = panel, Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 6, 10), CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(20, 40, 63)) });
            panel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromRgb(84, 230, 218)), Margin = new Thickness(0, 0, 0, 7) });
            return panel;
        }

        private static ComboBox NumberChoice(Panel panel, string label, int[] options, int selected)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            var choice = new ComboBox { ItemsSource = options, SelectedItem = selected, Width = 80 };
            DockPanel.SetDock(choice, Dock.Right); row.Children.Add(choice);
            row.Children.Add(new Label { Content = label, Target = choice, Foreground = Brushes.White });
            panel.Children.Add(row);
            return choice;
        }

        private static ComboBox Choice(Panel panel, string label, string[] options, int selected)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            var choice = new ComboBox { ItemsSource = options, SelectedIndex = selected, Width = 215 };
            DockPanel.SetDock(choice, Dock.Right); row.Children.Add(choice);
            row.Children.Add(new Label { Content = label, Target = choice, Foreground = Brushes.White });
            panel.Children.Add(row);
            return choice;
        }

        private static ComboBox MinutesChoice(Panel panel, string label, int selected)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            var choice = new ComboBox { IsEditable = true, ItemsSource = DockSettings.IdleIntervals,
                Text = selected.ToString(), Width = 80 };
            DockPanel.SetDock(choice, Dock.Right); row.Children.Add(choice);
            row.Children.Add(new Label { Content = label, Target = choice, Foreground = Brushes.White });
            panel.Children.Add(row);
            return choice;
        }

        private static CheckBox Option(string text, bool value)
        {
            return new CheckBox { Content = text, Foreground = Brushes.White, IsChecked = value,
                Padding = new Thickness(4, 0, 0, 0), Margin = new Thickness(0, 2, 0, 4) };
        }

        private void ChooseImage(object sender, RoutedEventArgs e)
        {
            var picker = new OpenFileDialog { Filter = "Background images|*.png;*.jpg;*.jpeg;*.bmp", Title = "Choose a background" };
            if (picker.ShowDialog(this) != true) return;
            try { Wallpaper = DockSettings.WallpaperBrush(picker.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not load image"); return; }
            characters.SelectedIndex = -1;
            Choices.Wallpaper = picker.FileName; UpdatePreview();
        }

        private void UpdatePreview()
        {
            preview.Background = Wallpaper;
            filename.Text = String.IsNullOrEmpty(Choices.Wallpaper) ? Choices.Character : System.IO.Path.GetFileName(Choices.Wallpaper);
        }
    }
}
