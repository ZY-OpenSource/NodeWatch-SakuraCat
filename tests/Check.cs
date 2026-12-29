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
    public string requiredKey;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken ct)
    {
        if (requiredKey != null && q.Headers.Authorization?.ToString() != "Bearer " + requiredKey)
            return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("") };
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
            result = "{\"providers\":{\"樱花猫\":{\"vehicleType\":\"HTTP\",\"subscriptionInfo\":{\"Expire\":1800000000}}}}";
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
        var args = new[] { "core.exe", "-d", @"C:\Sakura Cat" };
        var config = new[] { "mixed-port: 7890", "external-controller: '127.0.0.1:9988' # local", "secret: \"demo#key\"", "  secret: ignored" };
        var owned = new[] { 7890, 9988 };
        var detected = Endpoint.Parse(args, config, owned);
        Ok(Endpoint.Option(args, "d") == @"C:\Sakura Cat");
        Ok(detected.Port == 9988 && detected.Key == "demo#key");
        Ok(Endpoint.Parse(args, config, new[] { 7890 }) == null);
        Ok(Endpoint.Parse(args, new[] { "mixed-port: 7890" }, owned) == null);
        Ok(Endpoint.Parse(args, new[] { "external-controller: remote.test:9988" }, owned) == null);
        Ok(Endpoint.Parse(args, new[] { "external-controller: localhost:9988", "secret: ''" }, owned).Key == "");
        var cli = Endpoint.Parse(new[] { "core", "--ext-ctl=:9999", "-secret", "alternate" }, config, new[] { 9999 });
        Ok(cli.Port == 9999 && cli.Key == "alternate");
        Ok(Endpoint.Unique(new[] { detected, cli }) == null);
        Ok(Endpoint.Unique(new[] { detected, new Endpoint(9988, "conflict") }) == null);
        Ok(Endpoint.Unique(new[] { detected, detected }) == detected);
        var secured = new Mock { requiredKey = "demo#key" };
        using (var api = new Controller(detected.Port, detected.Key, CancellationToken.None, secured))
            Ok((await api.Read()).Group == "节点选择" && secured.puts == 0 && secured.updates == 0);
        bool rejected = false;
        using (var api = new Controller(9988, "incorrect", CancellationToken.None, new Mock { requiredKey = "demo#key" }))
            try { await api.Read(); }
            catch (Exception ex) { rejected = ex.Message.Contains("401") && !ex.Message.Contains("incorrect"); }
        Ok(rejected);
        foreach (var n in new[] { "HK|中转", "🇭🇰线路", "香港", "Hong Kong", "HKG-01", "港服" })
            Ok(Policy.HongKong(n));
        var alerts = new Alerts();
        var r = new Dictionary<string,int>();
        Ok(!alerts.AllDown(r, 0));
        r["a"] = 0;
        Ok(!alerts.AllDown(r, 2));
        r["b"] = -1;
        Ok(!alerts.AllDown(r, 2));
        r["b"] = 0;
        Ok(alerts.AllDown(r, 2));
        Ok(!alerts.AllDown(r, 2));
        r["a"] = 50;
        Ok(!alerts.AllDown(r, 2));
        r["a"] = 0;
        Ok(alerts.AllDown(r, 2));
        Ok(!alerts.Expired(0, 20));
        Ok(!alerts.Expired(21, 20));
        Ok(alerts.Expired(21, 21));
        Ok(!alerts.Expired(21, 22));
        Ok(alerts.Expired(30, 31));
        Ok(Plan.Parse(new Map()).Deadline == 0);
        Ok(Plan.Parse(new Map { {"subscriptionInfo", new Map { {"Expire", 0} }} }).Deadline == 0);
        var info = new Map { {"Total",100}, {"Download",90} };
        var provider = new Map { {"subscriptionInfo",info} };
        Ok(Plan.Parse(provider).Exhausted == null);
        info["Upload"] = 9;
        Ok(Plan.Parse(provider).Exhausted == false);
        info["Upload"] = 10;
        Ok(alerts.UsedUp(Plan.Parse(provider).Exhausted));
        Ok(!alerts.UsedUp(null));
        Ok(!alerts.UsedUp(true));
        Ok(!alerts.UsedUp(false));
        Ok(alerts.UsedUp(true));
        info["Total"] = 0;
        Ok(Plan.Parse(provider).Exhausted == null);
        info["Total"] = long.MaxValue;
        info["Upload"] = long.MaxValue;
        Ok(Plan.Parse(provider).Exhausted == true);
        var mock = new Mock();
        using (var c = new Controller(9090, "", CancellationToken.None, mock))
        {
            var s = await c.Read();
            Ok(s.Nodes.Count == 3 && s.Nodes.Contains(s.Current));
            Ok((await c.ReadPlan(s)).Deadline == 1800000000);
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
