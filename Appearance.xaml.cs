using System.Windows;
using System.Windows.Controls;
using System.Text.Json;
namespace DshWhale;

public record LayoutPrefs(int Size = 230, int Scale = 100, int Side = 0, bool Visible = true, int Zoom = 100)
{
    public static string FileName = Path.Combine(Usage.Home, "layout.json");
    public static LayoutPrefs Read()
    {
        try
        {
            var p = JsonSerializer.Deserialize<LayoutPrefs>(File.ReadAllText(FileName));
            if (p != null) return new(Math.Clamp(p.Size, 100, 360), Math.Clamp(p.Scale, 75, 140), Math.Clamp(p.Side, 0, 2), p.Visible, Math.Clamp(p.Zoom, 60, 200));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new();
    }
    public void Write()
    {
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
        File.Move(FileName + ".tmp", FileName, true);
    }
}
public partial class Appearance : Window
{
    internal LayoutPrefs Values => new((int)PetSize.Value, (int)CardScale.Value, Placement.SelectedIndex, ShowCard.IsChecked == true, (int)ZoomSize.Value);
    readonly Pet owner;
    readonly LayoutPrefs original;
    bool loading = false, commit = false;
    internal Appearance(Pet pet)
    {
        InitializeComponent(); owner = pet; original = pet.layout;
        Owner = pet; WindowStartupLocation = WindowStartupLocation.Manual;
        var screen = SystemParameters.WorkArea;
        Left = pet.Left - Width - 32 >= screen.Left ? pet.Left - Width - 32 : Math.Min(screen.Right - Width, pet.Left + pet.Width + 32);
        Top = Math.Clamp(pet.Top - 50, screen.Top, Math.Max(screen.Top, screen.Bottom - 435));
        ZoomSize.ValueChanged += (_, _) => Live();
        ContentRendered += (_, _) => owner.PlaceSettings(this);
        PetSize.ValueChanged += (_, _) => Live(); CardScale.ValueChanged += (_, _) => Live();
        Placement.SelectionChanged += (_, _) => Live(); ShowCard.Click += (_, _) => Live();
        Reset.Click += (_, _) => Set(new());
        Save.Click += (_, _) =>
        {
            if (!owner.PersistLayout()) return;
            commit = true; Close();
        };
        Closed += (_, _) => { if (!commit) owner.ApplyLayout(original, true); };
        Set(original);
    }
    internal void Set(LayoutPrefs p)
    {
        loading = true;
        ZoomSize.Value = p.Zoom; PetSize.Value = p.Size; CardScale.Value = p.Scale; Placement.SelectedIndex = p.Side; ShowCard.IsChecked = p.Visible;
        loading = false; Live();
    }
    void Live()
    {
        if (loading) return;
        var p = Values;
        ZoomValue.Text = p.Zoom + "%"; PetValue.Text = p.Size + " 像素"; CardValue.Text = p.Scale + "%";
        CardScale.IsEnabled = Placement.IsEnabled = p.Visible;
        owner.ApplyLayout(p, true);
    }
}
public partial class Pet
{
    internal LayoutPrefs layout = LayoutPrefs.Read();
    bool previewOnly;
    internal void ApplyLayout(LayoutPrefs p, bool anchor = false)
    {
        var before = anchor && !previewOnly && IsLoaded ? BoundsNow() : default;
        layout = p; ToggleCard.IsChecked = p.Visible;
        var k = p.Scale / 100d;
        double w = p.Size, h = Math.Round(w * (skin.Id switch { "classic" => .72, "ceramic" or "lagoon" => .76, "neon" => .79, _ => .97 }));
        double cw = p.Visible ? Math.Ceiling(Card.Width * k) : 0, ch = p.Visible ? Math.Ceiling(Card.Height * k) : 0;
        CardZoom.ScaleX = CardZoom.ScaleY = k;
        Card.Visibility = p.Visible ? Visibility.Visible : Visibility.Collapsed;
        double advance = p.Visible ? Math.Min(18, w * .085) : 0;
        double totalW = p.Side == 0 ? Math.Max(w, cw) : w + cw - advance;
        double totalH = p.Side == 0 ? h + ch - advance : Math.Max(h, ch);
        Stage.Width = totalW + 22; Stage.Height = totalH + 22;
        ScaleForScreen();
        double x = p.Side == 0 ? (totalW - w) / 2 : p.Side == 1 ? cw - advance : 0;
        double y = p.Side == 0 ? 0 : (totalH - h) / 2;
        double cx = p.Side == 0 ? (totalW - cw) / 2 : p.Side == 1 ? 0 : w - advance;
        double cy = p.Side == 0 ? h - advance : (totalH - ch) / 2;
        double ratio = skin.Id is "ceramic" or "lagoon" ? 1.08 : skin.Id == "neon" ? 1.065 : 1;
        Mascot.Width = w * ratio; Mascot.Height = skin.Id is "ceramic" or "lagoon" or "neon" ? w * ratio : h;
        Canvas.SetLeft(Mascot, Math.Round(11 + x + (w - Mascot.Width) / 2)); Canvas.SetTop(Mascot, Math.Round(11 + y + (h - Mascot.Height) / 2));
        Canvas.SetLeft(Card, Math.Round(11 + cx)); Canvas.SetTop(Card, Math.Round(11 + cy));
        if (before.Width > 0) Anchor(before);
    }
    Appearance? appearance;
    void AppearanceClick(object? s, RoutedEventArgs e)
    {
        if (appearance != null) { appearance.Activate(); return; }
        if (!IsVisible) Show();
        appearance = new Appearance(this);
        try { appearance.ShowDialog(); } finally { appearance = null; }
    }
    internal bool PersistLayout()
    {
        try { layout.Write(); SavePosition(); return true; }
        catch (Exception) { MessageBox.Show("无法保存外观，请检查本机目录是否可写。", "星潮"); return false; }
    }

    void ToggleCardClick(object s, RoutedEventArgs e)
    {
        ApplyLayout(layout with { Visible = ToggleCard.IsChecked }, true); PersistLayout();
    }
}
