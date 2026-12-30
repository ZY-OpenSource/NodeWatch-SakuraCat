using System;
using System.Linq;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string, object>;

sealed class ControllerIssue : Exception
{
    public readonly string Summary;
    public ControllerIssue(string message, string summary) : base(message) { Summary = summary; }
}

sealed class MonitorSchedule
{
    public bool Enabled = true;
    public bool Automatic = true;
    public DateTime Due;
    bool online;

    public void Restore(string[] settings, bool hasPool)
    {
        // Older versions wrote running=false even after a read-only first run.
        // Starting manually always saved a pool. New settings explicitly record intent.
        bool savedRunning = bool.Parse(settings[3]);
        bool savedAuto = settings.Length > 4 && bool.Parse(settings[4]);
        bool firstUse = settings.Length < 6 && !savedRunning && !hasPool;
        Enabled = firstUse || savedRunning;
        Automatic = firstUse || savedAuto;
    }

    public bool Begin(DateTime now, bool connected, bool busy)
    {
        if (connected && !online) Due = DateTime.MinValue;
        online = connected;
        if (!Enabled || busy || !connected || now < Due) return false;
        Due = now.AddMinutes(5);
        return true;
    }

    public void Retry(DateTime now) { Due = now.AddSeconds(15); }
}

// Preserve the exact controller name even if two labels look identical.
sealed class NodeLabel
{
    static readonly Regex Flag = new Regex(@"(?:\uD83C[\uDDE6-\uDDFF]){2}\uFE0F?[ \t]*");
    public readonly string Name;
    public NodeLabel(string name) { Name = name; }
    public static string Display(string text)
    {
        return Flag.Replace(text, m => "[" + (char)('A' + m.Value[1] - '\uDDE6')
            + (char)('A' + m.Value[3] - '\uDDE6') + "] ");
    }
    public override string ToString() { return Display(Name); }
}

sealed class Alerts
{
    bool down;
    long notified;
    public bool Expired(long expiry, long now)
    {
        if (expiry <= 0) return false;
        if (expiry > now) { notified = 0; return false; }
        if (notified == expiry) return false;
        notified = expiry;
        return true;
    }
    public bool AllDown(Dictionary<string,int> results, int expected)
    {
        if (results.Values.Any(v => v > 0)) down = false;
        if (down || expected <= 0 || results.Count != expected || results.Values.Any(v => v != 0)) return false;
        down = true;
        return true;
    }
    bool exhausted;
    public bool UsedUp(bool? value)
    {
        if (!value.HasValue) return false;
        bool changed = value.Value && !exhausted;
        exhausted = value.Value;
        return changed;
    }
}

sealed class Plan
{
    public long Deadline;
    public bool? Exhausted;
    static long Number(Map info, string key)
    {
        object raw;
        return (info.TryGetValue(key, out raw) || info.TryGetValue(key.ToLowerInvariant(), out raw))
            && long.TryParse(Convert.ToString(raw), out long n) ? n : -1;
    }
    public static Plan Parse(Map provider)
    {
        var result = new Plan();
        object data;
        if ((!provider.TryGetValue("subscriptionInfo", out data) && !provider.TryGetValue("subscription-info", out data)) ||
            !(data is Map info)) return result;
        long seconds = Number(info, "Expire");
        if (seconds >= 946684800 && seconds <= 253402300799) result.Deadline = seconds;
        long total = Number(info, "Total"), up = Number(info, "Upload"), down = Number(info, "Download");
        if (total > 0 && up >= 0 && down >= 0) result.Exhausted = down >= total - up;
        return result;
    }
}

