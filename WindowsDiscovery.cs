using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

sealed class DiscoveryFailure : Exception
{
    public DiscoveryFailure(string reason) : base(reason) { }
}

static class WindowsDiscovery
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CommandLineToArgvW(string command, out int count);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
    static string[] Arguments(string command)
    {
        var p = CommandLineToArgvW(command, out int count);
        if (p == IntPtr.Zero) throw new FormatException();
        try { return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, i * IntPtr.Size))).ToArray(); }
        finally { LocalFree(p); }
    }

    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int kind, uint reserved);

    // IPv4 TCP_TABLE_OWNER_PID_ALL. Each MIB_TCPROW_OWNER_PID has six DWORDs.
    static Dictionary<int,int> Listeners(HashSet<int> clients = null, HashSet<int> connected = null)
    {
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 5, 0);
        var table = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(table, ref size, false, 2, 5, 0) != 0) throw new IOException();
            var owners = new Dictionary<int,int>();
            for (int i = 0; i < Marshal.ReadInt32(table); i++)
            {
                var row = IntPtr.Add(table, 4 + i * 24);
                int state = Marshal.ReadInt32(row);
                int pid = Marshal.ReadInt32(row, 20);
                if (state != 2)
                {
                    // SakuraCat can use a separate Windows service for its core.
                    if (state == 5 && clients != null && clients.Contains(pid)
                        && Marshal.ReadInt32(row, 12) == 0x0100007f)
                        connected.Add(Marshal.ReadByte(row, 16) * 256 + Marshal.ReadByte(row, 17));
                    continue;
                }
                int addr = Marshal.ReadInt32(row, 4);
                if (addr != 0 && addr != 0x0100007f) continue;
                int port = Marshal.ReadByte(row, 8) * 256 + Marshal.ReadByte(row, 9);
                owners[port] = owners.TryGetValue(port, out int other) && other != pid ? -1 : pid;
            }
            return owners;
        }
        finally { Marshal.FreeHGlobal(table); }
    }

    static IEnumerable<string> ConfigPaths(string[] args)
    {
        string dir = Endpoint.Option(args, "d"), file = Endpoint.Option(args, "f");
        if (file != null)
        {
            yield return !Path.IsPathRooted(file) && dir != null ? Path.Combine(dir, file) : file;
            yield break;
        }
        if (dir != null)
        {
            yield return Path.Combine(dir, "config.yaml");
            yield return Path.Combine(dir, "config.yml");
            yield break;
        }
        foreach (var folder in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
        {
            var root = Path.Combine(Environment.GetFolderPath(folder), "SakuraCat");
            foreach (string sub in new[] { "", "config", "core", "clash", "mihomo" })
                yield return Path.Combine(root, sub, "config.yaml");
        }
    }

    static IEnumerable<string> ExistingConfigs(string[] args)
    {
        foreach (string file in ConfigPaths(args))
        {
            if (!Regex.IsMatch(file, @"^[A-Za-z]:[\\/]") || !Regex.IsMatch(file, @"\.ya?ml$", RegexOptions.IgnoreCase)) continue;
            var info = new FileInfo(file);
            if (info.Exists && info.Length <= 8388608 && (info.Attributes & FileAttributes.ReparsePoint) == 0)
                yield return file;
        }
    }

    // No credentials are sent when no configuration was found.
    static async Task<Endpoint> CheckOpenPort(int port, CancellationToken stop, ConnectionReport report)
    {
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            timeout.CancelAfter(1800);
            try
            {
                using (var api = new Controller(port, "", timeout.Token))
                {
                    await api.Read().ConfigureAwait(false);
                    return new Endpoint(port, "");
                }
            }
            catch (Exception ex) { report.Rejected(port, ex); return null; }
        }
    }

    public static async Task<Endpoint> Find(CancellationToken stop, int previousPort, ConnectionReport report)
    {

        var matches = new List<Endpoint>();
        var localPorts = new HashSet<int>();
        var clientPorts = new HashSet<int>();
        int session = Process.GetCurrentProcess().SessionId;
        var roots = new HashSet<int>();
        using (var search = new ManagementObjectSearcher("SELECT Name,ProcessId FROM Win32_Process WHERE SessionId=" + session))
        using (var rows = search.Get())
            foreach (ManagementObject row in rows)
                if (report.Observe((string)row["Name"]))
                    roots.Add((int)(uint)row["ProcessId"]);
        report.Scanned = true;
        if (roots.Count == 0) throw new DiscoveryFailure("当前 Windows 会话中未识别到樱花猫进程，请核对客户端名称和登录用户。");
        var connected = new HashSet<int>();
        report.Stage = "读取本机端口";
        var owners = Listeners(roots, connected);
        // Only try unauthenticated GETs on connections already used by the client.
        localPorts.UnionWith(connected.Where(p => owners.TryGetValue(p, out int owner) && owner > 0));
        report.Stage = "读取进程和控制配置";
        string filter = string.Join(" OR ", roots.Select(id => "ProcessId=" + id + " OR ParentProcessId=" + id));
        using (var search = new ManagementObjectSearcher("SELECT Name,ProcessId,CommandLine FROM Win32_Process WHERE SessionId=" + session + " AND (" + filter + ")"))
        using (var rows = search.Get())
            foreach (ManagementObject row in rows)
            {
                int pid = (int)(uint)row["ProcessId"];
                bool known = roots.Contains(pid) || Regex.IsMatch((string)row["Name"], @"^(clash|mihomo|sakura|core).*\.exe$", RegexOptions.IgnoreCase);
                var ports = owners.Where(x => x.Value == pid).Select(x => x.Key).ToArray();
                localPorts.UnionWith(ports);
                if (known) clientPorts.UnionWith(ports);
                if (!known || ports.Length == 0 || !(row["CommandLine"] is string command)) continue;
                var args = Arguments(command);
                foreach (var file in ExistingConfigs(args).DefaultIfEmpty())
                {
                    var lines = file == null ? Array.Empty<string>() : File.ReadLines(file);
                    var endpoint = Endpoint.Parse(args, lines, ports);
                    if (endpoint != null) matches.Add(endpoint);
                }
            }
        report.Ports(localPorts);
        report.Stage = "验证关联端口";
        stop.ThrowIfCancellationRequested();
        if (matches.Count == 0)
        {
            if (localPorts.Count == 0)
                throw new DiscoveryFailure("已识别樱花猫，尚未发现关联的本机监听端口。");
            // Try the last port first only when it still belongs to the client or its core.
            if (clientPorts.Contains(previousPort))
            {
                var previous = await CheckOpenPort(previousPort, stop, report).ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                if (previous != null) matches.Add(previous);
                localPorts.Remove(previousPort);
            }
            if (matches.Count == 0)
            {
                if (localPorts.Count > 12)
                    throw new DiscoveryFailure("关联端口过多，无法确认控制接口。请暂停后核对高级设置。");
                matches.AddRange(await Task.WhenAll(localPorts.Select(port => CheckOpenPort(port, stop, report))).ConfigureAwait(false));
            }
        }
        stop.ThrowIfCancellationRequested();
        var selected = Endpoint.Select(matches, clientPorts.Contains(previousPort) ? previousPort : 0);
        if (matches.All(m => m == null))
            throw new DiscoveryFailure("已识别樱花猫，关联端口未通过接口验证。请检查控制接口、密钥和代理模式。");
        if (selected == null)
            throw new DiscoveryFailure("发现多个控制接口或配置冲突，无法唯一确认。请暂停后核对高级设置。");
        report.Stage = "复核端口归属";
        if (!Listeners().TryGetValue(selected.Port, out int current)
            || !Endpoint.SameOwner(owners[selected.Port], current))
            throw new DiscoveryFailure("检测期间控制端口已关闭或所属进程发生变化。");
        return selected;
    }
}
