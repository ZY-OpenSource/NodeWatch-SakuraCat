using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Map = System.Collections.Generic.Dictionary<string, object>;
static class Json
{
    static object Parse(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object)
            return e.EnumerateObject().ToDictionary(v => v.Name, v => Parse(v.Value));
        if (e.ValueKind == JsonValueKind.Array)
            return e.EnumerateArray().Select(Parse).ToArray();
        return e.ToString();
    }
    public static Map Read(string data)
    {
        return (Map)Parse(JsonDocument.Parse(data).RootElement);
    }
    public static string Name(string name)
    {
        return JsonSerializer.Serialize(new
        {
            name
        });
    }
}
class Mock : HttpMessageHandler
{
    public string current = "🇸🇬新加坡-进阶IEPL 04";
    public string mode = "rule", global = "JP|日本-直连";
    public int puts, updates;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken ct)
    {
        string path = Uri.UnescapeDataString(q.RequestUri.AbsolutePath);
        string result = "{}";
        var code = HttpStatusCode.OK;
        if (path == "/configs") result = JsonSerializer.Serialize(new { mode });
        else if (path == "/proxies")
        {
            var nodes = new[] { "自动节点", "香港自动", "日本自动", "🇭🇰香港-进阶IEPL 01", "🇸🇬新加坡-进阶IEPL 04", "TW|台湾-家宽", "JP|日本-直连" };
            var p = new Map();
            foreach (var n in nodes)
                p[n] = new Map { { "type", n.Contains("自动") ? "URLTest" : "Trojan" }, { "provider-name", "樱花猫" } };
            p["GLOBAL"] = new { type = "Selector", all = nodes, now = global };
            p["节点选择"] = new
            {
                type = "Selector",
                all = nodes,
                now = current
            };
            result = JsonSerializer.Serialize(new
            {
                proxies = p
            });
        }
        else if (path == "/providers/proxies")
            result = "{\"providers\":{\"樱花猫\":{\"vehicleType\":\"HTTP\"}}}";
        else if (path == "/providers/proxies/樱花猫" && q.Method == HttpMethod.Put)
            updates++;
        else if (path == "/proxies/节点选择" && q.Method == HttpMethod.Put)
        {
            puts++;
            current = (string)Json.Read(await q.Content.ReadAsStringAsync())["name"];
        }
        else if (path == "/proxies/GLOBAL" && q.Method == HttpMethod.Put) global = (string)Json.Read(await q.Content.ReadAsStringAsync())["name"];
        else if (path.EndsWith("/delay"))
        {
            if (path.Contains("新加坡"))
            {
                code = HttpStatusCode.GatewayTimeout;
            }
            else if (path.Contains("家宽"))
                result = "{\"delay\":35}";
            else if (path.Contains("日本"))
                result = "{\"delay\":76}";
            else
                throw new Exception("unexpected node");
        }
        else
            throw new Exception(path);
        return new HttpResponseMessage(code) { Content = new StringContent(result, Encoding.UTF8, "application/json") };
    }
}
class Check
{
    static int count;
    static void Ok(bool b)
    {
        if (!b)
            throw new Exception("failure " + count);
        count++;
    }
    static async Task Main()
    {
        foreach (var n in new[] { "HK|中转", "🇭🇰线路", "香港", "Hong Kong", "HKG-01", "港服" })
            Ok(Policy.HongKong(n));
        var mock = new Mock();
        using (var c = new Controller(9090, "", CancellationToken.None, mock))
        {
            var s = await c.Read();
            Ok(s.Nodes.Count == 3 && s.Nodes.Contains(s.Current));
            Ok(await c.Refresh(s) && mock.updates == 1);
            var ms = new Dictionary<string, int>();
            foreach (var n in s.Nodes)
                ms[n] = await c.Probe(n);
            string t = Policy.Target(s.Current, s.Nodes, ms);
            Ok(t == "TW|台湾-家宽");
            foreach (int value in new[] { 500, -1 })
            {
                ms[s.Current] = value;
                Ok(Policy.Target(s.Current, s.Nodes, ms) == null);
            }
            Ok(Policy.Target(s.Current, s.Nodes, s.Nodes.ToDictionary(n => n, n => 0)) == null);
            Ok(Policy.Target(s.Current, s.Nodes.Skip(1), ms) == null);
            mock.current = "JP|日本-直连";
            bool cancelled = false;
            try
            {
                await c.Switch(s, t);
            }
            catch { cancelled = true; }
            Ok(cancelled && mock.puts == 0);
            mock.current = s.Current;
            await c.Switch(s, t);
            Ok(mock.current == t && mock.puts == 1);
            mock.mode = "global";
            var g = await c.Read();
            Ok(g.Current == mock.global && g.Group == "GLOBAL");
            await c.Switch(g, s.Current);
            Ok(mock.global == s.Current && mock.current == t);
            mock.global = "节点选择";
            Ok((await c.Read()).Current == t);
            mock.mode = "direct";
            bool skip = false;
            try { await c.Read(); } catch { skip = true; }
            Ok(skip);
            var label = new NodeLabel("🇸🇬新加坡-IEPL 01");
            Ok(label.ToString() == "[SG] 新加坡-IEPL 01");
            Ok(label.Name == "🇸🇬新加坡-IEPL 01");
            Ok(NodeLabel.Display("当前 🇩🇪 德国-IEPL 01") == "当前 [DE] 德国-IEPL 01");
            Ok(NodeLabel.Display("🇹🇼台湾 → 🇯🇵日本") == "[TW] 台湾 → [JP] 日本");
            Ok(NodeLabel.Display("TW|台湾 💎") == "TW|台湾 💎");
            Console.WriteLine(count + " checks passed");
        }
    }
}
