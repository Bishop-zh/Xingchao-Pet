using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DshWhale;

static class AccountEditor
{
    public static Account Build(Account? original, string name, string endpoint, string primary, string wallet, bool removeWallet)
    {
        var uri = Usage.ValidateEndpoint(endpoint.Trim());
        bool changed = original != null && !string.Equals(uri.AbsoluteUri, Usage.ValidateEndpoint(original.Keys.Endpoint).AbsoluteUri, StringComparison.Ordinal);
        if (changed && (string.IsNullOrWhiteSpace(primary) || !removeWallet && !string.IsNullOrEmpty(original!.Keys.Wallet) && string.IsNullOrWhiteSpace(wallet)))
            throw new InvalidOperationException("更换地址需重新填写密钥");
        var keys = new Keys(uri.AbsoluteUri,
            string.IsNullOrWhiteSpace(primary) ? original?.Keys.Primary ?? "" : primary.Trim(),
            removeWallet ? "" : string.IsNullOrWhiteSpace(wallet) ? original?.Keys.Wallet ?? "" : wallet.Trim());
        var result = new Account(original?.Id ?? Guid.NewGuid().ToString("N"), name.Trim(), keys, original?.Visible ?? true);
        Usage.ValidateAccounts([result]);
        return result;
    }
}

