// World Clock: a small floating clock for Windows showing several time zones.
// One file, no packages. Build with build.cmd (uses the C# compiler that ships with Windows).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("World Clock")]
[assembly: AssemblyProduct("World Clock")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

class Clock
{
    public const string LocalId = "local";  // follows whatever time zone the PC is set to
    public string Label;
    public string ZoneId;

    public TimeZoneInfo Zone
    {
        get { return ZoneId == LocalId ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(ZoneId); }
    }
    public override string ToString()
    {
        return Label + "   -   " + (ZoneId == LocalId ? "this PC's time zone" : Zone.DisplayName);
    }
}

static class Settings
{
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Program.Name);
    static readonly string FilePath = Path.Combine(Folder, "clocks.txt");  // one "label|time zone ID" per line

    static readonly string PositionPath = Path.Combine(Folder, "position.txt");  // one "left|top" per screen where the clock was dragged

    static readonly string ShowAgainPath = Path.Combine(Folder, "show-again-seconds.txt");
    static readonly string EveryScreenPath = Path.Combine(Folder, "every-screen.txt");  // "yes" or "no"
    static readonly string DatePath = Path.Combine(Folder, "date.txt");
    static readonly string NamesPath = Path.Combine(Folder, "names.txt");  // "yes" or "no"
    public const int MaxShowAgainSeconds = 24 * 60 * 60;

    // Seconds until a hidden clock comes back by itself; 0 means it stays hidden
    public static int ShowAgainSeconds
    {
        get
        {
            int seconds;
            if (File.Exists(ShowAgainPath) && int.TryParse(File.ReadAllText(ShowAgainPath), out seconds)
                && seconds >= 0 && seconds <= MaxShowAgainSeconds) return seconds;
            return 5 * 60;
        }
        set
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ShowAgainPath, value.ToString(CultureInfo.InvariantCulture));
        }
    }

    // What to show next to the time: a .NET date format, or "" for the time only
    public static readonly string[] DateFormats = { "", "ddd d", "ddd d MMM" };

    public static string DateFormat
    {
        get
        {
            string saved = File.Exists(DatePath) ? File.ReadAllText(DatePath).Trim() : "";
            return DateFormats.Contains(saved) ? saved : "";
        }
        set { Directory.CreateDirectory(Folder); File.WriteAllText(DatePath, value); }
    }

    public static bool ShowNames
    {
        get { return !File.Exists(NamesPath) || File.ReadAllText(NamesPath).Trim() != "no"; }
        set { Directory.CreateDirectory(Folder); File.WriteAllText(NamesPath, value ? "yes" : "no"); }
    }

    public static bool EveryScreen
    {
        get { return !File.Exists(EveryScreenPath) || File.ReadAllText(EveryScreenPath).Trim() != "no"; }
        set { Directory.CreateDirectory(Folder); File.WriteAllText(EveryScreenPath, value ? "yes" : "no"); }
    }

    public static bool Exist { get { return File.Exists(FilePath); } }

    public static List<Clock> Load()
    {
        var clocks = new List<Clock>();
        if (Exist)
            foreach (var line in File.ReadAllLines(FilePath))
            {
                int bar = line.LastIndexOf('|');
                if (bar < 1) continue;
                var clock = new Clock { Label = line.Substring(0, bar).Trim(), ZoneId = line.Substring(bar + 1).Trim() };
                try { var check = clock.Zone; clocks.Add(clock); }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }
        if (clocks.Count == 0)
        {
            clocks.Add(new Clock { Label = "Here", ZoneId = Clock.LocalId });
            clocks.Add(new Clock { Label = "UTC", ZoneId = "UTC" });
        }
        return clocks;
    }

    public static void Save(IEnumerable<Clock> clocks)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllLines(FilePath, clocks.Select(c => c.Label + "|" + c.ZoneId));
    }

    // Where the user dragged the clocks to. Each belongs to the screen it lies on.
    public static List<Point> Positions
    {
        get
        {
            var points = new List<Point>();
            if (!File.Exists(PositionPath)) return points;
            foreach (var line in File.ReadAllLines(PositionPath))
            {
                var parts = line.Split('|');
                double left, top;
                if (parts.Length == 2
                    && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out left)
                    && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out top))
                    points.Add(new Point(left, top));
            }
            return points;
        }
        set
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(PositionPath, value.Select(p => string.Format(CultureInfo.InvariantCulture, "{0}|{1}", p.X, p.Y)));
        }
    }

    public static void Delete()
    {
        if (!Directory.Exists(Folder)) return;
        File.Delete(FilePath);
        File.Delete(PositionPath);
        File.Delete(ShowAgainPath);
        File.Delete(EveryScreenPath);
        File.Delete(DatePath);
        File.Delete(NamesPath);
        if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
    }
}

