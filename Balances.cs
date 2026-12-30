using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DshWhale;

// Each row owns its in-flight request and last successful reading. Detached rows can
// never write into a replacement configuration after an edit or deletion.
sealed class BalanceState(Account account)
{
    public Account Account { get; } = account;
    public Reading? Last { get; private set; }
    public Reading Display { get; private set; } = new("等待查询", "—", "每 3 分钟自动刷新", "点击此卡片刷新");
    public string Stamp { get; private set; } = "";
    public bool Busy { get; private set; }
    public bool Active { get; private set; } = true;
    readonly CancellationTokenSource lifetime = new();

    public void Seed(Reading reading)
    {
        Last = Display = reading; Stamp = DateTime.Now.ToString("HH:mm");
    }
    public void Stop()
    {
        if (!Active) return;
        Active = false; lifetime.Cancel();
        if (!Busy) lifetime.Dispose();
    }
    public async Task Refresh(Func<Keys, CancellationToken, Task<Reading>> fetch, Action changed)
    {
        if (!Active || Busy) return;
        Busy = true;
        if (Last == null) Display = new("正在查询", "…", "正在连接查询接口", "此条目正在刷新");
        changed();
        try
        {
            var next = await fetch(Account.Keys, lifetime.Token);
            if (Active) Seed(next);
        }
        catch (Exception e)
        {
            if (!Active) return;
            var error = Usage.Error(e);
            Display = Last is { } last
                ? last with { Hint = "上次读数 · " + error, Warn = true, Detail = error + " · 上次成功 " + Stamp + "\n" + last.Detail }
                : new("未获取额度", "查询失败", error, error + "，请检查此条配置", null, true);
        }
        finally { Busy = false; if (Active) changed(); else lifetime.Dispose(); }
    }
}

public partial class Pet
{
    readonly List<BalanceState> balances = [];
    readonly Dictionary<string, (Border Card, TextBlock Name, TextBlock Label, TextBlock Amount, TextBlock Hint, TextBlock Stamp, Border Fill, Border Rail)> tiles = [];
    bool accountsLoaded;

    void LoadAccounts(Account[] accounts, string? verifiedId = null, Reading? verified = null)
    {
        var previous = balances.ToDictionary(b => b.Account.Id);
        balances.Clear();
        foreach (var account in accounts)
        {
            var state = previous.Remove(account.Id, out var old) && old.Account == account && account.Id != verifiedId ? old : new BalanceState(account);
            if (old != null && old != state) old.Stop();
            if (account.Id == verifiedId && verified != null) state.Seed(verified);
            balances.Add(state);
        }
        foreach (var old in previous.Values) old.Stop();
        accountsLoaded = true;
        tiles.Clear(); BalanceTiles.Children.Clear();
        foreach (var state in balances) AddTile(state);
        AccountScroll.Visibility = balances.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SingleCard.Visibility = balances.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        Card.Width = balances.Count > 0 ? 246 : 166;
        Card.Height = balances.Count > 0 ? Math.Min(4, balances.Count) * 87 + 9 : 68;
        if (balances.Count > 0) clock.Stop();
        else ShowClock();
        ApplyLayout(layout, true); DrawBalances();
    }

    void AddTile(BalanceState state)
    {
        var card = new Border { Height = 81, Padding = new Thickness(12, 7, 12, 6), Margin = new Thickness(4, 3, 4, 3), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
        var body = new Grid(); card.Child = body;
        TextBlock Text(double size, double top, bool right = false) => new()
        {
            FontSize = size, Margin = new Thickness(0, top, 0, 0), VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Stretch, TextTrimming = TextTrimming.CharacterEllipsis
        };
        var name = Text(11, 0); name.Margin = new Thickness(0, 0, 42, 0); name.FontWeight = FontWeights.SemiBold;
        var time = Text(10, 0, true);
        var label = Text(10, 18); label.Width = 83; label.HorizontalAlignment = HorizontalAlignment.Left;
        var amount = Text(20, 13, true); amount.FontWeight = FontWeights.SemiBold; amount.MaxWidth = 109;
        var hint = Text(10, 43);
        var rail = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(1) };
        var fill = new Border { Height = 2, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(1) };
        rail.SizeChanged += (_, _) => fill.Width = rail.ActualWidth * (state.Display.Fraction ?? 0);
        foreach (var child in new UIElement[] { name, time, label, amount, hint, rail, fill }) body.Children.Add(child);
        card.MouseLeftButtonDown += (_, e) => e.Handled = true;
        card.MouseLeftButtonUp += async (_, e) => { e.Handled = true; await RefreshOne(state); };
        BalanceTiles.Children.Add(card);
        tiles.Add(state.Account.Id, (card, name, label, amount, hint, time, fill, rail));
    }

    void DrawBalances()
    {
        foreach (var state in balances)
        {
            var tile = tiles[state.Account.Id]; var r = state.Display;
            tile.Card.Background = new LinearGradientBrush(Paint(skin.From).Color, Paint(skin.To).Color, 22);
            tile.Card.BorderBrush = Paint(skin.Light ? "#F4FFFFFF" : "#85A4CAFA");
            tile.Card.CornerRadius = new CornerRadius(skin.Id == "neon" ? 8 : 14);
            tile.Name.Text = state.Account.Name; tile.Stamp.Text = state.Busy ? "刷新中" : state.Stamp;
            tile.Label.Text = r.Label; tile.Amount.Text = r.Main; tile.Hint.Text = r.Hint;
            tile.Name.Foreground = tile.Label.Foreground = tile.Hint.Foreground = tile.Stamp.Foreground = Paint(skin.Sub);
            tile.Amount.Foreground = Paint(skin.Ink);
            tile.Amount.FontFamily = Amount.FontFamily;
            tile.Fill.Background = Paint(r.Warn ? (skin.Light ? "#D6481F" : "#FFAA64") : skin.Accent);
            tile.Rail.Background = Paint(skin.Light ? "#20053563" : "#30BDD4FF");
            tile.Fill.Width = tile.Rail.ActualWidth * (r.Fraction ?? 0);
            tile.Rail.Visibility = tile.Fill.Visibility = r.Fraction.HasValue ? Visibility.Visible : Visibility.Hidden;
            tile.Card.ToolTip = state.Account.Name + " · " + new Uri(state.Account.Keys.Endpoint).Host + "\n" + r.Detail + "\n点击刷新此条目 · 右键管理查询";
        }
        if (balances.Count > 0) Title = $"星潮 · {balances.Count} 项额度";
        Sync.IsEnabled = balances.Count == 0 || balances.Any(b => !b.Busy);
    }

    async Task RefreshOne(BalanceState state) => await state.Refresh((keys, token) => Usage.Fetch(keys, cancellation: token), DrawBalances);
}
