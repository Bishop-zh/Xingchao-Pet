using System.Windows;
using System.Windows.Controls;

namespace DshWhale;

public partial class Pet
{
    void PreviewAccounts()
    {
        ApplySkin(Themes[0]);
        LoadAccounts(Tests.Fixtures);
        balances[0].Seed(Usage.Parse("{\"quota\":{\"remaining\":72.5,\"limit\":100}}"));
        balances[1].Seed(Usage.Parse("{\"quota\":{\"remaining\":3.5,\"limit\":50}}"));
        balances[2].Seed(Usage.Parse("{\"balance\":128.6,\"quota\":{\"remaining\":19,\"limit\":30}}"));
        DrawBalances(); ApplyLayout(new(Side: 2)); UpdateLayout();
        Preview.Save(this, "multi-accounts.png");
        var chosen = Tests.Fixtures.Select((a, i) => a with { Visible = i == 2 }).ToArray();
        LoadAccounts(chosen); UpdateLayout(); Preview.Save(this, "selected-account.png");
        var manager = new QuerySettings(this, chosen) { Left = -10000, Top = -10000, ShowActivated = false };
        manager.Show(); manager.UpdateLayout(); Preview.Save(manager, "account-settings.png"); manager.Close();
        ApplyLayout(new());
    }

    static int CheckAccounts(Pet pet)
    {
        pet.LoadAccounts(Tests.Fixtures);
        if (pet.tiles.Count != 3 || !pet.AccountScroll.IsVisible || pet.SingleCard.IsVisible || pet.clock.IsEnabled) return 90;
        foreach (var state in pet.balances) state.Seed(Usage.Parse("{\"balance\":42,\"quota\":{\"remaining\":7,\"limit\":10}}"));
        foreach (var skin in Themes)
        {
            pet.ApplySkin(skin);
            foreach (var prefs in new LayoutPrefs[] { new(), new(Side: 1, Scale: 140), new(Side: 2), new(Visible: false) })
            {
                pet.ApplyLayout(prefs); pet.UpdateLayout();
                if (pet.Card.IsVisible != prefs.Visible || pet.tiles.Values.Any(t => t.Amount.Text != "$42.00")) return 91;
                if (prefs.Visible && pet.tiles.Values.Any(t => Math.Abs(t.Fill.Width - t.Rail.ActualWidth * .7) > .1)) return 99;
                if (prefs.Visible && pet.Card.TranslatePoint(new Point(pet.Card.ActualWidth, pet.Card.ActualHeight), pet) is Point end && (end.X > pet.Width + 1 || end.Y > pet.Height + 1)) return 92;
            }
        }
        pet.ApplyLayout(new()); pet.UpdateLayout();
        var firstState = pet.balances[0];
        pet.LoadAccounts(Tests.Fixtures.Select((a, i) => a with { Visible = i == 1 }).ToArray()); pet.UpdateLayout();
        if (pet.tiles.Count != 1 || !pet.tiles.ContainsKey("two") || pet.balances[0] != firstState || !firstState.Active || firstState.Account.Visible || firstState.Last?.Main != "$42.00") return 110;
        pet.LoadAccounts(Tests.Fixtures.Select(a => a with { Visible = false }).ToArray()); pet.UpdateLayout();
        if (pet.tiles.Count != 0 || !pet.clock.IsEnabled || !pet.SingleCard.IsVisible || pet.balances.Count != 3) return 111;
        pet.LoadAccounts(Tests.Fixtures);
        if (pet.tiles.Count != 3 || pet.clock.IsEnabled || pet.balances[0] != firstState || firstState.Last?.Main != "$42.00") return 112;
        pet.LoadAccounts(Tests.Fixtures.Reverse().ToArray());
        if (pet.balances[2] != firstState || pet.balances[2].Last?.Main != "$42.00" || pet.tiles.Keys.First() != "three") return 93;
        var changed = Tests.Fixtures[0] with { Keys = Tests.Fixtures[0].Keys with { Primary = "replacement-key" } };
        pet.LoadAccounts([changed]);
        if (firstState.Active || pet.balances[0] == firstState || pet.balances[0].Last != null) return 94;
        var many = Enumerable.Range(0, Usage.MaxAccounts).Select(i => Tests.Fixtures[0] with { Id = "fixture" + i, Name = "条目 " + i }).ToArray();
        pet.LoadAccounts(many); pet.UpdateLayout();
        if (pet.tiles.Count != Usage.MaxAccounts || pet.AccountScroll.ScrollableHeight <= 0 || pet.Card.Height > 360) return 95;
        pet.AccountScroll.ScrollToBottom(); pet.UpdateLayout();
        var lastTile = pet.tiles[many[^1].Id].Card;
        var bottom = lastTile.TranslatePoint(new Point(0, lastTile.ActualHeight), pet.AccountScroll);
        if (bottom.Y > pet.AccountScroll.ActualHeight + 1 || lastTile.ActualWidth > pet.AccountScroll.ViewportWidth) return 96;
        var dialog = new QuerySettings(pet, Tests.Fixtures);
        bool ok = dialog.CheckBindings() && dialog.CheckVisibilityBindings(); dialog.Close(); if (!ok) return 97;
        pet.DisplayMenuOpened(pet.DisplayAccounts, new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, pet.DisplayAccounts));
        if (pet.DisplayAccounts.Items.Count != 7) return 115;
        var exclusive = (MenuItem)pet.DisplayAccounts.Items[2];
        ((MenuItem)exclusive.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (pet.tiles.Count != 1 || !pet.tiles.ContainsKey("two") || Usage.Load().Count(a => a.Visible) != 1) return 116;
        ((MenuItem)pet.DisplayAccounts.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (pet.tiles.Count != 0 || !pet.clock.IsEnabled) return 117;
        ((MenuItem)pet.DisplayAccounts.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (pet.tiles.Count != 3 || pet.clock.IsEnabled || Usage.Load().Any(a => !a.Visible)) return 118;
        File.Delete(Usage.Vault);
        pet.LoadAccounts([]); pet.UpdateLayout();
        if (pet.balances.Count != 0 || pet.Card.Width != 166 || !pet.SingleCard.IsVisible || !pet.clock.IsEnabled) return 98;
        pet.clock.Stop();
        return 0;
    }
}