// Installs for the current user only, so no administrator rights are needed.
static class Installer
{
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WorldClockWidget";
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Program.Name);
    static readonly string Exe = Path.Combine(Folder, "WorldClock.exe");
    static readonly string StartMenuLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Program.Name + ".lnk");
    static readonly string StartupLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Program.Name + ".lnk");

    static string ThisExe { get { return Assembly.GetExecutingAssembly().Location; } }
    public static bool RunningInstalled { get { return string.Equals(ThisExe, Exe, StringComparison.OrdinalIgnoreCase); } }

    public static bool AutoStart
    {
        get { return File.Exists(StartupLink); }
        set { if (value) CreateLink(StartupLink, ThisExe); else File.Delete(StartupLink); }
    }

    public static void Install()
    {
        bool firstInstall = !File.Exists(Exe);
        Program.StopRunningClock();
        Directory.CreateDirectory(Folder);
        File.Copy(ThisExe, Exe, true);
        CreateLink(StartMenuLink, Exe);
        if (firstInstall) CreateLink(StartupLink, Exe);  // an update keeps the user's own choice
        using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", Program.Name);
            key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
            key.SetValue("DisplayIcon", Exe);
            key.SetValue("Publisher", "jamsheerply");
            key.SetValue("InstallLocation", Folder);
            key.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
            key.SetValue("NoModify", 1);
            key.SetValue("NoRepair", 1);
        }
        Process.Start(Exe);
    }

    public static void Uninstall()
    {
        Program.StopRunningClock();
        File.Delete(StartMenuLink);
        File.Delete(StartupLink);
        Settings.Delete();
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        if (!RunningInstalled) return;
        // A running exe cannot delete itself, so a hidden command does it just after we exit
        Process.Start(new ProcessStartInfo("cmd.exe",
            "/c ping -n 3 127.0.0.1 >nul & del \"" + Exe + "\" & rmdir \"" + Folder + "\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    static void CreateLink(string link, string target)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic shortcut = shell.CreateShortcut(link);
        shortcut.TargetPath = target;
        shortcut.Arguments = "";
        shortcut.WorkingDirectory = Path.GetDirectoryName(target);
        shortcut.IconLocation = target + ",0";
        shortcut.Description = Program.Name;
        shortcut.WindowStyle = 1;
        shortcut.Save();
    }
}

class SettingsWindow : Window
{
    readonly ListBox list = new ListBox { Height = 130 };
    readonly TextBox label = new TextBox { Padding = new Thickness(4) };
    readonly ComboBox zones = new ComboBox { DisplayMemberPath = "DisplayName", IsTextSearchEnabled = true };

    readonly CheckBox showAgain = new CheckBox { Content = "Show the clock again after", VerticalAlignment = VerticalAlignment.Center };
    readonly TextBox amount = new TextBox { Width = 50, Padding = new Thickness(4), Margin = new Thickness(8, 0, 8, 0), TextAlignment = TextAlignment.Right };

    readonly ComboBox unit = new ComboBox { ItemsSource = new[] { "seconds", "minutes" }, MinWidth = 90, VerticalContentAlignment = VerticalAlignment.Center };

    readonly CheckBox everyScreen = new CheckBox { Content = "Show a clock on every screen" };

    // Same order as Settings.DateFormats
    readonly ComboBox date = new ComboBox { ItemsSource = new[] { "Time only", "Time and day (Thu 31)", "Time, day and month (Thu 31 Dec)" } };

    readonly CheckBox names = new CheckBox { Content = "Show names, for example India", Margin = new Thickness(0, 8, 0, 0) };

    public bool ShowNames { get { return names.IsChecked == true; } }
    public string DateFormat { get { return Settings.DateFormats[date.SelectedIndex]; } }
    public bool EveryScreen { get { return everyScreen.IsChecked == true; } }
    public int ShowAgainSeconds { get; private set; }
    public IEnumerable<Clock> Clocks { get { return list.Items.Cast<Clock>(); } }

    public SettingsWindow(IEnumerable<Clock> clocks)
    {
        Title = "World Clock settings";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        foreach (var c in clocks) list.Items.Add(new Clock { Label = c.Label, ZoneId = c.ZoneId });
        zones.ItemsSource = TimeZoneInfo.GetSystemTimeZones();

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(Caption("Your clocks", 0));
        panel.Children.Add(list);
        var edit = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        edit.Children.Add(Button("Move up", () => Move(-1)));
        edit.Children.Add(Button("Move down", () => Move(1)));
        edit.Children.Add(Button("Remove", () => { if (list.SelectedItem != null) list.Items.Remove(list.SelectedItem); }));
        panel.Children.Add(edit);

        panel.Children.Add(Caption("Add a time zone", 16));
        panel.Children.Add(zones);
        panel.Children.Add(Caption("Name to show, for example India or Mum", 8));
        panel.Children.Add(label);
        var add = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        add.Children.Add(Button("Add", AddClock));
        panel.Children.Add(add);

        date.SelectedIndex = Array.IndexOf(Settings.DateFormats, Settings.DateFormat);
        System.Windows.Automation.AutomationProperties.SetName(date, "What to show");
        panel.Children.Add(Caption("What to show", 16));
        panel.Children.Add(date);
        names.IsChecked = Settings.ShowNames;
        panel.Children.Add(names);
        panel.Children.Add(Caption("Point at the clock to see anything hidden here.", 6));

        int current = Settings.ShowAgainSeconds;
        showAgain.IsChecked = current > 0;
        if (current == 0) current = 5 * 60;
        bool wholeMinutes = current % 60 == 0;
        amount.Text = (wholeMinutes ? current / 60 : current).ToString(CultureInfo.InvariantCulture);
        unit.SelectedItem = wholeMinutes ? "minutes" : "seconds";
        System.Windows.Automation.AutomationProperties.SetName(amount, "Time");
        System.Windows.Automation.AutomationProperties.SetName(unit, "Unit");
        panel.Children.Add(Caption("When you hide the clock", 16));
        var again = new StackPanel { Orientation = Orientation.Horizontal };
        again.Children.Add(showAgain);
        foreach (var box in new Control[] { amount, unit })
        {
            box.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding("IsChecked") { Source = showAgain });
            again.Children.Add(box);
        }
        panel.Children.Add(again);

        everyScreen.IsChecked = Settings.EveryScreen;
        panel.Children.Add(Caption("If you have more than one screen", 16));
        panel.Children.Add(everyScreen);

        var bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var save = Button("Save", SaveAndClose);
        save.IsDefault = true;
        var cancel = Button("Cancel", Close);
        cancel.IsCancel = true;
        bottom.Children.Add(save);
        bottom.Children.Add(cancel);
        panel.Children.Add(bottom);
        Content = panel;
    }

    void AddClock()
    {
        var zone = zones.SelectedItem as TimeZoneInfo;
        if (zone == null) { MessageBox.Show(this, "Pick a time zone from the list first.", Title); return; }
        var name = label.Text.Trim();
        list.Items.Add(new Clock { Label = name == "" ? zone.StandardName : name, ZoneId = zone.Id });
        zones.SelectedItem = null;
        label.Clear();
    }

    void Move(int step)
    {
        int from = list.SelectedIndex, to = from + step;
        if (from < 0 || to < 0 || to >= list.Items.Count) return;
        var item = list.Items[from];
        list.Items.RemoveAt(from);
        list.Items.Insert(to, item);
        list.SelectedIndex = to;
    }

    void SaveAndClose()
    {
        if (zones.SelectedItem != null) AddClock();  // picked a zone but did not press Add
        if (list.Items.Count == 0) { MessageBox.Show(this, "Add at least one clock.", Title); return; }
        int wait = 0;
        if (showAgain.IsChecked == true)
        {
            int unitSeconds = (string)unit.SelectedItem == "minutes" ? 60 : 1;
            int most = Settings.MaxShowAgainSeconds / unitSeconds;
            if (!int.TryParse(amount.Text.Trim(), out wait) || wait < 1 || wait > most)
            {
                MessageBox.Show(this, "Enter a whole number of " + unit.SelectedItem + " from 1 to " + most + ".", Title);
                return;
            }
            wait *= unitSeconds;
        }
        ShowAgainSeconds = wait;
        DialogResult = true;
    }

    static TextBlock Caption(string text, double top)
    {
        return new TextBlock { Text = text, Margin = new Thickness(0, top, 0, 4) };
    }
    static Button Button(string text, Action click)
    {
        var b = new Button { Content = text, MinWidth = 80, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
        b.Click += (s, e) => click();
        return b;
    }
}

// One clock on one screen
class ClockWindow : Window
{
    readonly Grid grid = new Grid();
    readonly List<Rect> screens;  // the screens this clock may be on
    readonly Rect workArea;  // its usual screen without the taskbar
    readonly List<TextBlock> times = new List<TextBlock>(), days = new List<TextBlock>();
    List<Clock> clocks;
    string dateFormat;  // what is showing now; pointing at the clock shows everything
    bool showNames, expanded, dragging;
    double compactLeft, compactWidth;
    DateTime hiddenAt;

    public ClockWindow(List<Clock> clocks, List<Rect> screens, Rect workArea, Action openSettings, Action exit)
    {
        this.screens = screens;
        this.workArea = workArea;
        Title = Program.Name;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;  // never take the keyboard away from the app being used
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        MinWidth = SystemParameters.MinimumWindowWidth;  // Windows starts it at least this wide; keep it so
        grid.HorizontalAlignment = HorizontalAlignment.Center;
        FontFamily = new FontFamily("Segoe UI");
        var layers = new Grid();
        layers.Children.Add(new Border { Background = Brush("#F01E2430"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 30, 10), Child = grid });
        layers.Children.Add(HideButton());
        Content = layers;

        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ShowClocks(clocks);

        var menu = new ContextMenu();
        AddItem(menu, "Settings...", openSettings);
        AddItem(menu, "Hide clock", Hide);
        AddItem(menu, "Exit", exit);
        ContextMenu = menu;
        MouseLeftButtonDown += (s, e) =>
        {
            double left = Left, top = Top;
            dragging = true;
            DragMove();  // returns when the mouse button is released
            dragging = false;
            if (Left != left || Top != top) SavePlace();
            if (!IsMouseOver) Collapse();
        };
        MouseEnter += (s, e) => Expand();
        MouseLeave += (s, e) => Collapse();
        ContentRendered += (s, e) => PlaceClock();
        IsVisibleChanged += (s, e) => { if (!IsVisible) { hiddenAt = DateTime.UtcNow; Collapse(); } };
    }

    // Small button in the top right corner: one click gets the clock out of the way
    Button HideButton()
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        face.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        var text = new FrameworkElementFactory(typeof(ContentPresenter));
        text.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        face.AppendChild(text);

        var button = new Button
        {
            Content = "\u2715", FontSize = 11, Width = 22, Height = 22, Margin = new Thickness(0, 5, 5, 0), Focusable = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Foreground = Brush("#B8C2D3"), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Hide clock (click the tray icon to show it again)",
            Template = new ControlTemplate(typeof(Button)) { VisualTree = face }
        };
        System.Windows.Automation.AutomationProperties.SetName(button, "Hide clock");
        button.MouseEnter += (s, e) => button.Background = Brush("#40FFFFFF");
        button.MouseLeave += (s, e) => button.Background = Brushes.Transparent;
        button.Click += (s, e) => Hide();
        return button;
    }

    static void AddItem(ContextMenu menu, string text, Action click)
    {
        var item = new MenuItem { Header = text };
        item.Click += (s, e) => click();
        menu.Items.Add(item);
    }

    void ShowClocks(List<Clock> newClocks)
    {
        clocks = newClocks;
        dateFormat = expanded ? Settings.DateFormats.Last() : Settings.DateFormat;
        showNames = expanded || Settings.ShowNames;
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        times.Clear();
        days.Clear();
        for (int row = 0; row < clocks.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            if (showNames) Cell(row, 0, 13, "#B8C2D3", 70).Text = clocks[row].Label;
            times.Add(Cell(row, 1, 20, "#FFFFFF", showNames ? 98 : 0));
            if (dateFormat != "") days.Add(Cell(row, 2, 12, "#B8C2D3", dateFormat == "ddd d" ? 52 : 82));
        }
        UpdateTimes();
    }

    // While the mouse is on the clock, show the names and dates that Settings hides.
    // It grows to the left, so the hide button stays where it was.
    void Expand()
    {
        if (expanded || dragging || (showNames && dateFormat == Settings.DateFormats.Last())) return;
        compactLeft = Left;
        compactWidth = ActualWidth;
        expanded = true;
        ShowClocks(clocks);
        UpdateLayout();
        MoveInside(CurrentScreen(), new Point(compactLeft + compactWidth - ActualWidth, Top));
    }

    void Collapse()
    {
        if (!expanded || dragging) return;
        expanded = false;
        ShowClocks(clocks);
        UpdateLayout();
        Left = compactLeft;
    }

    TextBlock Cell(int row, int column, double size, string color, double minWidth)
    {
        var t = new TextBlock
        {
            FontSize = size, Foreground = Brush(color), MinWidth = minWidth, Margin = new Thickness(0, 3, 0, 3),
            VerticalAlignment = VerticalAlignment.Center, TextAlignment = column == 0 ? TextAlignment.Left : TextAlignment.Right
        };
        Grid.SetRow(t, row);
        Grid.SetColumn(t, column);
        grid.Children.Add(t);
        return t;
    }

    static Brush Brush(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }

    public void UpdateTimes()
    {
        for (int i = 0; i < times.Count; i++)
        {
            var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, clocks[i].Zone);
            times[i].Text = now.ToString("h:mm tt", CultureInfo.InvariantCulture);
            if (dateFormat != "") days[i].Text = now.ToString(dateFormat, CultureInfo.InvariantCulture);
        }
    }

    // Brings a hidden clock back once the chosen time has passed; 0 means never
    public void ShowAgainIfDue(int seconds)
    {
        if (!IsVisible && seconds > 0 && DateTime.UtcNow - hiddenAt >= TimeSpan.FromSeconds(seconds)) Show();
    }

    // Puts the clock where it was last dragged to, or else in the corner.
    // A saved place on a screen that is no longer connected is ignored.
    public void PlaceClock()
    {
        UpdateLayout();
        var saved = Settings.Positions.Where(p => screens.Any(s => s.Contains(p))).ToList();
        if (saved.Count > 0)
        {
            MoveInside(screens.First(s => s.Contains(saved.Last())), saved.Last());
            return;
        }
        Left = workArea.Right - ActualWidth - 16;
        Top = workArea.Bottom - ActualHeight - 16;
    }

    void SavePlace()
    {
        MoveInside(CurrentScreen(), new Point(Left, Top));
        if (expanded) compactLeft = Left + ActualWidth - compactWidth;
        var places = Settings.Positions;
        places.RemoveAll(p => screens.Any(s => s.Contains(p)));
        places.Add(new Point(expanded ? compactLeft : Left, Top));
        Settings.Positions = places;
    }

    Rect CurrentScreen()
    {
        var middle = new Point(Left + ActualWidth / 2, Top + ActualHeight / 2);
        return screens.Where(s => s.Contains(middle)).DefaultIfEmpty(screens[0]).First();
    }

    // Keeps the whole clock visible on the screen
    void MoveInside(Rect screen, Point place)
    {
        Left = Math.Max(screen.Left, Math.Min(place.X, screen.Right - ActualWidth));
        Top = Math.Max(screen.Top, Math.Min(place.Y, screen.Bottom - ActualHeight));
    }

    public void SavePicture(string path)
    {
        var bmp = new RenderTargetBitmap((int)(ActualWidth * 2), (int)(ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(this);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using (var file = File.Create(path)) png.Save(file);
    }
}

// All the clocks together: one per screen, plus what the tray menu does
class ClockGroup
{
    readonly Action exit;
    readonly List<ClockWindow> windows = new List<ClockWindow>();
    List<Clock> clocks = Settings.Load();
    int showAgainSeconds = Settings.ShowAgainSeconds;
    bool everyScreen = Settings.EveryScreen;
    SettingsWindow settings;
    string screenLayout;
    int lastMinute = -1;

    public ClockGroup(Action exit)
    {
        this.exit = exit;
        OpenWindows();
    }

    // Windows Forms gives screens in pixels, WPF windows use units scaled by the main screen
    static Rect Scaled(System.Drawing.Rectangle r)
    {
        double scale = Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth;
        return new Rect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale);
    }

    static string ScreenLayout()
    {
        return string.Join(";", Forms.Screen.AllScreens.Select(s => s.Bounds + "/" + s.WorkingArea));
    }

    public static ClockWindow MainScreenClock(List<Clock> clocks, Action openSettings, Action exit)
    {
        var anywhere = Forms.Screen.AllScreens.Select(s => Scaled(s.Bounds)).ToList();
        return new ClockWindow(clocks, anywhere, SystemParameters.WorkArea, openSettings, exit);
    }

    void OpenWindows()
    {
        foreach (var w in windows) w.Close();
        windows.Clear();
        screenLayout = ScreenLayout();
        if (everyScreen)
            foreach (var screen in Forms.Screen.AllScreens)
                windows.Add(new ClockWindow(clocks, new List<Rect> { Scaled(screen.Bounds) }, Scaled(screen.WorkingArea), OpenSettings, exit));
        else
            windows.Add(MainScreenClock(clocks, OpenSettings, exit));
        ShowAll();
    }

    public void ShowAll() { foreach (var w in windows) w.Show(); }
    public void HideAll() { foreach (var w in windows) w.Hide(); }
    public void Toggle() { if (windows.Any(w => w.IsVisible)) HideAll(); else ShowAll(); }

    public void ResetPositions()
    {
        Settings.Positions = new List<Point>();
        ShowAll();
        foreach (var w in windows) w.PlaceClock();
    }

    // Called every second
    public void Tick()
    {
        int minute = DateTime.UtcNow.Minute;
        if (minute != lastMinute)
        {
            lastMinute = minute;
            TimeZoneInfo.ClearCachedData();  // notice when the PC's own time zone changes, e.g. when travelling
        }
        if (settings == null && ScreenLayout() != screenLayout) OpenWindows();  // screen plugged in, removed or rearranged
        foreach (var w in windows)
        {
            w.UpdateTimes();
            w.ShowAgainIfDue(showAgainSeconds);
        }
    }

    public void OpenSettings()
    {
        if (settings != null) { settings.Activate(); return; }
        settings = new SettingsWindow(clocks);
        try
        {
            if (settings.ShowDialog() != true) return;
            clocks = settings.Clocks.ToList();
            Settings.Save(clocks);
            Settings.ShowAgainSeconds = showAgainSeconds = settings.ShowAgainSeconds;
            Settings.ShowNames = settings.ShowNames;
            Settings.DateFormat = settings.DateFormat;
            Settings.EveryScreen = everyScreen = settings.EveryScreen;
            OpenWindows();
        }
        finally { settings = null; }
    }
}

