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
        r = Usage.Parse("""{"is_active":true,"balance":123.456,"unit":"CNY","plan_type":"paygo","daily_limit":0,"daily_remaining":0}""");
        if (r.Main != "¥123.46" || r.Unit != "CNY" || r.Wallet != 123.456m) return 103;
        r = Usage.Parse("""{"unit":"CNY","plan_type":"monthly_2","daily_limit":10,"daily_remaining":7}""");
        if (r.Main != "¥7.00" || r.Fraction != .7 || r.Label != "今日套餐剩余") return 104;
        r = Usage.Parse("""{"unit":"CNY","balance":20,"plan_type":"monthly_2","daily_limit":10,"daily_remaining":0}""");
        if (r.Main != "¥20.00" || !r.Warn || !r.Hint.Contains("¥0.00")) return 105;
        foreach (var invalid in new[] { """{"is_active":false,"balance":1,"unit":"CNY"}""", """{"balance":1,"unit":"EUR"}""", """{"balance":1,"unit":"CNY","quota":{"unit":"USD","remaining":7}}""" })
        {
            try { Usage.Parse(invalid); return 106; } catch (InvalidOperationException) { }
        }
        foreach (var bad in new[] { "", "http://example.invalid", "https://user@example.invalid/", "https://example.invalid/?x=1", "https://example.invalid/#foo", "file:///local" })
        {
            try { Usage.ValidateEndpoint(bad); return 50; } catch (InvalidOperationException) { }
        }
        if (Usage.ValidateEndpoint("https://example.invalid/usage").AbsolutePath != "/usage") return 51;
        return AccountTests();
    }
    internal static Account[] Fixtures => [
        new("one", "中转站 A · 日常 Key", new("https://alpha.example.invalid/usage", "fixture-key-alpha")),
        new("two", "中转站 A · 备用 Key", new("https://alpha.example.invalid/usage", "fixture-key-beta")),
        new("three", "中转站 B · 工作 Key", new("https://beta.example.invalid/usage", "fixture-key-gamma", "fixture-wallet"))
    ];
    static int AccountTests()
    {
        var all = Fixtures;
        var legacy = Usage.Decode(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(all[0].Keys));
        if (legacy.Length != 1 || legacy[0].Keys != all[0].Keys || legacy[0].Id != "legacy") return 70;
        var decoded = Usage.Decode(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new AccountSettings(2, all)));
        if (!decoded.SequenceEqual(all)) return 71;
        var v2 = """{"Version":2,"Accounts":[{"Id":"v2","Name":"旧配置","Keys":{"Endpoint":"https://example.invalid/usage","Primary":"test-only"}}]}""";
        if (!Usage.Decode(System.Text.Encoding.UTF8.GetBytes(v2))[0].Visible) return 107;
        var selected = new AccountSettings(3, [all[0] with { Visible = false }, all[1]]);
        if (Usage.Decode(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(selected))[0].Visible) return 108;
        var merged = AccountImport.Merge([all[0] with { Visible = false }], [all[0] with { Id = "imported", Name = "新名称" }, all[1]]);
        if (merged.Length != 2 || merged[0].Id != all[0].Id || merged[0].Visible || merged[0].Name != "新名称") return 109;
        try { Usage.ValidateAccounts([all[0], all[0]]); return 72; } catch (InvalidOperationException) { }
        try { Usage.Decode("{\"Version\":99,\"Accounts\":[]}"u8.ToArray()); return 73; } catch (InvalidOperationException) { }
        try { Usage.ValidateAccounts(Enumerable.Range(0, 25).Select(i => all[0] with { Id = i.ToString() }).ToArray()); return 74; } catch (InvalidOperationException) { }
        var edit = AccountEditor.Build(all[2], "重命名", all[2].Keys.Endpoint, "", "", false);
        if (edit.Keys != all[2].Keys || edit.Id != all[2].Id || edit.Name != "重命名") return 75;
        edit = AccountEditor.Build(all[2], "工作", all[2].Keys.Endpoint, "", "", true);
        if (edit.Keys.Wallet != "" || edit.Keys.Primary != all[2].Keys.Primary) return 76;
        foreach (var replacement in new[] { ("", ""), ("new-primary", "") })
        {
            try { AccountEditor.Build(all[2], "工作", "https://changed.example.invalid/usage", replacement.Item1, replacement.Item2, false); return 77; }
            catch (InvalidOperationException) { }
        }
        edit = AccountEditor.Build(all[2], "工作", "https://changed.example.invalid/usage", "new-primary", "", true);
        if (edit.Keys.Primary != "new-primary" || edit.Keys.Wallet != "") return 78;
        try { AccountEditor.Build(null, "", all[0].Keys.Endpoint, "valid-key", "", false); return 79; } catch (InvalidOperationException) { }
        int result = StateTests().GetAwaiter().GetResult();
        return result == 0 ? HttpTests().GetAwaiter().GetResult() : result;
    }
    static async Task<int> StateTests()
    {
        var a = new BalanceState(Fixtures[0]); var b = new BalanceState(Fixtures[1]);
        var gate = new TaskCompletionSource<Reading>(); int calls = 0;
        var pending = a.Refresh((_, _) => { calls++; return gate.Task; }, () => { });
        await a.Refresh((_, _) => { calls++; return gate.Task; }, () => { });
        var reading = Usage.Parse("{\"balance\":18.5}");
        await b.Refresh((_, _) => Task.FromResult(reading), () => { });
        if (!a.Busy || b.Busy || b.Last != reading || calls != 1) return 80;
        gate.SetResult(reading); await pending;
        await a.Refresh((_, _) => Task.FromException<Reading>(new InvalidOperationException("没有查询权限")), () => { });
        if (a.Last != reading || !a.Display.Warn || a.Display.Main != "$18.50" || !a.Display.Hint.Contains("上次读数") || b.Display.Warn) return 81;
        var c = new BalanceState(Fixtures[2]);
        await c.Refresh((_, _) => Task.FromException<Reading>(new System.Net.Http.HttpRequestException()), () => { });
        if (c.Last != null || !c.Display.Warn || c.Display.Main != "查询失败") return 82;
        var stale = new TaskCompletionSource<Reading>(); int changes = 0;
        pending = b.Refresh((_, _) => stale.Task, () => changes++);
        b.Stop(); stale.SetResult(reading with { Main = "$999.00" }); await pending;
        if (b.Last != reading || changes != 1 || b.Active) return 83;
        int hiddenCalls = 0;
        a.UpdateVisibility(false);
        await a.Refresh((_, _) => { hiddenCalls++; return Task.FromResult(reading); }, () => { });
        if (hiddenCalls != 0 || a.Last != reading) return 113;
        a.UpdateVisibility(true);
        await a.Refresh((_, _) => { hiddenCalls++; return Task.FromResult(reading); }, () => { });
        if (hiddenCalls != 1 || a.Display.Warn) return 114;
        a.Stop(); c.Stop();
        return 0;
    }
    sealed class FakeHttp(Func<System.Net.Http.HttpRequestMessage, CancellationToken, Task<System.Net.Http.HttpResponseMessage>> handle) : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken token) => handle(request, token);
    }
    static async Task<int> HttpTests()
    {
        var seen = new List<(string Uri, string? Scheme, string? Key)>();
        using var handler = new FakeHttp((request, token) =>
        {
            seen.Add((request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.Scheme, request.Headers.Authorization?.Parameter));
            if (request.Method != System.Net.Http.HttpMethod.Get) throw new InvalidOperationException("错误请求方式");
            token.ThrowIfCancellationRequested();
            var key = request.Headers.Authorization?.Parameter;
            var response = new System.Net.Http.HttpResponseMessage(key == "fixture-key-beta" ? System.Net.HttpStatusCode.Forbidden : System.Net.HttpStatusCode.OK)
            {
                Content = new System.Net.Http.StringContent(key == "fixture-wallet" ? "{\"balance\":100}" : "{\"quota\":{\"remaining\":7,\"limit\":10}}")
            };
            return Task.FromResult(response);
        });
        using var client = new System.Net.Http.HttpClient(handler);
        var states = Fixtures.Select(a => new BalanceState(a)).ToArray();
        await Task.WhenAll(states.Select(s => s.Refresh((keys, token) => Usage.Fetch(keys, cancellation: token, client: client), () => { })));
        if (states[0].Display.Main != "$7.00" || states[1].Display.Main != "查询失败" || states[2].Display.Main != "$100.00" || !states[2].Display.Hint.Contains("$7.00")) return 84;
        var expected = Fixtures.Select(a => (a.Keys.Endpoint, Scheme: (string?)"Bearer", Key: (string?)a.Keys.Primary))
            .Append((Fixtures[2].Keys.Endpoint, (string?)"Bearer", (string?)Fixtures[2].Keys.Wallet));
        if (seen.Count != 4 || !expected.All(seen.Contains)) return 85;
        try { await Usage.Fetch(Fixtures[1].Keys, true, client: client); return 86; }
        catch (InvalidOperationException e) { if (Usage.Error(e) != "没有查询权限") return 87; }
        var badWallet = Fixtures[0].Keys with { Wallet = Fixtures[1].Keys.Primary };
        var fallback = await Usage.Fetch(badWallet, client: client);
        if (!fallback.Warn || fallback.Main != "$7.00" || fallback.Hint != "钱包查询失败") return 100;
        try { await Usage.Fetch(badWallet, true, client: client); return 101; }
        catch (InvalidOperationException e) { if (!Usage.Error(e).StartsWith("钱包查询：")) return 102; }
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        try { await Usage.Fetch(Fixtures[0].Keys, cancellation: cancel.Token, client: client); return 88; }
        catch (OperationCanceledException) { }
        foreach (var state in states) state.Stop();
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
        var fixture = Tests.Fixtures.Select((a, i) => a with { Visible = i == 0 }).ToArray();
        try
        {
            Usage.Save(fixture);
            if (!Usage.Load().SequenceEqual(fixture) || fixture.Any(a => System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Usage.Vault)).Contains(a.Keys.Primary))) return 63;
            // Exercise an actual v1 DPAPI file and its upgrade on the next save.
            var legacy = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(fixture[0].Keys);
            try
            {
                File.WriteAllBytes(Usage.Vault, System.Security.Cryptography.ProtectedData.Protect(legacy,
                    System.Text.Encoding.UTF8.GetBytes("XingchaoPet.Settings.v1"), System.Security.Cryptography.DataProtectionScope.CurrentUser));
            }
            finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(legacy); }
            var migrated = Usage.Load();
            if (migrated.Length != 1 || migrated[0].Keys != fixture[0].Keys) return 64;
            Usage.Save([.. migrated, fixture[1]]);
            if (Usage.Load().Length != 2) return 65;
            Usage.Save([]); if (Usage.Load().Length != 0) return 66;
            return 0;
        }
        finally { File.Delete(Usage.Vault); Directory.Delete(Usage.Home); }
    }
}
