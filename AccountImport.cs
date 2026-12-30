using System.Text.Json;

namespace DshWhale;

// Explicit one-shot import. The normal app never scans other applications' secrets.
// Input stays in memory, never in command-line arguments or a plaintext temp file.
static class AccountImport
{
    public static async Task<int> Run()
    {
        string stage = "读取输入";
        try
        {
            Console.InputEncoding = Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\XingchaoPet_Show_v1", out bool created);
            if (!created) { Console.WriteLine("请先退出星潮，再导入配置。"); return 2; }
            var chars = new char[262145];
            int length = 0, count;
            while (length < chars.Length && (count = await Console.In.ReadAsync(chars.AsMemory(length))) > 0) length += count;
            if (length == chars.Length) throw new InvalidOperationException("导入数据过大");
            Account[] incoming;
            try { incoming = Usage.ValidateAccounts(JsonSerializer.Deserialize<Account[]>(chars.AsSpan(0, length)) ?? throw new JsonException()); }
            finally { Array.Clear(chars); }
            if (incoming.Length == 0) throw new InvalidOperationException("没有待导入的条目");
            stage = "读取现有配置";
            var existing = File.Exists(Usage.Vault) ? Usage.Load() : [];
            // Verify every entry before touching the existing encrypted vault.
            stage = "验证查询接口";
            foreach (var account in incoming) await Usage.Fetch(account.Keys, verify: true);
            var merged = Merge(existing, incoming);
            Usage.ValidateAccounts(merged);
            stage = "保存加密配置";
            if (File.Exists(Usage.Vault)) File.Copy(Usage.Vault, Usage.Vault + ".backup-" + DateTime.Now.ToString("yyyyMMddHHmmssfff"));
            Usage.Save(merged);
            if (!Usage.Load().SequenceEqual(merged)) throw new IOException();
            Console.WriteLine($"已验证并加密导入 {incoming.Length} 条配置；本机现有 {merged.Length} 条。");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("导入未完成（" + stage + " / " + e.GetType().Name + "）：" + Usage.Error(e));
            return 1;
        }
    }
    internal static Account[] Merge(Account[] existing, Account[] incoming)
    {
        var merged = existing.ToList();
        foreach (var account in incoming)
        {
            int index = merged.FindIndex(a => a.Id == account.Id || a.Keys.Endpoint == account.Keys.Endpoint && a.Keys.Primary == account.Keys.Primary);
            if (index < 0) merged.Add(account);
            else merged[index] = account with { Id = merged[index].Id, Visible = merged[index].Visible };
        }
        return merged.ToArray();
    }
}