static class Policy
{
    public const string Group = "节点选择";
    public static bool HongKong(string name)
    {
        string n = Regex.Replace(name.Normalize(NormalizationForm.FormKC), @"[\s\u200b-\u200f\ufeff]", "").ToUpperInvariant();
        return Regex.IsMatch(n, @"香港|港岛|港島|港服|港区|港區|🇭🇰|HONG[-_]?KONG|(?<![A-Z])HK(G)?(?![A-Z])|^HK|^港");
    }
    public static bool Eligible(string name, string kind)
    {
        return !HongKong(name) && !Regex.IsMatch(name, @"自动节点|自动选择|日本自动|剩余流量|套餐到期|距离下次|重置时间") &&
         Regex.IsMatch(kind, @"^(Trojan|Shadowsocks|ShadowsocksR|Vmess|Vless|Hysteria2?|Tuic|Snell|Wireguard|AnyTLS|Socks5|Http|SS|SSR|Mieru|ShadowTLS|TrustTunnel)$", RegexOptions.IgnoreCase);
    }
    public static string Target(string current, IEnumerable<string> pool, Dictionary<string, int> ms)
    {
        int t;
        if (HongKong(current) || !pool.Contains(current) || !ms.TryGetValue(current, out t) || t != 0)
            return null;
        return pool.Where(n => !HongKong(n) && ms.ContainsKey(n) && ms[n] > 0).OrderBy(n => ms[n]).FirstOrDefault();
    }
}
class State
{
    public string Current, Group, Mode;
    public List<string> Nodes = new List<string>();
    public HashSet<string> Providers = new HashSet<string>();
    public bool Complete = true;
    public bool Same(State s)
    {
        return s.Mode == Mode && s.Group == Group && s.Current == Current && Nodes.SequenceEqual(s.Nodes);
    }
}
class Controller : IDisposable
{
    readonly HttpClient client;
    readonly CancellationToken stop;
    public Controller(int port, string key, CancellationToken cancel, HttpMessageHandler handler = null)
    {
        stop = cancel;
        client = new HttpClient(handler ?? new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri("http://127.0.0.1:" + port + "/"),
            Timeout = TimeSpan.FromSeconds(9),
            MaxResponseContentBufferSize = 16777216
        };
        if (key.Length != 0)
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
    }
    public void Dispose()
    {
        client.Dispose();
    }
    static string Esc(string s)
    {
        if (s == "." || s == ".." || string.IsNullOrWhiteSpace(s))
            throw new Exception("无效名称");
        return Uri.EscapeDataString(s);
    }
    public static string Str(Map m, string k)
    {
        object o;
        return m.TryGetValue(k, out o) ? o as string ?? "" : "";
    }
    static Map Obj(Map m, string k)
    {
        object o;
        if (!m.TryGetValue(k, out o) || !(o is Map))
            throw new ControllerIssue("缺少 " + k + "，请检查本地控制接口和分组名称", "缺少节点或分组");
        return (Map)o;
    }
    async Task<Map> Request(string path, string body = null, bool test = false)
    {
        using (var req = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Put, path))
        {
            if (body != null)
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using (var res = await client.SendAsync(req, stop).ConfigureAwait(false))
            {
                string data = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!res.IsSuccessStatusCode)
                {
                    if (test && ((int)res.StatusCode == 504 || Regex.IsMatch(data, @"timeout|timed out|deadline exceeded|超时", RegexOptions.IgnoreCase)))
                        return new Map { { "delay", 0 } };
                    throw new ControllerIssue("接口返回 HTTP " + (int)res.StatusCode + "，请检查端口、密钥或客户端支持情况",
                        "HTTP " + (int)res.StatusCode + (res.StatusCode == System.Net.HttpStatusCode.Unauthorized ? " 需认证" : ""));
                }
                return body != null ? new Map() : Json.Read(data);
            }
        }
    }
    public async Task<State> Read()
    {
        var mode = Str(await Request("configs"), "mode").ToLowerInvariant();
        if (mode != "rule" && mode != "global")
            throw new ControllerIssue("当前未使用规则或全局代理，跳过", "非规则或全局模式");
        var proxies = Obj(await Request("proxies"), "proxies");
        var nameOfGroup = Policy.Group;
        if (mode == "global" && Str(Obj(proxies, "GLOBAL"), "now") != Policy.Group)
            nameOfGroup = "GLOBAL";
        var group = Obj(proxies, nameOfGroup);
        if (!string.Equals(Str(group, "type"), "Selector", StringComparison.OrdinalIgnoreCase))
            throw new ControllerIssue("节点选择不是手动选择组，停止", "节点组不支持手选");
        var state = new State { Group = nameOfGroup, Mode = mode, Current = Str(group, "now") };
        if (state.Current == "" || !(group["all"] is IEnumerable) || group["all"] is string)
            throw new ControllerIssue("无法读取节点选择", "节点选择无效");
        foreach (string name in (IEnumerable)group["all"])
        {
            if (!proxies.ContainsKey(name))
            {
                state.Complete = false;
                continue;
            }
            var p = Obj(proxies, name);
            if (!Policy.Eligible(name, Str(p, "type")) || p.ContainsKey("all"))
                continue;
            if (state.Nodes.Contains(name))
                throw new ControllerIssue("节点重名，停止", "节点重名");
            state.Nodes.Add(name);
            var provider = Str(p, "provider-name");
            if (provider != "")
                state.Providers.Add(provider);
        }
        if (!state.Complete || state.Nodes.Count == 0)
            throw new ControllerIssue("可用列表不完整或没有非香港节点，已跳过", "节点列表不完整或无可用节点");
        return state;
    }
    public async Task<Plan> ReadPlan(State s)
    {
        if (s.Providers.Count != 1) return new Plan();
        try
        {
            var meta = Obj(await Request("providers/proxies"), "providers");
            return Plan.Parse(Obj(meta, s.Providers.Single()));
        }
        catch (Exception) { stop.ThrowIfCancellationRequested(); return new Plan(); }
    }
    public async Task<bool> Refresh(State s)
    {
        if (s.Providers.Count == 0)
            return false;
        var meta = Obj(await Request("providers/proxies"), "providers");
        var updated = false;
        foreach (var n in s.Providers)
        {
            if (!meta.ContainsKey(n) || !Str(Obj(meta, n), "vehicleType").Equals("HTTP", StringComparison.OrdinalIgnoreCase))
                continue;
            await Request("providers/proxies/" + Esc(n), "");
            updated = true;
        }
        return updated;
    }
    public async Task<int> Probe(string n)
    {
        if (Policy.HongKong(n))
            throw new Exception("排除香港");
        try
        {
            var m = await Request("proxies/" + Esc(n) + "/delay?timeout=5000&url=https%3A%2F%2Fwww.gstatic.com%2Fgenerate_204", null, true);
            int value;
            return m.ContainsKey("delay") && int.TryParse(Convert.ToString(m["delay"]), out value) && value >= 0 && value < 65535 ? value : -1;
        }
        catch (OperationCanceledException) { stop.ThrowIfCancellationRequested(); return -1; }
        catch (Exception) { return -1; }
    }
    public async Task Switch(State before, string target)
    {
        if (!before.Nodes.Contains(target) || Policy.HongKong(target) || !before.Same(await Read()))
            throw new Exception("当前节点或名单已变，取消切换");
        stop.ThrowIfCancellationRequested();
        await Request("proxies/" + Esc(before.Group), Json.Name(target));
        await Task.Delay(700, stop);
        var after = await Read();
        if (after.Group != before.Group || after.Mode != before.Mode || after.Current != target)
            throw new Exception("客户端未确认切换，请检查");
    }
}
