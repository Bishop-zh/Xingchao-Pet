global using System.IO;
namespace DshWhale;

static class Tests
{
    public static int Run()
    {
        var r = Usage.Parse("""{"mode":"quota_limited","quota":{"remaining":72.5,"limit":100,"used":27.5,"unit":"USD"},"remaining":13}""");
        if (r.Main != "$72.50" || r.Fraction != 0.725) return 1;
        r = Usage.Parse("""{"mode":"unrestricted","balance":42,"remaining":42}""");
        if (r.Main != "$42.00" || r.Label != "账户总余额" || r.Wallet != 42) return 2;
        r = Usage.Parse("""{"mode":"quota_limited","rate_limits":[{"window":"5h","limit":10,"remaining":0},{"window":"7d","limit":99,"remaining":5}]}""");
        if (!r.Warn || r.Main != "$0.00" || r.Label != "5 小时剩余") return 3;
        r = Usage.Parse("""{"mode":"quota_limited","quota":{"limit":4,"used":3.998}}""");
        if (r.Main != "$0.002" || !r.Warn) return 4;
        r = Usage.Parse("""{"mode":"unrestricted","remaining":-1,"subscription":{}}""");
        if (r.Label != "套餐剩余" || r.Main != "无单独上限" || r.Wallet != null) return 5;
        try { Usage.Parse("{}"); return 6; } catch (InvalidOperationException) { }
        r = Usage.Parse("""{"mode":"quota_limited","balance":90,"quota":{"remaining":3.5,"limit":100}}""");
        if (r.Main != "$90.00" || !r.Hint.Contains("$3.50") || !r.Warn) return 7;
        r = Usage.Parse("""{"mode":"quota_limited","remaining":19}""");
        if (r.Wallet != null || r.Label != "仅 Key 额度") return 8;
        r = Usage.Combine(r, 100m);
        if (r.Main != "$100.00" || !r.Hint.Contains("$19.00")) return 9;
        foreach (var bad in new[] { "", "http://example.invalid", "https://user@example.invalid/", "https://example.invalid/?x=1", "https://example.invalid/#foo", "file:///local" })
        {
            try { Usage.ValidateEndpoint(bad); return 50; } catch (InvalidOperationException) { }
        }
        if (Usage.ValidateEndpoint("https://example.invalid/usage").AbsolutePath != "/usage") return 51;
        return 0;
    }
}

public partial class Pet
{
    static int SmokeTest()
    {
        if (Directory.Exists(Usage.Home)) return 60;
        Directory.CreateDirectory(Usage.Home);
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose };
        var pet = new Pet { ShowActivated = false, Opacity = 0 };
        int result = 61;
        pet.ContentRendered += (_, _) =>
        {
            result = pet.clock.IsEnabled && pet.Amount.Text.Contains(':') && pet.tray?.Visible == true && !File.Exists(Usage.Vault) ? 0 : 62;
            pet.Close();
        };
        app.Run(pet);
        if (result != 0) return result;
        var fixture = new Keys("https://example.invalid/usage", "test-only");
        try
        {
            Usage.Save(fixture);
            if (Usage.Load() != fixture || System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Usage.Vault)).Contains(fixture.Primary)) return 63;
            return 0;
        }
        finally { File.Delete(Usage.Vault); Directory.Delete(Usage.Home); }
    }
}
