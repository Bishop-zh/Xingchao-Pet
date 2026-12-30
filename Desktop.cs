using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using R = System.Drawing.Rectangle;
using P = System.Drawing.Point;
using Microsoft.Win32;
namespace DshWhale;

public partial class Pet
{
    [StructLayout(LayoutKind.Sequential)] struct NativeBox { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out NativeBox rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    static IntPtr HandleOf(Window w) => new WindowInteropHelper(w).Handle;
    static R BoundsOf(Window w)
    {
        GetWindowRect(HandleOf(w), out var r); return R.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }
    R BoundsNow() => BoundsOf(this);
    static R Work(Window w) => Forms.Screen.FromHandle(HandleOf(w)).WorkingArea;
    static P Limit(R work, int x, int y, int w, int h) => new(
        Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - w)),
        Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - h)));
    static void Place(Window w, R area, int x, int y)
    {
        var r = BoundsOf(w);
        var p = Limit(area, x, y, r.Width, r.Height);
        if (p != r.Location) SetWindowPos(HandleOf(w), IntPtr.Zero, p.X, p.Y, 0, 0, 0x0015);
    }
    static double Fit(double requested, double w, double h, R region, double dpiX, double dpiY) =>
        Math.Min(requested, Math.Min((region.Width - 4) / (w * dpiX), (region.Height - 4) / (h * dpiY)));
    void ScaleForScreen()
    {
        var zoom = layout.Zoom / 100d;
        if (!previewOnly && IsLoaded)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            zoom = Fit(zoom, Stage.Width, Stage.Height, Work(this), dpi.DpiScaleX, dpi.DpiScaleY);
        }
        Stage.LayoutTransform = new ScaleTransform(zoom, zoom);
        Width = Math.Ceiling(Stage.Width * zoom); Height = Math.Ceiling(Stage.Height * zoom);
    }
    void Anchor(R before)
    {
        var region = Forms.Screen.FromRectangle(before).WorkingArea;
        UpdateLayout(); var now = BoundsNow();
        Place(this, region, before.X + (before.Width - now.Width) / 2, before.Bottom - now.Height);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => EnsureVisible(false));
    }
    internal void PlaceSettings(Window dialog)
    {
        var region = Work(this); var r = BoundsNow(); var a = BoundsOf(dialog);
        var x = r.Left - a.Width - 16;
        if (x < region.Left) x = r.Right + 16;
        Place(dialog, region, x, r.Top + (r.Height - a.Height) / 2);
    }
    bool dragging, closing;
    double grabX, grabY;
    Forms.NotifyIcon? tray;
    Forms.ContextMenuStrip? menu;
    System.Drawing.Icon? whale;
    string PxPath => Path.Combine(Usage.Home, "window-position.json");
    void SavePosition()
    {
        if (!IsVisible || previewOnly || closing) return;
        var r = BoundsNow(); var a = Work(this);
        var data = new[] { r.Left, r.Top, a.X, a.Y, a.Width, a.Height, r.Width, r.Height };
        try { File.WriteAllText(PxPath, System.Text.Json.JsonSerializer.Serialize(data)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    void RestorePosition()
    {
        try
        {
            if (File.Exists(PxPath))
            {
                var d = System.Text.Json.JsonSerializer.Deserialize<int[]>(File.ReadAllText(PxPath));
                if (d is { Length: 8 })
                {
                    var region = Forms.Screen.FromPoint(new P(d[0] + d[6] / 2, d[1] + d[7] / 2)).WorkingArea;
                    var win = BoundsNow();
                    var x = region.X + (int)((d[0] - d[2]) / (double)Math.Max(1, d[4] - d[6]) * Math.Max(0, region.Width - win.Width));
                    var y = region.Y + (int)((d[1] - d[3]) / (double)Math.Max(1, d[5] - d[7]) * Math.Max(0, region.Height - win.Height));
                    Place(this, region, x, y);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        EnsureVisible(false);
    }
    void EnsureVisible(bool rescale)
    {
        if (closing || !IsVisible || dragging) return;
        if (rescale) { ScaleForScreen(); UpdateLayout(); }
        var pos = BoundsNow(); Place(this, Work(this), pos.X, pos.Y);
    }
    void MonitorChanged(object? sender, EventArgs e)
    {
        if (!closing) Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { EnsureVisible(true); if (appearance?.IsVisible == true) PlaceSettings(appearance); });
    }
    void Restore()
    {
        if (!IsVisible) Show();
        WindowState = WindowState.Normal; EnsureVisible(true); Activate();
    }
    void ResetLocation(object? sender, RoutedEventArgs e)
    {
        Restore(); var work = Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea; var r = BoundsNow();
        Place(this, work, work.Right - r.Width - 12, work.Bottom - r.Height - 12); SavePosition();
    }
    void HideClick(object? sender, RoutedEventArgs e) { if (tray?.Visible == true) Hide(); }
    void ZoomTo(int value)
    {
        ApplyLayout(layout with { Zoom = Math.Clamp(value, 60, 200) }, true);
        PersistLayout();
    }
    void Larger(object s, RoutedEventArgs e) => ZoomTo(layout.Zoom + 10);
    void Smaller(object s, RoutedEventArgs e) => ZoomTo(layout.Zoom - 10);
    void NormalZoom(object s, RoutedEventArgs e) => ZoomTo(100);
    void StartTray()
    {
        if (tray != null) return;
        whale = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application;
        menu = new Forms.ContextMenuStrip();
        void Add(string name, Action call) => menu.Items.Add(name, null, (_, _) => Dispatcher.BeginInvoke(() => { if (!closing) call(); }));
        Add("显示 / 隐藏桌宠", () => { if (IsVisible) Hide(); else Restore(); });
        Add("外观设置…", () => AppearanceClick(this, new()));
        Add("移回屏幕右下角", () => ResetLocation(this, new()));
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("刷新余额", () => RefreshClick(this, new()));
        Add("余额查询设置…", Configure);
        if (File.Exists(Dsh)) Add("打开 DeepSeek Harness", Launch);
        Add("退出星潮", Close);
        tray = new Forms.NotifyIcon { Icon = whale, Text = "星潮 · 桌宠", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Dispatcher.BeginInvoke(() => { if (!closing) Restore(); }); };
    }
    void InitDesktop()
    {
        Loaded += (_, _) => { ScaleForScreen(); UpdateLayout(); RestorePosition(); StartTray(); };
        SystemEvents.DisplaySettingsChanged += MonitorChanged;
        SystemEvents.UserPreferenceChanged += MonitorChanged;
        DpiChanged += (_, _) => MonitorChanged(null, EventArgs.Empty);
        Closed += (_, _) =>
        {
            closing = true; timer.Stop(); clock.Stop();
            foreach (var state in balances) state.Stop();
            SystemEvents.DisplaySettingsChanged -= MonitorChanged; SystemEvents.UserPreferenceChanged -= MonitorChanged;
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            menu?.Dispose(); whale?.Dispose();
        };
        PreviewMouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { ZoomTo(layout.Zoom + Math.Sign(e.Delta) * 10); e.Handled = true; }
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { _ = Refresh(); return; }
            if (Amount.IsMouseOver || AccountScroll.IsMouseOver || e.ButtonState != MouseButtonState.Pressed) return;
            var p = Forms.Cursor.Position; var r = BoundsNow(); grabX = (p.X - r.X) / (double)r.Width; grabY = (p.Y - r.Y) / (double)r.Height;
            dragging = CaptureMouse(); e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (!dragging) return;
            if (e.LeftButton != MouseButtonState.Pressed) { ReleaseMouseCapture(); return; }
            var p = Forms.Cursor.Position; var r = BoundsNow();
            Place(this, Forms.Screen.FromPoint(p).WorkingArea, p.X - (int)(grabX * r.Width), p.Y - (int)(grabY * r.Height));
        };
        MouseLeftButtonUp += (_, _) => { if (dragging) ReleaseMouseCapture(); };
        LostMouseCapture += (_, _) => { if (!dragging) return; dragging = false; EnsureVisible(true); SavePosition(); };
    }
    static int TestWindows()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var pet = new Pet(true) { Left = 80, Top = 80, ShowActivated = false };
        pet.previewOnly = false;
        pet.Show(); pet.Draw(Unbound); pet.InitDesktop(); pet.StartTray();
        try
        {
            if (pet.tray?.Visible != true || pet.tray.Icon == null) return 40;
            pet.HideClick(pet, new()); if (pet.IsVisible) return 41;
            pet.Restore(); if (!pet.IsVisible) return 42;
            foreach (var p in new LayoutPrefs[] { new(360, 140, 1, true, 200), new(100, 75, 0, false, 60), new() })
            {
                pet.ApplyLayout(p, true); pet.UpdateLayout();
                var region = Work(pet);
                foreach (int x in new[] { region.Left - 900, region.Right + 900 })
                    foreach (int y in new[] { region.Top - 900, region.Bottom + 900 })
                    {
                        Place(pet, region, x, y);
                        if (!region.Contains(pet.BoundsNow())) return 43;
                    }
            }
            Console.WriteLine($"Desktop test: tray, hide/restore and 12 edge placements; DPI {VisualTreeHelper.GetDpi(pet).DpiScaleX}; area {Work(pet)}");
            return 0;
        }
        finally { pet.Close(); app.Shutdown(); }
    }
    static int TestLimits()
    {
        foreach (var region in new[] { new R(0, 0, 1920, 1040), new R(-1366, 0, 1366, 728), new R(1280, -2160, 3840, 2080), new R(30, 45, 640, 430) })
            foreach (double dpi in new[] { 1.0, 1.25, 1.5, 2, 2.5 })
                foreach (double target in new[] { .6, 1, 1.5, 2 })
                {
                    double ratio = Fit(target, 615, 482, region, dpi, dpi);
                    int w = (int)Math.Ceiling(Math.Ceiling(615 * ratio) * dpi), h = (int)Math.Ceiling(Math.Ceiling(482 * ratio) * dpi);
                    foreach (int x in new[] { -9000, 0, 1350, 9000 })
                        foreach (int y in new[] { -9000, 0, 720, 9000 })
                        {
                            var p = Limit(region, x, y, w, h);
                            if (!region.Contains(new R(p.X, p.Y, w, h))) return 31;
                        }
                }
        return 0;
    }
}
