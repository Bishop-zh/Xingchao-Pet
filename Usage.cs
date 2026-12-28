using System.Text.Json;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace DshWhale;

record Reading(string Label, string Main, string Hint, string Detail, double? Fraction = null, bool Warn = false, decimal? Wallet = null);
record Keys(string Endpoint, string Primary, string Wallet = "")
{
    public override string ToString() => "[private settings]";
}
static class Usage
{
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
    public static void Save(Keys keys)
    {
        var raw = JsonSerializer.SerializeToUtf8Bytes(keys);
        try
        {
            var cipher = ProtectedData.Protect(raw, Binding, DataProtectionScope.CurrentUser);
            string temp = Vault + ".new";
            File.WriteAllBytes(temp, cipher);
            File.Move(temp, Vault, true);
        }
        finally { CryptographicOperations.ZeroMemory(raw); }
    }
    public static Keys Load()
    {
        var raw = ProtectedData.Unprotect(File.ReadAllBytes(Vault), Binding, DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<Keys>(raw) ?? throw new JsonException(); } finally { CryptographicOperations.ZeroMemory(raw); }
    }
    public static async Task<Reading> Fetch(Keys keys, bool verify = false)
    {
        var endpoint = ValidateEndpoint(keys.Endpoint);
        var current = await Read(endpoint, keys.Primary);
        if (current.Wallet != null || string.IsNullOrEmpty(keys.Wallet)) return current;
        try
        {
            var other = await Read(endpoint, keys.Wallet);
            if (other.Wallet is not decimal amount) throw new InvalidOperationException("第二把 Key 未返回钱包余额");
            return Combine(current, amount);
        }
        catch (Exception e)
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
        return new("账户总余额", Money(wallet), keyInfo, "账户总余额 " + Money(wallet) + "\n" + current.Detail, current.Fraction, wallet <= 0 || current.Warn, wallet);
    }
    static async Task<Reading> Read(Uri endpoint, string key)
    {
        if (key.Length < 6 || key.Length > 4096 || key.Any(c => c < 33 || c > 126)) throw new InvalidOperationException("请检查 API Key 格式");
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var res = await Http.SendAsync(request);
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
    static string Money(decimal v) => "$" + v.ToString(Math.Abs(v) < 1 && v != 0 ? "0.00####" : "#,0.00", CultureInfo.InvariantCulture);
    public static Reading Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var j = doc.RootElement;
        if (j.Field("data").ValueKind == JsonValueKind.Object) j = j.Field("data");
        string mode = j.Field("mode").ToString(), status = j.Field("status").ToString();
        if (j.Field("isValid").ValueKind == JsonValueKind.False) throw new InvalidOperationException("此 Key 已停用");
        var q = j.Field("quota");
        var wallet = j.Num("balance");
        Reading Result(Reading key) => wallet is decimal b ? Combine(key, b) : key;
        if (q.Field("unit").ToString() is not ("" or "USD") || j.Field("unit").ToString() is not ("" or "USD")) throw new InvalidOperationException("未知额度单位");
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
            return new("账户总余额", Money(value), info, "钱包余额 " + Money(value) + "\n" + info, null, value <= 0, value);
        }
        if (mode == "unrestricted" && (j.Field("subscription").ValueKind == JsonValueKind.Object || j.Num("remaining") != null))
        {
            var plan = j.Num("remaining");
            string amount = plan is >= 0 ? Money(plan.Value) : "无单独上限";
            return new("套餐剩余", amount, "未返回钱包余额", "套餐可用额度 " + amount, null, plan == 0);
        }
        if (mode == "quota_limited" && expired) return new("Key 状态", "已过期", "请更换 Key", "Key 已过期", null, true);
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