sealed class QuerySettings : Window
{
    readonly Pet pet;
    readonly List<Account> accounts = [];
    readonly ListBox list = new() { MinHeight = 90, BorderBrush = Brushes.LightSteelBlue };
    readonly TextBox name = Input(32), endpoint = Input(2048);
    readonly PasswordBox primary = Secret(), wallet = Secret();
    readonly CheckBox removeWallet = new() { Content = "移除此条目的钱包查询 Key", Margin = new Thickness(0, 8, 0, 0) };
    readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), MinHeight = 38, FontSize = 12 };
    readonly StackPanel editor = new();
    readonly Button add = Button("＋ 新增"), delete = Button("删除"), up = Button("上移"), down = Button("下移"), save = Button("验证并保存"), reset = Button("重置损坏配置");
    readonly CancellationTokenSource lifetime = new();
    Account? selected;
    bool busy, closed, damaged;

    static TextBox Input(int max) => new() { MaxLength = max, Height = 35, FontSize = 13, Padding = new Thickness(8, 6, 8, 4), Margin = new Thickness(0, 5, 0, 0) };
    static PasswordBox Secret() => new() { MaxLength = 4096, Height = 35, FontSize = 13, Padding = new Thickness(8, 6, 8, 4), Margin = new Thickness(0, 5, 0, 0) };
    static Button Button(string label) => new() { Content = label, MinWidth = 60, Height = 32, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0, 0, 6, 0) };
    static TextBlock Text(string text, double size = 12) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    void Field(string label, Control input) { editor.Children.Add(Text(label, 13)); editor.Children.Add(input); }

    internal QuerySettings(Pet owner, Account[]? previewAccounts = null)
    {
        pet = owner; Owner = owner; Title = "星潮 · 多站点 / 多 Key 额度";
        Width = Math.Min(780, SystemParameters.WorkArea.Width - 24);
        Height = Math.Min(650, SystemParameters.WorkArea.Height - 24);
        MinWidth = Math.Min(600, Width); MinHeight = Math.Min(420, Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.White; Foreground = new SolidColorBrush(Color.FromRgb(24, 47, 76)); FontFamily = owner.FontFamily;
        var root = new DockPanel { Margin = new Thickness(22) }; Content = root;
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        heading.Children.Add(Text("同时关注每一份额度", 22));
        heading.Children.Add(Text($"勾选左侧条目即可选择显示哪些额度（立即保存，无需重新验证）。最多 {Usage.MaxAccounts} 条；未勾选的条目保留配置，暂停自动查询。"));
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var columns = new Grid(); columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(215) }); columns.ColumnDefinitions.Add(new ColumnDefinition()); root.Children.Add(columns);
        var left = new DockPanel { Margin = new Thickness(0, 0, 18, 0) }; columns.Children.Add(left);
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; actions.Children.Add(add); actions.Children.Add(delete); DockPanel.SetDock(actions, Dock.Top); left.Children.Add(actions);
        var order = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; order.Children.Add(up); order.Children.Add(down); DockPanel.SetDock(order, Dock.Bottom); left.Children.Add(order); left.Children.Add(list);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = editor, Padding = new Thickness(0, 0, 10, 0) }; Grid.SetColumn(scroll, 1); columns.Children.Add(scroll);
        Field("显示名称（区分站点 / Key）", name);
        Field("完整查询地址（HTTPS GET，不是聊天 Base URL）", endpoint);
        Field("API Key（编辑时留空保留原密钥）", primary);
        Field("钱包查询 Key（可选，编辑时留空保留）", wallet);
        editor.Children.Add(removeWallet);
        editor.Children.Add(Text("钱包 Key 仅补充同一账户的总余额；要同时看多把 Key，请分别新增条目。相同钱包可能重复显示，不做金额相加。"));
        editor.Children.Add(Text("更换地址必须重新填写密钥。仅向填写的地址发起请求，不跟随重定向；地址与密钥由当前 Windows 账户加密保存。请使用可信接口和只读密钥。"));
        save.IsDefault = true; save.HorizontalAlignment = HorizontalAlignment.Left; save.Margin = new Thickness(0, 18, 0, 0); save.Background = Brushes.RoyalBlue; save.Foreground = Brushes.White;
        editor.Children.Add(save); editor.Children.Add(message); editor.Children.Add(reset); reset.Visibility = Visibility.Collapsed;
        try { if (previewAccounts != null) accounts.AddRange(previewAccounts); else if (File.Exists(Usage.Vault)) accounts.AddRange(Usage.Load()); }
        catch (Exception e) { damaged = true; message.Text = Usage.Error(e) + "。原配置未改动；可关闭窗口保留，或重置后重新添加。"; reset.Visibility = Visibility.Visible; }
        list.SelectionChanged += (_, _) => Select(list.SelectedIndex >= 0 ? accounts[list.SelectedIndex] : null);
        add.Click += (_, _) => { list.SelectedIndex = -1; Select(null); name.Focus(); };
        up.Click += (_, _) => Move(-1); down.Click += (_, _) => Move(1);
        delete.Click += (_, _) => Delete();
        save.Click += async (_, _) => await Save();
        reset.Click += (_, _) => Reset();
        Closed += (_, _) => { closed = true; lifetime.Cancel(); primary.Clear(); wallet.Clear(); accounts.Clear(); selected = null; };
        Populate(); Select(accounts.FirstOrDefault());
        if (accounts.Count > 0) list.SelectedIndex = 0;
        UpdateEnabled();
    }

    void Populate(int index = -1)
    {
        list.Items.Clear();
        foreach (var account in accounts)
        {
            var item = new StackPanel { Margin = new Thickness(0, 1, 0, 1), Width = 140 };
            item.Children.Add(new TextBlock { Text = account.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            item.Children.Add(new TextBlock { Text = new Uri(account.Keys.Endpoint).Host, FontSize = 10, Foreground = Brushes.SlateGray, TextTrimming = TextTrimming.CharacterEllipsis });
            var row = new DockPanel { Margin = new Thickness(3, 7, 2, 7) };
            var check = new CheckBox { IsChecked = account.Visible, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = "勾选显示；取消后保留配置并暂停自动查询" };
            row.Children.Add(check); row.Children.Add(item);
            check.Click += (_, _) =>
            {
                if (busy || damaged) return;
                var next = accounts.Select(a => a.Id == account.Id ? a with { Visible = check.IsChecked == true } : a).ToArray();
                try
                {
                    pet.CommitAccounts(next); accounts.Clear(); accounts.AddRange(next);
                    if (selected != null) selected = accounts.First(a => a.Id == selected.Id);
                    message.Text = "已保存显示选择。未显示的条目不再自动查询，正在进行的请求可能仍会完成。";
                    pet.RefreshVisible();
                }
                catch { check.IsChecked = accounts.First(a => a.Id == account.Id).Visible; message.Text = "显示选择保存失败，原配置未改动。"; }
            };
            list.Items.Add(row);
        }
        list.SelectedIndex = index;
    }
    void Select(Account? account)
    {
        selected = account; name.Text = account?.Name ?? ""; endpoint.Text = account?.Keys.Endpoint ?? "";
        primary.Clear(); wallet.Clear(); removeWallet.IsChecked = false;
        if (!damaged) message.Text = account == null ? "新增条目：验证成功后才会保存。" : "编辑此条目；密钥不回显，留空可保留。选择其他条目会放弃未保存的编辑。";
        UpdateEnabled();
    }
    void UpdateEnabled()
    {
        list.IsEnabled = !busy && !damaged;
        add.IsEnabled = !busy && !damaged && accounts.Count < Usage.MaxAccounts;
        delete.IsEnabled = !busy && !damaged && selected != null;
        up.IsEnabled = !busy && !damaged && list.SelectedIndex > 0;
        down.IsEnabled = !busy && !damaged && list.SelectedIndex >= 0 && list.SelectedIndex < accounts.Count - 1;
        foreach (var input in new Control[] { name, endpoint, primary, wallet, removeWallet, save }) input.IsEnabled = !busy && !damaged;
    }
    async Task Save()
    {
        if (busy || damaged) return;
        busy = true; UpdateEnabled(); message.Foreground = Brushes.SlateGray; message.Text = "正在验证此条目的查询接口…";
        try
        {
            if (selected == null && accounts.Count >= Usage.MaxAccounts) throw new InvalidOperationException("查询配置已达数量上限");
            var account = AccountEditor.Build(selected, name.Text, endpoint.Text, primary.Password, wallet.Password, removeWallet.IsChecked == true);
            var reading = await Usage.Fetch(account.Keys, true, lifetime.Token);
            if (closed) return;
            var next = accounts.ToList(); int index = selected == null ? next.Count : next.FindIndex(a => a.Id == selected.Id);
            if (selected == null) next.Add(account); else next[index] = account;
            pet.CommitAccounts(next.ToArray(), account.Id, reading);
            accounts.Clear(); accounts.AddRange(next); Populate(index);
            message.Text = "已验证并保存。桌宠正在同时显示所有条目的额度。";
        }
        catch (Exception e) { if (!closed) { message.Text = Usage.Error(e) + "，未保存。"; message.Foreground = Brushes.IndianRed; } }
        finally { busy = false; if (!closed) UpdateEnabled(); }
    }
    void Delete()
    {
        if (selected == null || busy || MessageBox.Show(this, $"删除「{selected.Name}」的查询配置？其他条目不受影响。", "删除额度条目", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var next = accounts.Where(a => a.Id != selected.Id).ToArray();
        Persist(next, Math.Min(list.SelectedIndex, next.Length - 1));
    }
    void Move(int delta)
    {
        int index = list.SelectedIndex, target = index + delta;
        if (busy || index < 0 || target < 0 || target >= accounts.Count) return;
        var next = accounts.ToArray(); (next[index], next[target]) = (next[target], next[index]); Persist(next, target);
    }
    void Persist(Account[] next, int index)
    {
        try { pet.CommitAccounts(next); accounts.Clear(); accounts.AddRange(next); Populate(index); message.Text = next.Length == 0 ? "已删除全部查询条目，恢复离线时钟。" : "已保存。"; }
        catch (Exception e) { message.Text = Usage.Error(e) + "，未保存。"; }
        UpdateEnabled();
    }
    void Reset()
    {
        if (MessageBox.Show(this, "确认清除无法读取的查询配置？此操作无法撤销。", "重置查询配置", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try { pet.CommitAccounts([]); damaged = false; reset.Visibility = Visibility.Collapsed; Select(null); }
        catch (Exception e) { message.Text = Usage.Error(e); }
    }
    internal bool CheckBindings()
    {
        if (accounts.Count < 3 || list.SelectedIndex != 0 || primary.Password.Length != 0 || wallet.Password.Length != 0) return false;
        list.SelectedIndex = 2;
        if (name.Text != accounts[2].Name || endpoint.Text != accounts[2].Keys.Endpoint || primary.Password.Length != 0 || wallet.Password.Length != 0 || !up.IsEnabled || down.IsEnabled) return false;
        list.SelectedIndex = -1;
        return name.Text == "" && endpoint.Text == "" && primary.Password.Length == 0 && !delete.IsEnabled && accounts.Count == 3;
    }
    internal bool CheckVisibilityBindings()
    {
        list.SelectedIndex = 1;
        name.Text = "未保存编辑";
        var check = (CheckBox)((DockPanel)list.Items[0]).Children[0];
        check.IsChecked = false; check.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        if (accounts[0].Visible || Usage.Load()[0].Visible || name.Text != "未保存编辑" || list.SelectedIndex != 1) return false;
        check.IsChecked = true; check.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        return accounts[0].Visible && Usage.Load()[0].Visible;
    }
}
