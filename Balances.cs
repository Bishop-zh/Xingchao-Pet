using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DshWhale;

// Each row owns its in-flight request and last successful reading. Detached rows can
// never write into a replacement configuration after an edit or deletion.
sealed class BalanceState(Account account)
{
    public Account Account { get; private set; } = account;
    public void UpdateVisibility(bool visible) => Account = Account with { Visible = visible };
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
        if (!Active || Busy || !Account.Visible) return;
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
            var state = previous.Remove(account.Id, out var old) && old.Account with { Visible = account.Visible } == account && account.Id != verifiedId ? old : new BalanceState(account);
            state.UpdateVisibility(account.Visible);
            if (old != null && old != state) old.Stop();
            if (account.Id == verifiedId && verified != null) state.Seed(verified);
            balances.Add(state);
        }
        foreach (var old in previous.Values) old.Stop();
        accountsLoaded = true;
        tiles.Clear(); BalanceTiles.Children.Clear();
        foreach (var state in balances.Where(b => b.Account.Visible)) AddTile(state);
        int count = tiles.Count;
        AccountScroll.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SingleCard.Visibility = count > 0 ? Visibility.Collapsed : Visibility.Visible;
        Card.Width = count > 0 ? 246 : 166;
        Card.Height = count > 0 ? Math.Min(4, count) * 87 + 9 : 68;
        if (count > 0) clock.Stop();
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
            if (!tiles.TryGetValue(state.Account.Id, out var tile)) continue;
            var r = state.Display;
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
        if (tiles.Count > 0) Title = $"星潮 · {tiles.Count} / {balances.Count} 项额度";
        Sync.IsEnabled = tiles.Count == 0 || balances.Any(b => b.Account.Visible && !b.Busy);
    }

    async Task RefreshOne(BalanceState state) => await state.Refresh((keys, token) => Usage.Fetch(keys, cancellation: token), DrawBalances);

    internal void SetAccountVisibility(string? id, bool visible, bool only = false)
    {
        var next = balances.Select(b => b.Account with { Visible = id == null || b.Account.Id == id ? visible : only ? false : b.Account.Visible }).ToArray();
        CommitAccounts(next);
        RefreshVisible();
    }
    void DisplayMenuOpened(object sender, RoutedEventArgs e)
    {
        if (e.Source != DisplayAccounts) return;
        DisplayAccounts.Items.Clear();
        void ActionItem(string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) =>
            {
                try { action(); }
                catch { MessageBox.Show("显示选择未能保存，请检查设置目录权限。", "星潮"); }
            };
            DisplayAccounts.Items.Add(item);
        }
        if (!accountsLoaded || balances.Count == 0) { ActionItem("添加额度查询…", Configure); return; }
        if (settings != null) { ActionItem("请在已打开的设置中选择显示条目…", () => settings.Activate()); return; }
        ActionItem("显示全部", () => SetAccountVisibility(null, true));
        ActionItem("全部隐藏，显示时钟", () => SetAccountVisibility(null, false));
        var only = new MenuItem { Header = "仅显示一项" };
        foreach (var state in balances)
        {
            var entry = new MenuItem { Header = state.Account.Name.Replace("_", "__") };
            entry.Click += (_, _) =>
            {
                try { SetAccountVisibility(state.Account.Id, true, true); }
                catch { MessageBox.Show("显示选择未能保存。", "星潮"); }
            };
            only.Items.Add(entry);
        }
        DisplayAccounts.Items.Add(only); DisplayAccounts.Items.Add(new Separator());
        foreach (var state in balances)
        {
            var item = new MenuItem { Header = state.Account.Name.Replace("_", "__"), IsCheckable = true, IsChecked = state.Account.Visible, StaysOpenOnClick = true };
            item.Click += (_, _) =>
            {
                try { SetAccountVisibility(state.Account.Id, item.IsChecked); }
                catch { item.IsChecked = state.Account.Visible; MessageBox.Show("显示选择未能保存。", "星潮"); }
            };
            DisplayAccounts.Items.Add(item);
        }
    }
}
