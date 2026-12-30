using System.Text.Json;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace DshWhale;

record Reading(string Label, string Main, string Hint, string Detail, double? Fraction = null, bool Warn = false, decimal? Wallet = null, string Unit = "USD");
record Keys(string Endpoint, string Primary, string Wallet = "")
{
    public override string ToString() => "[private settings]";
}
record Account(string Id, string Name, Keys Keys, bool Visible = true)
{
    public override string ToString() => "[private account]";
}
record AccountSettings(int Version, Account[] Accounts)
{
    public override string ToString() => "[private settings]";
}
static class Usage
{
    public const int MaxAccounts = 24;
    public static readonly string Home = Environment.GetCommandLineArgs().Skip(1).Any(a => a is "--smoke" or "--test" or "--preview" or "--desktop-test")
        ? Path.Combine(Path.GetTempPath(), "XingchaoTest-" + Guid.NewGuid().ToString("N"))
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XingchaoPet");
    public static string Vault => Path.Combine(Home, "key.dpapi");
    static readonly byte[] Binding = Encoding.UTF8.GetBytes("XingchaoPet.Settings.v1");
    public static Uri ValidateEndpoint(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
           uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || value.Any(char.IsWhiteSpace) || value.Contains('\\'))
            throw new InvalidOperationException("请填写不含账号、参数或片段的 HTTPS 地址");
        return uri;
    }
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(14),
        MaxResponseContentBufferSize = 2097152
    };
    public static Account[] ValidateAccounts(Account[] accounts)
    {
        if (accounts.Length > MaxAccounts || accounts.Select(a => a?.Id).Distinct().Count() != accounts.Length)
            throw new InvalidOperationException("查询配置过多或重复");
        foreach (var account in accounts)
        {
            if (account == null || string.IsNullOrWhiteSpace(account.Id) || string.IsNullOrWhiteSpace(account.Name) || account.Name.Length > 32 ||
                account.Name.Any(char.IsControl) || account.Keys == null)
                throw new InvalidOperationException("请检查配置名称");
            ValidateEndpoint(account.Keys.Endpoint);
            ValidateKey(account.Keys.Primary);
            if (!string.IsNullOrEmpty(account.Keys.Wallet)) ValidateKey(account.Keys.Wallet);
        }
        return accounts;
    }
    public static void Save(Account[] accounts)
    {
        ValidateAccounts(accounts);
        var raw = JsonSerializer.SerializeToUtf8Bytes(new AccountSettings(3, accounts));
        try
        {
            var cipher = ProtectedData.Protect(raw, Binding, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Home);
            string temp = Vault + ".new";
            File.WriteAllBytes(temp, cipher);
            File.Move(temp, Vault, true);
        }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }
    public static Account[] Decode(byte[] raw)
    {
        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.TryGetProperty("Version", out var version))
        {
            if (version.GetInt32() is not (2 or 3)) throw new InvalidOperationException("不支持此配置版本");
            var settings = JsonSerializer.Deserialize<AccountSettings>(raw) ?? throw new JsonException();
            return ValidateAccounts(settings.Accounts ?? throw new JsonException());
        }
        // Keep v1 readable without rewriting the user's vault on startup.
        var legacy = JsonSerializer.Deserialize<Keys>(raw) ?? throw new JsonException();
        return ValidateAccounts([new("legacy", "默认账户", legacy)]);
    }
    public static Account[] Load()
    {
        var raw = ProtectedData.Unprotect(File.ReadAllBytes(Vault), Binding, DataProtectionScope.CurrentUser);
        try { return Decode(raw); } finally { CryptographicOperations.ZeroMemory(raw); }
    }
    public static async Task<Reading> Fetch(Keys keys, bool verify = false, CancellationToken cancellation = default, HttpClient? client = null)
    {
        var endpoint = ValidateEndpoint(keys.Endpoint);
        var current = await Read(endpoint, keys.Primary, cancellation, client ?? Http);
        if (current.Wallet != null || string.IsNullOrEmpty(keys.Wallet)) return current;
        try
        {
            var other = await Read(endpoint, keys.Wallet, cancellation, client ?? Http);
            if (other.Wallet is not decimal amount) throw new InvalidOperationException("第二把 Key 未返回钱包余额");
            if (other.Unit != current.Unit) throw new InvalidOperationException("钱包与 Key 币种不一致");
            return Combine(current, amount);
        }
        catch (Exception e) when (!cancellation.IsCancellationRequested)
        {
            if (verify) throw new InvalidOperationException("钱包查询：" + Error(e));
            return current with { Warn = true, Hint = "钱包查询失败", Detail = Error(e) + "\n" + current.Detail };
        }
    }
    public static Reading Combine(Reading current, decimal wallet)
    {
        var keyInfo = current.Label switch
        {
            "仅 Key 额度" => "Key 剩余  " + current.Main,
            "套餐剩余" => "套餐剩余  " + current.Main,
            "Key 状态" => "Key  " + current.Main,
            _ => current.Label + "  " + current.Main
        };
        return new("账户总余额", FormatMoney(wallet, current.Unit), keyInfo, "账户总余额 " + FormatMoney(wallet, current.Unit) + "\n" + current.Detail, current.Fraction, wallet <= 0 || current.Warn, wallet, current.Unit);
    }
    public static void ValidateKey(string key)
    {
        if (key == null || key.Length < 6 || key.Length > 4096 || key.Any(c => c < 33 || c > 126)) throw new InvalidOperationException("请检查 API Key 格式");
    }
    static async Task<Reading> Read(Uri endpoint, string key, CancellationToken cancellation, HttpClient client)
    {
        ValidateKey(key);
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var res = await client.SendAsync(request, cancellation);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException((int)res.StatusCode switch
        {
            401 => "密钥无效或已失效",
            403 => "没有查询权限",
            429 => "查询频繁，请稍后重试",
            _ => "查询失败 HTTP " + (int)res.StatusCode
        });
        return Parse(await res.Content.ReadAsStringAsync());
    }
    static JsonElement Field(this JsonElement j, string field) => j.ValueKind == JsonValueKind.Object && j.TryGetProperty(field, out var child) ? child : default;
    static decimal? Num(this JsonElement j, string n) => decimal.TryParse(j.Field(n).ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    static string FormatMoney(decimal v, string unit) => (unit == "CNY" ? "¥" : "$") + v.ToString(Math.Abs(v) < 1 && v != 0 ? "0.00####" : "#,0.00", CultureInfo.InvariantCulture);
    public static Reading Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var j = doc.RootElement;
        if (j.Field("data").ValueKind == JsonValueKind.Object) j = j.Field("data");
        string mode = j.Field("mode").ToString(), status = j.Field("status").ToString();
        if (j.Field("isValid").ValueKind == JsonValueKind.False || j.Field("is_active").ValueKind == JsonValueKind.False) throw new InvalidOperationException("此 Key 已停用");
        var q = j.Field("quota");
        var wallet = j.Num("balance");
        string rootUnit = j.Field("unit").ToString(), quotaUnit = q.Field("unit").ToString();
        if (rootUnit is not ("" or "USD" or "CNY") || quotaUnit is not ("" or "USD" or "CNY") ||
            rootUnit != "" && quotaUnit != "" && rootUnit != quotaUnit) throw new InvalidOperationException("未知或不一致的额度单位");
        string unit = rootUnit != "" ? rootUnit : quotaUnit != "" ? quotaUnit : "USD";
        string Money(decimal amount) => FormatMoney(amount, unit);
        Reading Result(Reading key) => wallet is decimal b ? Combine(key with { Unit = unit }, b) : key with { Unit = unit };
        // ICE's documented balance endpoint uses CNY and optional monthly daily limits.
        string planType = j.Field("plan_type").ToString();
        if (planType.StartsWith("monthly_", StringComparison.Ordinal) && j.Num("daily_remaining") is decimal daily && j.Num("daily_limit") is > 0 and var dailyLimit)
            return Result(new("今日套餐剩余", Money(daily), "每日上限 " + Money(dailyLimit), "每日剩余 " + Money(daily) + " / " + Money(dailyLimit), Math.Clamp((double)(daily / dailyLimit), 0, 1), daily <= 0));
        decimal? limit = q.Num("limit"), used = q.Num("used");
        var windows = new List<(string Name, decimal Left, decimal Limit)>();
        if (j.Field("rate_limits").ValueKind == JsonValueKind.Array)
            foreach (var w in j.Field("rate_limits").EnumerateArray())
            {
                if (w.Num("remaining") is decimal left && w.Num("limit") is decimal total && total > 0)
                {
                    var label = w.Field("window").ToString() switch { "5h" => "5 小时", "1d" => "1 天", "7d" => "7 天", _ => "周期" };
                    windows.Add((label, left, total));
                }
            }
        string details = string.Join("\n", windows.Select(w => $"{w.Name}剩余 {Money(w.Left)} / {Money(w.Limit)}"));
        var remaining = q.Num("remaining") ?? (limit > 0 && used != null ? Math.Max(0m, limit.Value - used.Value) : mode == "quota_limited" ? j.Num("remaining") : null);
        bool expired = status == "expired";
        if (remaining is decimal r && mode != "unrestricted")
        {
            double? pct = limit > 0 ? Math.Clamp((double)(r / limit.Value), 0, 1) : null;
            string hint = limit > 0 ? "上限 " + Money(limit.Value) : "独立额度";
            if (expired) hint = "已过期";
            if (status == "quota_exhausted") hint = "已用尽";
            return Result(new("仅 Key 额度", Money(r), "未返回账户余额", ($"Key 剩余 {Money(r)}\n{hint}\n" + (used.HasValue ? "已用 " + Money(used.Value) + "\n" : "") + details).Trim(), pct, expired || r <= 0 || pct <= .1 || status == "quota_exhausted"));
        }
        if (windows.Count > 0)
        {
            var w = windows.OrderBy(x => x.Left).First();
            double pct = Math.Clamp((double)(w.Left / w.Limit), 0, 1);
            return Result(new(w.Name + "剩余", Money(w.Left), expired ? "已过期" : "Key 周期限额", details, pct, expired || pct <= .1));
        }
        if (wallet is decimal value)
        {
            var info = mode == "unrestricted" ? "Key 无单独上限" : "未返回 Key 限额";
            return new("账户总余额", Money(value), info, "钱包余额 " + Money(value) + "\n" + info, null, value <= 0, value, unit);
        }
        if (mode == "unrestricted" && (j.Field("subscription").ValueKind == JsonValueKind.Object || j.Num("remaining") != null))
        {
            var plan = j.Num("remaining");
            string amount = plan is >= 0 ? Money(plan.Value) : "无单独上限";
            return new("套餐剩余", amount, "未返回钱包余额", "套餐可用额度 " + amount, null, plan == 0, Unit: unit);
        }
        if (mode == "quota_limited" && expired) return new("Key 状态", "已过期", "请更换 Key", "Key 已过期", null, true, Unit: unit);
        throw new InvalidOperationException("未返回钱包或 Key 额度");
    }
    public static string Error(Exception e) => e switch
    {
        InvalidOperationException => e.Message.Length < 32 ? e.Message : "查询失败",
        TaskCanceledException => "连接超时",
        HttpRequestException => "无法连接查询接口",
        CryptographicException => "请重新绑定密钥",
        JsonException => "返回格式异常",
        _ => "读取失败，请重试"
    };
}
