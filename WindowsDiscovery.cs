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
    static async Task<Endpoint> CheckOpenPort(int port, CancellationToken stop)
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
            catch (Exception) { return null; }
        }
    }

    public static async Task<Endpoint> Find(CancellationToken stop)
    {

        var matches = new List<Endpoint>();
        var localPorts = new HashSet<int>();
        int session = Process.GetCurrentProcess().SessionId;
        var roots = new HashSet<int>();
        using (var search = new ManagementObjectSearcher("SELECT Name,ProcessId FROM Win32_Process WHERE SessionId=" + session))
        using (var rows = search.Get())
            foreach (ManagementObject row in rows)
                if (Regex.IsMatch((string)row["Name"], @"^(sakura[ _-]?cat|樱花猫|樱花喵)([-_ ]?(service|core|client|desktop))?\.exe$", RegexOptions.IgnoreCase))
                    roots.Add((int)(uint)row["ProcessId"]);
        if (roots.Count == 0) return null;
        var connected = new HashSet<int>();
        var owners = Listeners(roots, connected);
        // Only try unauthenticated GETs on connections already used by the client.
        localPorts.UnionWith(connected.Where(p => owners.TryGetValue(p, out int owner) && owner > 0));
        string filter = string.Join(" OR ", roots.Select(id => "ProcessId=" + id + " OR ParentProcessId=" + id));
        using (var search = new ManagementObjectSearcher("SELECT Name,ProcessId,CommandLine FROM Win32_Process WHERE SessionId=" + session + " AND (" + filter + ")"))
        using (var rows = search.Get())
            foreach (ManagementObject row in rows)
            {
                int pid = (int)(uint)row["ProcessId"];
                bool known = roots.Contains(pid) || Regex.IsMatch((string)row["Name"], @"^(clash|mihomo|sakura|core).*\.exe$", RegexOptions.IgnoreCase);
                var ports = owners.Where(x => x.Value == pid).Select(x => x.Key).ToArray();
                localPorts.UnionWith(ports);
                if (!known || ports.Length == 0 || !(row["CommandLine"] is string command)) continue;
                var args = Arguments(command);
                foreach (var file in ExistingConfigs(args).DefaultIfEmpty())
                {
                    var lines = file == null ? Array.Empty<string>() : File.ReadLines(file);
                    var endpoint = Endpoint.Parse(args, lines, ports);
                    if (endpoint != null) matches.Add(endpoint);
                }
            }
        stop.ThrowIfCancellationRequested();
        if (matches.Count == 0 && localPorts.Count > 0 && localPorts.Count <= 12)
            matches.AddRange(await Task.WhenAll(localPorts.Select(port => CheckOpenPort(port, stop))).ConfigureAwait(false));
        stop.ThrowIfCancellationRequested();
        var selected = Endpoint.Unique(matches);
        if (selected == null && matches.All(m => m == null))
            throw new InvalidOperationException("已找到樱花猫，关联端口 " + localPorts.Count + " 个，未验证到可用接口。请检查本机密钥或手动填写。");
        if (selected == null || !Listeners().TryGetValue(selected.Port, out int current)
            || current != owners[selected.Port]) return null;
        return selected;
    }
}
