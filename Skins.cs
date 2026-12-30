using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DshWhale;

public partial class Pet
{
    record Skin(string Id, string Name, string From, string To, string Ink, string Sub, string Accent, bool Light = false);
    static readonly Skin[] Themes = [
        new("classic","蓝鲸 · 经典蓝白","#FFFFFF","#C3DDFF","#133963","#416488","#2963F1",true),
        new("rice","鲸鱼娘 · 开饭啦","#FFF9EC","#FFCF9F","#412F37","#804C39","#E05C26",true),
        new("ceramic","蓝鲸 · 3D 蓝瓷","#0E2748","#4A9CDD","#F7FBFF","#D0EBFF","#67F3DA"),
        new("plush","鲸鱼娘 · 绒绒午安","#FFF7FD","#D5C9FF","#39235D","#684F83","#8955BE",true),
        new("neon","蓝鲸 · 像素浪潮","#130F37","#6336AB","#B6FFF1","#DFD6FF","#39E8CA"),
        new("book","鲸鱼娘 · 月光绘本","#182041","#5955A6","#FFF1C4","#E6DEFF","#FFDA78"),
        new("lagoon","蓝鲸 · 3D 琉璃海","#F0FFF9","#80E0D6","#084846","#266360","#078A80",true),
        new("tide","蓝鲸 · 星夜鎏金","#0B1933","#344780","#FFF4D8","#C3D8F2","#FFE298")
    ];
    static string Pref = Path.Combine(Usage.Home, "skin.txt");
    Skin skin = Themes[0];
    Reading? displayed;
    static SolidColorBrush Paint(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    static ImageSource Picture(string id, int width)
    {
        if (id == "classic")
        {
            using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/classic.path")).Stream;
            using var reader = new StreamReader(stream);
            var pathData = reader.ReadToEnd(); var geo = Geometry.Parse(pathData);
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Brushes.White, null, Geometry.Parse(pathData.Split('z')[0] + "z")));
            group.Children.Add(new GeometryDrawing(Paint("#4169FC"), new Pen(Brushes.White, .1) { LineJoin = PenLineJoin.Round }, geo));
            var icon = new DrawingImage(group); icon.Freeze(); return icon;
        }
        var img = new BitmapImage(); img.BeginInit();
        img.UriSource = new Uri("pack://application:,,,/" + id + ".png"); img.DecodePixelWidth = width;
        img.CacheOption = BitmapCacheOption.OnLoad; img.EndInit(); img.Freeze(); return img;
    }
    void InitSkins()
    {
        string saved = "";
        try { if (File.Exists(Pref)) saved = File.ReadAllText(Pref).Trim(); } catch (IOException) { }
        foreach (var t in Themes)
        {
            var item = new MenuItem { Header = t.Name, Tag = t.Id, Icon = new Image { Source = Picture(t.Id, 64), Width = 24, Height = 24 } };
            item.Click += (_, _) => { ApplySkin(t); try { File.WriteAllText(Pref, t.Id); } catch (IOException) { } };
            Styles.Items.Add(item);
        }
        ApplySkin(Themes.FirstOrDefault(t => t.Id == saved) ?? Themes[1]);
    }
    void ApplySkin(Skin t)
    {
        skin = t;
        foreach (MenuItem item in Styles.Items) item.FontWeight = (string)item.Tag == t.Id ? FontWeights.Bold : FontWeights.Normal;
        PanelBg.Background = new LinearGradientBrush(Paint(t.From).Color, Paint(t.To).Color, 22);
        PanelBg.CornerRadius = new CornerRadius(t.Id == "neon" ? 8 : 16);
        PanelBg.BorderBrush = Paint(t.Light ? "#F4FFFFFF" : "#85A4CAFA");
        Sky.Opacity = t.Light ? .38 : .88;
        Art.Source = Picture(t.Id, 720);
        ApplyLayout(layout, IsLoaded);
        Label.Foreground = Hint.Foreground = Stamp.Foreground = Paint(t.Sub);
        Amount.Foreground = Paint(t.Ink);
        Amount.FontFamily = new FontFamily(t.Id == "neon" ? "Consolas, Microsoft YaHei UI" : "Segoe UI Variable Display, Microsoft YaHei UI");
        Rail.Background = Paint(t.Light ? "#20053563" : "#30BDD4FF");
        if (displayed != null) Draw(displayed);
        DrawBalances();
    }
    static int TestSkins()
    {
        var testApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Directory.CreateDirectory(Usage.Home);
        Pref = Path.Combine(Usage.Home, "test-selection.txt");
        try
        {
            var first = new Pet(true);
            first.Draw(Usage.Parse("""{"mode":"unrestricted","balance":3.47,"remaining":3.47}"""));
            if (first.Styles.Items.Count != 8) return 10;
            foreach (MenuItem item in first.Styles.Items)
            {
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if (first.skin.Id != (string)item.Tag || first.Art.Source == null || first.Label.Text != "账户总余额" || first.Amount.Text != "$3.47") return 11;
                var next = new Pet(true);
                if (next.skin.Id != first.skin.Id) return 12;
                next.Close();
            }
            int rc = CheckAppearance(first);
            if (rc == 0) rc = CheckAccounts(first);
            first.Close(); return rc;
        }
        finally { File.Delete(Pref); Directory.Delete(Usage.Home); }
    }
    static int CheckAppearance(Pet first)
    {
        string old = LayoutPrefs.FileName;
        LayoutPrefs.FileName = Path.Combine(Usage.Home, "test-layout.json");
        try
        {
            first.ShowActivated = false; first.Left = -8000; first.Top = -8000; first.Show();
            var pane = new Appearance(first);
            foreach (var option in new LayoutPrefs[] { new(100, 140, 0, true, 60), new(360, 75, 1, true, 200), new(230, 100, 2, true, 125), new(200, 110, 2, false, 150), new() })
            {
                pane.Set(option);
                if (first.layout != option || first.ToggleCard.IsChecked != option.Visible) return 20;
                option.Write();
                if (LayoutPrefs.Read() != option) return 21;
                foreach (var t in Themes)
                {
                    first.ApplySkin(t); first.UpdateLayout();
                    if (first.Card.IsVisible != option.Visible || double.IsNaN(System.Windows.Controls.Canvas.GetLeft(first.Card))) return 22;
                    if (first.Card.IsVisible && first.Card.TranslatePoint(new Point(first.Card.ActualWidth, first.Card.ActualHeight), first) is Point end &&
                       (end.Y > first.Height + 1 || end.X > first.Width + 1)) { Console.WriteLine($"{t.Id} {option} card={end}, window={first.Width},{first.Height}, actual={first.ActualWidth},{first.ActualHeight}, stage={first.Stage.ActualWidth},{first.Stage.ActualHeight}"); return 23; }
                }
            }
            pane.Close(); return TestLimits();
        }
        finally { File.Delete(LayoutPrefs.FileName); LayoutPrefs.FileName = old; }
    }
    void PreviewAll()
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Rows = 2, Background = Paint("#EAF2FF") };
        foreach (var t in Themes)
        {
            ApplySkin(t); stamp = ""; Draw(new("星潮  ·  桌宠", "18:36", t.Name, ""));
            UpdateLayout();
            var source = new RenderTargetBitmap((int)Math.Ceiling(Width * 2), (int)Math.Ceiling(Height * 2), 192, 192, PixelFormats.Pbgra32); source.Render(this);
            grid.Children.Add(new Image { Source = source, Width = Width, Height = Height, VerticalAlignment = VerticalAlignment.Bottom });
        }
        grid.Measure(new Size(1048, 632)); grid.Arrange(new Rect(0, 0, 1048, 632)); grid.UpdateLayout();
        Preview.Save(grid, "skins.png");
    }
}
