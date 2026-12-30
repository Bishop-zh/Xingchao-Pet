using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DshWhale;

public partial class Pet : Window
{
    static readonly string Dsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DeepSeek Harness", "DeepSeek Harness.exe");
    static readonly string EventName = @"Local\XingchaoPet_Show_v1";
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(3) };
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    Window? settings;
    string stamp = "";
    [STAThread]
    public static int Main(string[] args)
    {
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        if (args.Contains("--import-stdin")) return AccountImport.Run().GetAwaiter().GetResult();
        if (args.Contains("--desktop-test")) return TestWindows();
        if (args.Contains("--test")) { int test = Tests.Run(); return test == 0 ? TestSkins() : test; }
        if (args.Contains("--smoke")) return SmokeTest();
        if (args.Contains("--preview"))
        {
            var testApp = new Application();
            var w = new Pet(true); w.Left = -10000; w.Top = -10000; w.Show();
            w.Measure(new Size(w.Width, w.Height)); w.Arrange(new Rect(0, 0, w.Width, w.Height)); w.UpdateLayout();
            w.ApplyLayout(new()); w.Draw(Unbound); w.UpdateLayout(); Preview.Save(w, "onboarding.png");
            w.PreviewAccounts();
            w.LoadAccounts([]);
            w.PreviewAll(); w.Close();
            return 0;
        }
        if (args.Contains("--dsh") && !Process.GetProcessesByName("DeepSeek Harness").Any(p => p.MainWindowHandle != IntPtr.Zero)) Launch();
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, EventName, out bool created);
        if (!created) { if (!args.Contains("--from-dsh") && (!args.Contains("--dsh") || args.Contains("--configure"))) show.Set(); return 0; }
        Directory.CreateDirectory(Usage.Home);
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var pet = new Pet();
        if (args.Contains("--configure") && !File.Exists(Usage.Vault)) pet.ContentRendered += (_, _) => pet.Configure();
        var wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => pet.Dispatcher.BeginInvoke(() =>
        {
            pet.Restore(); _ = pet.Refresh();
        }), null, -1, false);
        app.Run(pet);
        wait.Unregister(null);
        return 0;
    }
    static Reading Unbound
    {
        get
        {
            var now = DateTime.Now;
            return new(now.ToString("M 月 d 日  dddd", System.Globalization.CultureInfo.GetCultureInfo("zh-CN")),
                now.ToString("HH:mm"), "滚轮换肤 · 右键设置", "本地时钟 · 点击设置可选的余额查询");
        }
    }
    void ShowClock()
    {
        stamp = ""; Title = "星潮 · 桌宠"; Draw(Unbound); clock.Start();
    }
    public Pet(bool preview = false)
    {
        InitializeComponent();
        previewOnly = preview;
        InitSkins();
        var screen = SystemParameters.WorkArea;
        Left = screen.Right - Width - 18; Top = screen.Bottom - Height - 45;
        if (!File.Exists(Dsh)) DshMenu.Visibility = Visibility.Collapsed;
        Mascot.MouseWheel += (_, e) => { var index = (Array.IndexOf(Themes, skin) + (e.Delta < 0 ? 1 : -1) + Themes.Length) % Themes.Length; ((MenuItem)Styles.Items[index]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); e.Handled = true; };
        if (preview) return;
        clock.Tick += (_, _) => { var next = Unbound; if (next != displayed) Draw(next); };
        timer.Tick += async (_, _) => await Refresh();
        Loaded += async (_, _) => { timer.Start(); await Refresh(); };
        InitDesktop();
    }
    static void Launch()
    {
        if (File.Exists(Dsh)) Process.Start(new ProcessStartInfo(Dsh) { WorkingDirectory = Path.GetDirectoryName(Dsh)!, UseShellExecute = true });
        else MessageBox.Show("找不到 DeepSeek Harness，请检查桌面版安装目录。");
    }
    void Draw(Reading r)
    {
        Label.Text = r.Label; Amount.Text = r.Main; Hint.Text = r.Hint; Stamp.Text = stamp;
        displayed = r;
        var color = Paint(r.Warn ? (skin.Light ? "#D6481F" : "#FFAA64") : skin.Accent);
        Dot.Fill = Fill.Background = color;
        Track.Visibility = r.Fraction.HasValue ? Visibility.Visible : Visibility.Hidden;
        Amount.FontSize = r.Main.StartsWith("$") || r.Main.StartsWith("¥") || r.Main.Contains(':') ? 22 : 17;
        Fill.Width = Track.Width * (r.Fraction ?? 0);
        Hint.ToolTip = Amount.ToolTip = r.Detail + (clock.IsEnabled || !File.Exists(Usage.Vault) ? "" : "\n点击刷新 · 右键菜单");
    }
    async Task Refresh()
    {
        try
        {
            if (!accountsLoaded) LoadAccounts(File.Exists(Usage.Vault) ? Usage.Load() : []);
        }
        catch (Exception e)
        {
            clock.Stop();
            Draw(new("配置读取失败", "请检查设置", Usage.Error(e), "右键打开余额查询设置以恢复", null, true));
            return;
        }
        if (balances.Count == 0) { ShowClock(); return; }
        await Task.WhenAll(balances.Where(b => b.Account.Visible).Select(RefreshOne).ToArray());
    }
    void RefreshClick(object s, RoutedEventArgs e) { if ((accountsLoaded && balances.Count == 0) || !File.Exists(Usage.Vault)) Configure(); else _ = Refresh(); }
    void AmountClick(object s, MouseButtonEventArgs e) => RefreshClick(s, e);
    void SettingsClick(object s, RoutedEventArgs e) => Configure();
    void LaunchClick(object s, RoutedEventArgs e) => Launch();
    void PinClick(object s, RoutedEventArgs e) => Topmost = ((MenuItem)s).IsChecked;
    void QuitClick(object s, RoutedEventArgs e) => Close();
    public void Configure()
    {
        if (settings != null) { settings.Activate(); return; }
        var dialog = new QuerySettings(this);
        settings = dialog;
        dialog.Closed += (_, _) => settings = null;
        dialog.Show();
    }
    internal void CommitAccounts(Account[] accounts, string? verifiedId = null, Reading? reading = null)
    {
        Usage.Save(accounts);
        LoadAccounts(accounts, verifiedId, reading);
    }
    internal void RefreshVisible() { if (!previewOnly) _ = Refresh(); }
}
