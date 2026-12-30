using System;

using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

sealed class Endpoint
{
    public readonly int Port;
    public readonly string Key;
    public Endpoint(int port, string key) { Port = port; Key = key; }

    // Accept only simple top-level scalars. Never interpret proxy or provider keys.
    static string Scalar(string line)
    {
        var m = Regex.Match(line, @"^\s*(?:""([^""\\]*)""|'([^']*)'|([^\s#'""{}\[\]]*))\s*(?:#.*)?$");
        if (!m.Success) throw new FormatException();
        return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value;
    }

    public static string Option(string[] args, string name)
    {
        string value = null;
        for (int i = 1; i < args.Length; i++)
        {
            var arg = args[i].TrimStart('-');
            if (!args[i].StartsWith("-")) continue;
            if (arg == name)
            {
                if (++i >= args.Length) throw new FormatException();
                value = args[i];
            }
            else if (arg.StartsWith(name + "=", StringComparison.Ordinal)) value = arg.Substring(name.Length + 1);
        }
        return value;
    }

    // Match nonempty package segments, excluding installer and updater components.
    const string PackagePart = @"(?!(?:setup|installer|updater|uninstall)(?=[. _-]))[a-z0-9_-]+";
    const string PackageName = @"com\.sakuracat\." + PackagePart + @"(?:\." + PackagePart + ")*";

    public static bool IsClient(string name) => Regex.IsMatch(name ?? "",
        @"\A(?:" + PackageName + @"|(?:sakura[ _-]?cat|樱花猫|樱花喵)(?:[-_ ]?(?:service|core|client|desktop))?)(?:[ _-]+v?[0-9]+(?:\.[0-9]+){1,3})?(?: ?\([0-9]+\))?\.exe\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Only choose from current candidates. Never send a cached secret to a reused port.
    public static Endpoint Select(IEnumerable<Endpoint> matches, int previousPort)
    {
        var valid = matches.Where(x => x != null).ToArray();
        return Unique(valid) ?? Unique(valid.Where(x => x.Port == previousPort));
    }

    public static bool SameOwner(int before, int after) => before > 0 && before == after;

    public static Endpoint Unique(IEnumerable<Endpoint> candidates)
    {
        var distinct = candidates.Where(x => x != null).GroupBy(x => new { x.Port, x.Key }).Take(2).ToArray();
        return distinct.Length == 1 ? distinct[0].First() : null;
    }

    public static Endpoint Parse(string[] args, IEnumerable<string> lines, int[] ports)
    {
        string address = null, secret = null;
        foreach (string line in lines)
        {
            var m = Regex.Match(line, @"^(external-controller|secret)\s*:(.*)$");
            if (!m.Success) continue;
            if (m.Groups[1].Value == "secret")
            {
                if (secret != null) return null;
                secret = Scalar(m.Groups[2].Value);
            }
            else
            {
                if (address != null) return null;
                address = Scalar(m.Groups[2].Value);
            }
        }
        address = Option(args, "ext-ctl") ?? address;
        secret = Option(args, "secret") ?? secret ?? "";
        if (secret.Length > 1024 || secret.Any(c => c <= 32 || c >= 127)) return null;
        if (string.IsNullOrEmpty(address)) return null;
        var match = Regex.Match(address, @"^(?:127\.0\.0\.1|localhost|0\.0\.0\.0)?:(\d{1,5})$");
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out int port)
            || port < 1 || port > 65535 || !ports.Contains(port)) return null;
        return new Endpoint(port, secret);
    }
}

// One attempt only. Never retain command lines, paths, response bodies or keys.
sealed class ConnectionReport
{
    readonly HashSet<string> clients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> hints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly SortedDictionary<int,string> errors = new SortedDictionary<int,string>();
    string ports;
    public int Selected;
    public string Stage = "读取进程列表";
    public bool Scanned;
    public bool Manual;

    public bool Observe(string name)
    {
        bool match = Endpoint.IsClient(name);
        if (match) clients.Add(name);
        else if (Regex.IsMatch(name ?? "", @"\A[\w. ()-]*(?:sakura[ _-]?cat|樱花猫|樱花喵)[\w. ()-]*\.exe\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            && !name.Equals("NodeWatchSakura.exe", StringComparison.OrdinalIgnoreCase))
            hints.Add(name);
        return match;
    }

    public void Ports(IEnumerable<int> values)
    {
        var list = values.Distinct().OrderBy(p => p).ToArray();
        ports = list.Length == 0 ? "无" : Limit(list.Select(p => p.ToString()), 6);
    }

    static string Limit(IEnumerable<string> values, int max)
    {
        var items = values.Take(max + 1).ToArray();
        return string.Join("、", items.Take(max)) + (items.Length > max ? " 等" : "");
    }

    public static string Describe(Exception ex)
    {
        if (ex is ControllerIssue issue) return issue.Summary;
        if (ex is OperationCanceledException) return "超时";
        if (ex is System.Net.Http.HttpRequestException) return "连接失败";
        if (ex is UnauthorizedAccessException) return "权限不足";
        if (ex is System.IO.IOException) return "读写失败";
        return "异常（" + ex.GetType().Name + "）";
    }

    public void Rejected(int port, Exception ex)
    {
        lock (errors) errors[port] = Describe(ex);
    }

    public string Render(string failure = null)
    {
        string names = clients.Count > 0 ? Limit(clients.OrderBy(n => n), 3)
            : !Scanned ? "未完成" : hints.Count > 0 ? "未匹配，疑似 " + Limit(hints.OrderBy(n => n), 2) : "未匹配";
        string text = Manual ? "手动配置" : "自动诊断 · 进程 " + names;
        if (ports != null) text += "\n关联端口 " + ports;
        string target = Selected > 0 ? "控制接口 " + Selected : "控制接口";
        if (failure == null) return text + "\n" + target + " 验证通过";
        if (errors.Count > 0 && Selected == 0)
            text += "\n" + Limit(errors.Select(e => e.Key + " " + e.Value), 4);
        return text + "\n" + target + (Selected > 0 || errors.Count > 0 ? " 验证失败 · " : " 未确认 · ") + failure;
    }
}
