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
    bool refreshing;
    Window? settings;
    int revision;
    Reading? last;
    string stamp = "";
    [STAThread]
    public static int Main(string[] args)
    {
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
        if (args.Contains("--desktop-test")) return TestWindows();
        if (args.Contains("--test")) { int test = Tests.Run(); return test == 0 ? TestSkins() : test; }
        if (args.Contains("--smoke")) return SmokeTest();
        if (args.Contains("--preview"))
        {
            var testApp = new Application();
            var w = new Pet(true); w.Left = -10000; w.Top = -10000; w.Show();
            w.Measure(new Size(w.Width, w.Height)); w.Arrange(new Rect(0, 0, w.Width, w.Height)); w.UpdateLayout();
            w.ApplyLayout(new()); w.Draw(Unbound); w.UpdateLayout(); Preview.Save(w, "onboarding.png");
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
        last = null; stamp = ""; Title = "星潮 · 桌宠"; Draw(Unbound); clock.Start();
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
        Amount.FontSize = r.Main.StartsWith("$") || r.Main.Contains(':') ? 22 : 17;
        Fill.Width = Track.Width * (r.Fraction ?? 0);
        Hint.ToolTip = Amount.ToolTip = r.Detail + (clock.IsEnabled || !File.Exists(Usage.Vault) ? "" : "\n点击刷新 · 右键菜单");
    }
    async Task Refresh()
    {
        if (refreshing) return;
        if (!File.Exists(Usage.Vault))
        {
            ShowClock(); return;
        }
        clock.Stop();
        refreshing = true; Sync.IsEnabled = false;
        int current = revision;
        try
        {
            if (last == null) Amount.Text = "正在查询";
            var r = await Usage.Fetch(Usage.Load());
            if (current == revision) Success(r);
        }
        catch (Exception e)
        {
            if (current != revision) return;
            string msg = Usage.Error(e);
            if (last != null) Draw(last with { Label = "上次读数", Hint = msg, Warn = true, Detail = msg + " · 上次成功 " + stamp + "\n" + last.Detail });
            else Draw(new("未获取额度", "查询失败", msg, msg + "，请检查绑定", null, true));
        }
        finally { refreshing = false; Sync.IsEnabled = true; }
    }
    void Success(Reading r) { clock.Stop(); Title = "星潮 · " + r.Label; stamp = DateTime.Now.ToString("HH:mm"); last = r; Draw(r); }
    void RefreshClick(object s, RoutedEventArgs e) { if (!File.Exists(Usage.Vault)) Configure(); else _ = Refresh(); }
    void AmountClick(object s, MouseButtonEventArgs e) => RefreshClick(s, e);
    void SettingsClick(object s, RoutedEventArgs e) => Configure();
    void LaunchClick(object s, RoutedEventArgs e) => Launch();
    void PinClick(object s, RoutedEventArgs e) => Topmost = ((MenuItem)s).IsChecked;
    void QuitClick(object s, RoutedEventArgs e) => Close();
    public void Configure()
    {
        if (settings != null) { settings.Activate(); return; }
        var dialog = new Window
        {
            Title = "星潮  ·  余额查询",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Owner = this,
            ShowInTaskbar = true,
            Background = Brushes.White,
            FontFamily = FontFamily,
            Foreground = new SolidColorBrush(Color.FromRgb(24, 47, 76))
        };
        settings = dialog;
        var stack = new StackPanel { Margin = new Thickness(25, 21, 25, 20) }; dialog.Content = stack;
        TextBlock Line(string msg, int size, int margin)
        {
            var t = new TextBlock { Text = msg, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, margin, 0, 0) };
            stack.Children.Add(t); return t;
        }
        Line("余额查询（可选）", 20, 0).FontWeight = FontWeights.Bold;
        Line("不配置时显示本地时钟。绑定后每 3 分钟刷新一次。", 13, 8);
        Line("完整查询地址（HTTPS GET）", 13, 16).FontWeight = FontWeights.SemiBold;
        var endpoint = new TextBox { Height = 36, Padding = new Thickness(9, 7, 9, 4), MaxLength = 2048, FontSize = 14, Margin = new Thickness(0, 6, 0, 0) };
        stack.Children.Add(endpoint);
        if (File.Exists(Usage.Vault))
        {
            try { endpoint.Text = Usage.Load().Endpoint; } catch { /* Allow rebinding a damaged settings file. */ }
        }
        Line("API Key（每次保存都需重新填写）", 13, 14).FontWeight = FontWeights.SemiBold;
        var key = new PasswordBox { Height = 36, Padding = new Thickness(9, 7, 9, 4), MaxLength = 4096, FontSize = 14, Margin = new Thickness(0, 6, 0, 0) };
        stack.Children.Add(key);
        Line("钱包查询 Key（可选）", 13, 14).FontWeight = FontWeights.SemiBold;
        var wallet = new PasswordBox { Height = 36, Padding = new Thickness(9, 7, 9, 4), MaxLength = 4096, FontSize = 14, Margin = new Thickness(0, 6, 0, 0) };
        stack.Children.Add(wallet);
        Line("先用当前 Key 查询。若只返回 Key 额度，可在第二栏填写同一账户下已有的、能返回钱包余额的 Key。留空不使用第二把 Key。", 12, 8);
        var msg = Line("请确认地址可信，建议使用只读密钥。", 12, 8);
        Line("密钥仅发往上方地址，不跟随重定向。验证成功后，地址和密钥将使用当前 Windows 账户加密保存。", 12, 12).Foreground = Brushes.SlateGray;
        var row = new DockPanel { Margin = new Thickness(0, 20, 0, 0), LastChildFill = false }; stack.Children.Add(row);
        var submit = new Button { Content = "验证并保存", IsDefault = true, Width = 124, Height = 36, Foreground = Brushes.White, Background = Brushes.RoyalBlue, BorderThickness = new Thickness(0) };
        DockPanel.SetDock(submit, Dock.Right); row.Children.Add(submit);
        var forget = new Button { Content = "解除绑定", Width = 88, Height = 36, Visibility = File.Exists(Usage.Vault) ? Visibility.Visible : Visibility.Collapsed };
        row.Children.Add(forget);
        forget.Click += (_, _) =>
        {
            try { File.Delete(Usage.Vault + ".new"); File.Delete(Usage.Vault); revision++; ShowClock(); dialog.Close(); }
            catch { msg.Text = "无法移除绑定，请检查文件权限。"; }
        };
        submit.Click += async (_, _) =>
        {
            if (!submit.IsEnabled) return;
            var value = key.Password.Trim();
            submit.IsEnabled = forget.IsEnabled = wallet.IsEnabled = key.IsEnabled = endpoint.IsEnabled = false; msg.Text = "正在验证查询接口…";
            try
            {
                var pair = new Keys(endpoint.Text.Trim(), value, wallet.Password.Trim());
                var r = await Usage.Fetch(pair, true);
                if (settings != dialog) return;
                Usage.Save(pair); revision++; Success(r); dialog.Close();
            }
            catch (Exception ex)
            {
                msg.Text = Usage.Error(ex) + "，未保存。"; msg.Foreground = Brushes.IndianRed;
                submit.IsEnabled = forget.IsEnabled = wallet.IsEnabled = key.IsEnabled = endpoint.IsEnabled = true;
            }
        };
        dialog.Closed += (_, _) => { key.Clear(); wallet.Clear(); settings = null; };
        dialog.ContentRendered += (_, _) => { if (endpoint.Text.Length == 0) endpoint.Focus(); else key.Focus(); };
        dialog.Show();
    }
}