static class Program
{
    public const string Name = "World Clock";
    const string ShowSignal = @"Local\WorldClockShow", ExitSignal = @"Local\WorldClockExit";

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [STAThread]
    static int Main(string[] args)
    {
        string option = args.Length > 0 ? args[0] : "";
        try
        {
            if (option == "--install") { Installer.Install(); return 0; }
            if (option == "--uninstall") { Installer.Uninstall(); return 0; }
            if (option == "--picture" && args.Length > 1)
            {
                var w = ClockGroup.MainScreenClock(Settings.Load(), null, null);
                w.ContentRendered += (s, e) => { w.SavePicture(args[1]); w.Close(); };
                w.ShowDialog();
                return 0;
            }
            if (option != "--run" && !Installer.RunningInstalled)
            {
                var answer = MessageBox.Show(
                    "Install World Clock on this PC?\n\n" +
                    "Yes: install it for you, add it to the Start menu and open it when you sign in.\n" +
                    "No: just run it now without installing.",
                    Name, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (answer == MessageBoxResult.Yes) { Installer.Install(); return 0; }
                if (answer != MessageBoxResult.No) return 0;
            }
            Run();
            // Everything is saved and the tray icon is gone. End here rather than through the normal .NET
            // shutdown, where a late window message can crash the process (0xC0020001, seen on exit).
            TerminateProcess(GetCurrentProcess(), 0);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Name, MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }

    static void Run()
    {
        // Only one clock at a time: a second start just shows the one already running
        bool isFirst;
        using (var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignal, out isFirst))
        using (var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ExitSignal))
        {
            if (!isFirst) { showSignal.Set(); return; }

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var group = new ClockGroup(app.Shutdown);

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show clock", null, (s, e) => group.ShowAll());
            menu.Items.Add("Hide clock", null, (s, e) => group.HideAll());
            menu.Items.Add("Reset position", null, (s, e) => group.ResetPositions());
            menu.Items.Add("Settings...", null, (s, e) => group.OpenSettings());
            var autoStart = new Forms.ToolStripMenuItem("Open when I sign in");
            autoStart.Click += (s, e) => Installer.AutoStart = !Installer.AutoStart;
            if (Installer.RunningInstalled) menu.Items.Add(autoStart);
            menu.Opening += (s, e) => autoStart.Checked = Installer.AutoStart;
            menu.Items.Add("-");
            menu.Items.Add("Exit", null, (s, e) => app.Shutdown());

            using (var icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("WorldClock.ico"))
            using (var tray = new Forms.NotifyIcon())
            {
                tray.Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize);
                tray.Text = Name;
                tray.ContextMenuStrip = menu;
                tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) group.Toggle(); };
                tray.Visible = true;

                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                timer.Tick += (s, e) =>
                {
                    group.Tick();
                    if (showSignal.WaitOne(0)) group.ShowAll();
                    if (exitSignal.WaitOne(0)) app.Shutdown();
                };
                timer.Start();
                if (!Settings.Exist) app.Dispatcher.BeginInvoke(new Action(group.OpenSettings), DispatcherPriority.ApplicationIdle);
                app.Run();
                tray.Visible = false;
            }
        }
    }

    // Used before installing or uninstalling, so the exe file is not in use
    public static void StopRunningClock()
    {
        EventWaitHandle signal;
        if (EventWaitHandle.TryOpenExisting(ExitSignal, out signal)) using (signal) signal.Set();
        for (int i = 0; i < 40; i++)
        {
            if (!EventWaitHandle.TryOpenExisting(ShowSignal, out signal)) { Thread.Sleep(300); return; }
            signal.Dispose();
            Thread.Sleep(250);
        }
        throw new InvalidOperationException("World Clock is still running. Exit it from the tray icon, then try again.");
    }
}
