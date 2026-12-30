using System;
using System.Net;
using System.IO;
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
        if (e.ValueKind == JsonValueKind.True || e.ValueKind == JsonValueKind.False) return e.GetBoolean();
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
class ReleaseMock : HttpMessageHandler
{
    public bool clean;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        clean = request.RequestUri.AbsoluteUri == Updates.Latest && request.Method == HttpMethod.Get
            && request.Headers.Authorization == null && request.Headers.UserAgent.Any();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(@"{""tag_name"":""v0.1.10"",""body"":""本次更新：优化启动速度。\r\n其他内容"",""draft"":false,""prerelease"":false}")
        });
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
    static void CheckUpgrade()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var src = Directory.CreateDirectory(Path.Combine(root, "新版")).FullName;
            var dst = Directory.CreateDirectory(Path.Combine(root, "原目录")).FullName;
            var a = Path.Combine(src, "NodeWatchSakura.exe");
            var b = Path.Combine(dst, "NodeWatchSakura.exe");
            var old = new Version("0.1.5.0");
            var next = new Version("0.2.1.0");
            Ok(Upgrade.Eligible(a, b, b, old, next));
            Ok(!Upgrade.Eligible(a, b, a, old, next));
            Ok(!Upgrade.Eligible(a, b, null, next, old));
            Ok(!Upgrade.Eligible(a, b, null, next, next));
            Ok(!Upgrade.Eligible(b, b, null, old, next));
            File.WriteAllText(b, "old");
            File.WriteAllText(b + ".config", "old-config");
            File.WriteAllText(a, "new");
            var steps = "";
            void Run(bool fail) => Upgrade.Install(src, dst, () => steps += "stop", () =>
            {
                steps += "start";
                if (fail) throw new IOException("failed");
            }, () => steps += "restore");
            try { Run(false); Ok(false); } catch (FileNotFoundException) { Ok(steps == ""); }
            File.WriteAllText(a + ".config", "new-config");
            try { Run(true); Ok(false); } catch (IOException) { Ok(steps == "stopstartrestore"); }
            Ok(File.ReadAllText(b) == "old" && File.ReadAllText(b + ".config") == "old-config");
            steps = "";
            Run(false);
            Ok(steps == "stopstart" && File.ReadAllText(b) == "new" && File.ReadAllText(b + ".config") == "new-config");
        }
        finally { Directory.Delete(root, true); }
    }

    static async Task Main()
    {
        CheckUpgrade();
        Ok(Dashboard.DelayText(null) == "—" && Dashboard.DelayColor(null) == "Muted");
        Ok(Dashboard.DelayText(-1) == "未知" && Dashboard.DelayColor(-1) == "Muted");
        Ok(Dashboard.DelayText(0) == "超时" && Dashboard.DelayColor(0) == "Bad");
        Ok(Dashboard.DelayText(150) == "150 ms" && Dashboard.DelayColor(150) == "Good");
        Ok(Dashboard.DelayColor(151) == "Slow" && Dashboard.DelayColor(300) == "Slow");
        Ok(Dashboard.DelayColor(301) == "Bad");
        var schedule = new MonitorSchedule();
        var now = DateTime.UtcNow;
        Ok(schedule.Enabled && schedule.Automatic);
        Ok(!schedule.Begin(now, false, false));
        Ok(schedule.Begin(now, true, false));
        schedule.Retry(now);
        Ok(!schedule.Begin(now.AddSeconds(14), true, false));
        Ok(!schedule.Begin(now.AddSeconds(15), true, true));
        Ok(schedule.Begin(now.AddSeconds(15), true, false));
        Ok(!schedule.Begin(now.AddSeconds(314), true, false));
        Ok(schedule.Begin(now.AddSeconds(315), true, false));
        Ok(!schedule.Begin(now.AddSeconds(316), false, false));
        Ok(schedule.Begin(now.AddSeconds(317), true, false));
        var legacy = new[] { "9090", "", "True", "False" };
        schedule.Restore(legacy, false);
        Ok(schedule.Enabled && schedule.Automatic);
        schedule.Restore(legacy, true);
        Ok(!schedule.Enabled && !schedule.Automatic);
        schedule.Restore(new[] { "39797", "", "True", "False", "True" }, false);
        Ok(schedule.Enabled && schedule.Automatic);
        schedule.Restore(new[] { "9090", "", "True", "False", "True", "v2" }, false);
        Ok(!schedule.Enabled && schedule.Automatic);
        Ok(!schedule.Begin(now.AddHours(1), true, false));
        schedule.Restore(new[] { "39797", "", "False", "True", "False" }, true);
        Ok(schedule.Enabled && !schedule.Automatic);
        var fixture = Environment.GetEnvironmentVariable("NODEWATCH_RELEASE_JSON");
        if (!string.IsNullOrEmpty(fixture))
        {
            var published = Updates.Parse(System.IO.File.ReadAllText(fixture)).Version;
            Console.WriteLine("GitHub release v" + published + ", update for v0.1.2: "
                + Updates.ShouldPrompt(published, new Version("0.1.2.0"), "", false)
                + ", update for v0.1.5: " + Updates.ShouldPrompt(published, new Version("0.1.5.0"), "", false)
                + ", manual update for v0.2.4: " + Updates.ShouldPrompt(published, new Version("0.2.4.0"), "", true));
        }
        var github = new ReleaseMock();
        var release = await Updates.Check(CancellationToken.None, github);
        var latest = release.Version;
        Ok(release.Summary == "优化启动速度。");
        Ok(Updates.Brief(null) == Updates.Brief("下载链接") && Updates.Brief(null).Length > 0);
        Ok(Updates.Brief("本次更新：  \n其他内容") == Updates.Brief(null));
        Ok(Updates.Brief("## 标题\n本次更新: A & B   改进\n---") == "A & B 改进");
        Ok(Updates.Brief("本次更新：" + new string('好', 41)) == new string('好', 39) + "…");
        Ok(Updates.Brief("本次更新：" + new string('好', 38) + "😀多字").EndsWith("😀…"));
        var notes = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "RELEASE.md"));
        var brief = Updates.Brief(notes);
        Ok(brief != Updates.Brief(null) && !brief.EndsWith("…") && notes.Contains("本次更新：" + brief));
        var current = new Version("0.1.5.0");
        Ok(github.clean && latest.ToString() == "0.1.10");
        Ok(Updates.ShouldPrompt(latest, current, "", false));
        Ok(!Updates.ShouldPrompt(latest, current, "0.1.10", false));
        Ok(Updates.ShouldPrompt(latest, current, "0.1.10", true));
        Ok(Updates.ShouldPrompt(latest, current, "0.1.9", false));
        Ok(!Updates.ShouldPrompt(new Version("0.1.5"), current, "", true));
        Ok(!Updates.ShouldPrompt(new Version("0.1.4"), current, "", false));
        foreach (var bad in new[] { "v0.2.0-rc1", "v0.2.0/redirect", "latest", "v0.2" })
        {
            try { Updates.Parse("{\"tag_name\":\"" + bad + "\",\"draft\":false,\"prerelease\":false}"); Ok(false); }
            catch (FormatException) { Ok(true); }
        }
        foreach (var flags in new[] { "\"draft\":true,\"prerelease\":false", "\"draft\":false,\"prerelease\":true", "\"draft\":false" })
        {
            try { Updates.Parse("{\"tag_name\":\"v1.0.0\"," + flags + "}"); Ok(false); }
            catch (FormatException) { Ok(true); }
        }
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
        foreach (var client in new[] { "SakuraCat.exe", "樱花猫.exe", "樱花喵.exe", "SakuraCat 1.6.2.exe",
            "SakuraCat (1).exe", "Sakura-Cat-Desktop-v1.6.2 (2).EXE", "SakuraCatCore.exe",
            "com.sakuracat.app.exe", "COM.SakuraCat.App.EXE", "com.sakuracat.app (1).exe",
            "com.sakuracat.uuuu.exe", "com.sakuracat.windows.exe", "com.sakuracat.application.exe",
            "com.sakuracat.app.desktop.exe", "com.sakuracat.win_64-beta-v1.2.3 (2).exe" })
            Ok(Endpoint.IsClient(client));
        foreach (var unrelated in new[] { "OtherSakuraCat.exe", "SakuraCatSetup.exe", "SakuraCat.exe.bak", "clash.exe", "SakuraCat (abc).exe",
            "com.sakuracat.app.updater.exe", "comXsakuracatXapp.exe", "other.com.sakuracat.app.exe",
            "com.sakuracat.exe", "com.sakuracat..exe", "com.sakuracat.app..desktop.exe",
            "com.sakuracat.setup.exe", "com.sakuracat.uuuu.exe.bak", "com.sakuracat.app/other.exe" })
            Ok(!Endpoint.IsClient(unrelated));
        Ok(Endpoint.Select(new[] { detected, cli }, detected.Port) == detected);
        Ok(Endpoint.Select(new[] { detected, cli }, 0) == null);
        Ok(Endpoint.Select(new[] { detected, cli }, 9090) == null);
        Ok(Endpoint.Select(new[] { detected, new Endpoint(detected.Port, "other") }, detected.Port) == null);
        Ok(Endpoint.Select(new[] { cli, null }, detected.Port) == cli);
        Ok(Endpoint.Select(new Endpoint[] { null }, detected.Port) == null);
        Ok(Endpoint.SameOwner(101, 101) && !Endpoint.SameOwner(101, 102) && !Endpoint.SameOwner(-1, -1));
        Ok(Updates.ShouldPrompt(new Version("0.2.2"), new Version("0.2.1.0"), "", true));
        var secured = new Mock { requiredKey = "demo#key" };
        using (var api = new Controller(detected.Port, detected.Key, CancellationToken.None, secured))
            Ok((await api.Read()).Group == "节点选择" && secured.puts == 0 && secured.updates == 0);
        var report = new ConnectionReport();
        Ok(!report.Observe("chrome.exe") && !report.Observe(@"C:\private\SakuraCat.exe"));
        Ok(!report.Observe("com.sakuracat.app.updater.exe"));
        report.Scanned = true;
        string missing = report.Render("未识别进程");
        Ok(missing.Contains("疑似 com.sakuracat.app.updater.exe") && !missing.Contains("chrome") && !missing.Contains("private"));
        Ok(report.Observe("com.sakuracat.uuuu.exe") && report.Observe("com.sakuracat.uuuu.exe"));
        report.Ports(Array.Empty<int>());
        Ok(report.Render("无端口").Contains("关联端口 无"));
        report.Ports(new[] { 9988, 7890, 9988 });
        report.Rejected(7890, new TaskCanceledException("private"));
        Ok(ConnectionReport.Describe(new HttpRequestException("secret")).Equals("连接失败"));
        Ok(!ConnectionReport.Describe(new Exception("private")).Contains("private"));
        bool rejected = false;
        using (var api = new Controller(9988, "incorrect", CancellationToken.None, new Mock { requiredKey = "demo#key" }))
            try { await api.Read(); }
            catch (Exception ex) { report.Rejected(9988, ex); rejected = ex.Message.Contains("401") && !ex.Message.Contains("incorrect"); }
        Ok(rejected);
        string failure = report.Render("未通过");
        Ok(failure.Contains("进程 com.sakuracat.uuuu.exe\n关联端口 7890、9988\n"));
        Ok(failure.Contains("7890 超时") && failure.Contains("9988 HTTP 401 需认证"));
        Ok(!failure.Contains("private") && !failure.Contains("incorrect") && !failure.Contains("demo#key"));
        report.Selected = 9988;
        Ok(report.Render().Contains("控制接口 9988 验证通过") && !report.Render().Contains("超时"));
        Ok(new ConnectionReport { Manual = true, Selected = 9090 }.Render().StartsWith("手动配置"));
        Ok(Updates.ShouldPrompt(new Version("0.2.5"), new Version("0.2.4.0"), "", true));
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
