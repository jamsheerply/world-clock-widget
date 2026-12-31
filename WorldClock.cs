// World Clock: a small floating clock for Windows showing several time zones.
// One file, no packages. Build with build.cmd (uses the C# compiler that ships with Windows).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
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
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

class Clock
{
    public const string LocalId = "local";  // follows whatever time zone the PC is set to
    public string Label;
    public string ZoneId;
    public TextBlock Time, Day;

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

    static readonly string PositionPath = Path.Combine(Folder, "position.txt");  // "left|top", only once the clock has been dragged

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

    // Where the user dragged the clock to, or null for the default corner
    public static Point? Position
    {
        get
        {
            if (!File.Exists(PositionPath)) return null;
            var parts = File.ReadAllText(PositionPath).Split('|');
            double left, top;
            if (parts.Length == 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out left)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out top))
                return new Point(left, top);
            return null;
        }
        set
        {
            if (value == null) { if (File.Exists(PositionPath)) File.Delete(PositionPath); return; }
            Directory.CreateDirectory(Folder);
            File.WriteAllText(PositionPath, string.Format(CultureInfo.InvariantCulture, "{0}|{1}", value.Value.X, value.Value.Y));
        }
    }

    public static void Delete()
    {
        if (!Directory.Exists(Folder)) return;
        File.Delete(FilePath);
        File.Delete(PositionPath);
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

class ChooseClocksWindow : Window
{
    readonly ListBox list = new ListBox { Height = 130 };
    readonly TextBox label = new TextBox { Padding = new Thickness(4) };
    readonly ComboBox zones = new ComboBox { DisplayMemberPath = "DisplayName", IsTextSearchEnabled = true };

    public IEnumerable<Clock> Clocks { get { return list.Items.Cast<Clock>(); } }

    public ChooseClocksWindow(IEnumerable<Clock> clocks)
    {
        Title = "Choose clocks";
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

class ClockWindow : Window
{
    readonly Grid grid = new Grid();
    List<Clock> clocks;
    ChooseClocksWindow chooser;
    int lastMinute = -1;

    public ClockWindow()
    {
        Title = Program.Name;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Segoe UI");
        var layers = new Grid();
        layers.Children.Add(new Border { Background = Brush("#F01E2430"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 30, 10), Child = grid });
        layers.Children.Add(HideButton());
        Content = layers;

        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ShowClocks(Settings.Load());

        var menu = new ContextMenu();
        AddItem(menu, "Choose clocks...", ChooseClocks);
        AddItem(menu, "Hide clock", Hide);
        AddItem(menu, "Exit", Close);
        ContextMenu = menu;
        MouseLeftButtonDown += (s, e) =>
        {
            double left = Left, top = Top;
            DragMove();  // returns when the mouse button is released
            if (Left != left || Top != top) Settings.Position = new Point(Left, Top);
        };
        ContentRendered += (s, e) => PlaceClock();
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
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        for (int row = 0; row < clocks.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            Cell(row, 0, 13, "#B8C2D3", 70).Text = clocks[row].Label;
            clocks[row].Time = Cell(row, 1, 20, "#FFFFFF", 98);
            clocks[row].Day = Cell(row, 2, 12, "#B8C2D3", 52);
        }
        UpdateTimes();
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
        var utc = DateTime.UtcNow;
        if (utc.Minute != lastMinute)
        {
            lastMinute = utc.Minute;
            TimeZoneInfo.ClearCachedData();  // notice when the PC's own time zone changes, e.g. when travelling
        }
        foreach (var c in clocks)
        {
            var now = TimeZoneInfo.ConvertTimeFromUtc(utc, c.Zone);
            c.Time.Text = now.ToString("h:mm tt", CultureInfo.InvariantCulture);
            c.Day.Text = now.ToString("ddd d", CultureInfo.InvariantCulture);
        }
    }

    public void ShowClock() { Show(); WindowState = WindowState.Normal; Activate(); }

    public void ToggleClock() { if (IsVisible) Hide(); else ShowClock(); }

    void PlaceClock()
    {
        UpdateLayout();
        var saved = Settings.Position;
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // Ignore a saved place that is off screen, e.g. after unplugging a monitor
        if (saved != null && screens.Contains(new Rect(saved.Value, new Size(ActualWidth, ActualHeight))))
        {
            Left = saved.Value.X;
            Top = saved.Value.Y;
            return;
        }
        MoveToCorner();
    }

    public void ResetPosition() { Settings.Position = null; MoveToCorner(); }

    void MoveToCorner()
    {
        UpdateLayout();
        Left = SystemParameters.WorkArea.Right - ActualWidth - 16;
        Top = SystemParameters.WorkArea.Bottom - ActualHeight - 16;
    }

    public void ChooseClocks()
    {
        if (chooser != null) { chooser.Activate(); return; }
        chooser = new ChooseClocksWindow(clocks);
        try
        {
            if (chooser.ShowDialog() != true) return;
            var chosen = chooser.Clocks.ToList();
            Settings.Save(chosen);
            ShowClocks(chosen);
            ShowClock();
            PlaceClock();
        }
        finally { chooser = null; }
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

static class Program
{
    public const string Name = "World Clock";
    const string ShowSignal = @"Local\WorldClockShow", ExitSignal = @"Local\WorldClockExit";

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
                var w = new ClockWindow();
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

            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var window = new ClockWindow();

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show clock", null, (s, e) => window.ShowClock());
            menu.Items.Add("Hide clock", null, (s, e) => window.Hide());
            menu.Items.Add("Reset position", null, (s, e) => { window.ShowClock(); window.ResetPosition(); });
            menu.Items.Add("Choose clocks...", null, (s, e) => window.ChooseClocks());
            var autoStart = new Forms.ToolStripMenuItem("Open when I sign in");
            autoStart.Click += (s, e) => Installer.AutoStart = !Installer.AutoStart;
            if (Installer.RunningInstalled) menu.Items.Add(autoStart);
            menu.Opening += (s, e) => autoStart.Checked = Installer.AutoStart;
            menu.Items.Add("-");
            menu.Items.Add("Exit", null, (s, e) => window.Close());

            using (var icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("WorldClock.ico"))
            using (var tray = new Forms.NotifyIcon())
            {
                tray.Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize);
                tray.Text = Name;
                tray.ContextMenuStrip = menu;
                tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) window.ToggleClock(); };
                tray.Visible = true;

                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                timer.Tick += (s, e) =>
                {
                    window.UpdateTimes();
                    if (showSignal.WaitOne(0)) window.ShowClock();
                    if (exitSignal.WaitOne(0)) app.Shutdown();
                };
                timer.Start();
                if (!Settings.Exist) window.Dispatcher.BeginInvoke(new Action(window.ChooseClocks), DispatcherPriority.ApplicationIdle);
                app.Run(window);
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
