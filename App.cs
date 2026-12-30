using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;
class MonitorForm : Form
{
    const string AppName = "NodeWatchSakura";
    static readonly bool Preview = string.Equals(Path.GetFileName(Application.ExecutablePath), "NW014Test.exe", StringComparison.OrdinalIgnoreCase);
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Preview ? "NodeWatchSakura-Test014" : AppName);
    static string FileAt(string n)
    {
        return Path.Combine(Folder, n);
    }
    readonly NumericUpDown port = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = 9090 };
    readonly TextBox key = new TextBox { UseSystemPasswordChar = true };
    readonly Button detect = new Button { Text = "自动检测" };
    readonly Button read = new Button { Text = "读取节点" }, check = new Button { Text = "只测速一次" }, start = new Button { Text = "启动监测" }, save = new Button { Text = "保存名单" };
    readonly CheckBox auto = new CheckBox { Text = "登录时启动" }, all = new CheckBox { Text = "全部非香港节点", Checked = true };
    readonly Label status = new Label { Text = "未连接", ForeColor = Color.DarkSlateBlue, AutoEllipsis = true };
    readonly CheckedListBox nodes = new CheckedListBox { CheckOnClick = true, IntegralHeight = false, HorizontalScrollbar = true };
    readonly TextBox log = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
    readonly Timer timer = new Timer { Interval = 3000 };
    readonly NotifyIcon tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "樱花猫节点监测", Visible = true };
    HashSet<string> pool = new HashSet<string>();
    readonly Alerts alerts = new Alerts();
    readonly DateTimePicker expiry = new DateTimePicker { ShowCheckBox = true, Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm", Checked = false };
    long manualExpiry;
    void Notify(string title, string message)
    {
        Log(title + " " + message);
        try { Notice.Popup(title, message); }
        catch (Exception) { Log("Windows 通知未能显示"); }
    }
    void CheckExpiry(long seconds, string source)
    {
        if (alerts.Expired(seconds, DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
            Notify(Notice.Expired, Notice.DateMessage(source, DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime));
    }
    State displayed;
    bool busy, quitting, waiting;
    readonly MonitorSchedule schedule = new MonitorSchedule();
    bool running { get => schedule.Enabled; set => schedule.Enabled = value; }
    bool automatic { get => schedule.Automatic; set => schedule.Automatic = value; }
    string bound = "";
    CancellationTokenSource cancellation;
    string Binding()
    {
        return port.Value + "|" + key.Text;
    }
    void Add(Control c, int x, int y, int w, int h)
    {
        c.SetBounds(x, y, w, h);
        Controls.Add(c);
    }
    void Info(string text, int x, int y, int w)
    {
        Add(new Label { Text = text }, x, y, w, 26);
    }
    void Log(string text)
    {
        var line = DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + text + Environment.NewLine;
        if (log.TextLength > 45000)
            log.Clear();
        log.AppendText(NodeLabel.Display(line));
        try
        {
            string path = FileAt("运行.log");
            if (File.Exists(path) && new FileInfo(path).Length > 500000)
                File.WriteAllText(path, "");
            File.AppendAllText(path, line);
        }
        catch { }
    }
    void Write(string file, string[] lines)
    {
        string p = FileAt(file), tmp = p + ".tmp";
        File.WriteAllLines(tmp, lines, Encoding.UTF8);
        if (File.Exists(p))
            File.Replace(tmp, p, p + ".bak");
        else
            File.Move(tmp, p);
    }
    void Persist()
    {
        var token = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Text), null, DataProtectionScope.CurrentUser));
        Write("settings.txt", new[] { port.Value.ToString(), token, all.Checked.ToString(), running.ToString(), automatic.ToString(), "v2" });
    }
    void LoadSettings()
    {
        if (File.Exists(FileAt("pool.txt")))
            pool = new HashSet<string>(File.ReadAllLines(FileAt("pool.txt")));
        if (!File.Exists(FileAt("settings.txt")))
            return;
        var a = File.ReadAllLines(FileAt("settings.txt"));
        port.Value = int.Parse(a[0]);
        key.Text = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(a[1]), null, DataProtectionScope.CurrentUser));
        all.Checked = bool.Parse(a[2]);
        schedule.Restore(a, File.Exists(FileAt("pool.txt")));
        if (!automatic) bound = Binding();
    }
    void PaintNodes(State s)
    {
        displayed = s;
        nodes.BeginUpdate();
        nodes.Items.Clear();
        foreach (string n in s.Nodes)
            nodes.Items.Add(new NodeLabel(n), all.Checked || pool.Contains(n));
        nodes.EndUpdate();
        status.Text = "当前  " + NodeLabel.Display(s.Current) + "     ·     非香港实体节点 " + s.Nodes.Count;
    }
    void SavePool()
    {
        if (!all.Checked)
        {
            var sel = new HashSet<string>(nodes.CheckedItems.Cast<NodeLabel>().Select(label => label.Name));
            if (sel.Count == 0)
                throw new Exception("请至少勾选一个节点");
            pool = sel;
        }
        else if (displayed != null)
            pool = new HashSet<string>(displayed.Nodes);
        Write("pool.txt", pool.ToArray());
        Persist();
    }
    void ControlsState()
    {
        bool idle = !running && !busy, ready = displayed != null && Binding() == bound;
        port.Enabled = key.Enabled = read.Enabled = detect.Enabled = idle;
        all.Enabled = save.Enabled = check.Enabled = idle && ready;
        nodes.Enabled = idle && ready && !all.Checked;
        start.Enabled = !Preview && (running || (idle && (Binding() == bound || automatic)));
        start.Text = running ? "暂停监测" : "启动监测";
        tray.Text = running ? (waiting ? "樱花猫 · 等待连接" : "樱花猫 · 监测中") : "樱花猫 · 已暂停";
    }
    void Toggle()
    {
        try
        {
            if (running)
            {
                running = false;
                cancellation?.Cancel();
                waiting = false;
                status.Text = "已暂停";
                Persist();
                Log("已暂停");
            }
            else if (!busy && (automatic || Binding() == bound))
            {
                if (displayed != null && Binding() == bound) SavePool();
                running = true;
                Persist();
                schedule.Due = DateTime.MinValue;
                Log("已启用，每 5 分钟检测");
                Tick();
            }
        }
        catch (Exception e) { running = false; Log(e.Message); }
        ControlsState();
    }
    readonly Button update = new Button { Text = "检查更新" };
    readonly ToolStripMenuItem updateMenu = new ToolStripMenuItem("检查更新");
    readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    DateTime nextUpdate = DateTime.MinValue;
    Form updatePrompt;
    async void CheckUpdates(bool manual)
    {
        if (lifetime.IsCancellationRequested || Preview || !update.Enabled) return;
        if (updatePrompt != null) { if (manual) updatePrompt.Activate(); return; }
        update.Enabled = updateMenu.Enabled = false;
        update.Text = "检查中…";
        try
        {
            var latest = await Task.Run(() => Updates.Check(lifetime.Token));
            if (lifetime.IsCancellationRequested) return;
            nextUpdate = DateTime.UtcNow.AddDays(1);
            string dismissed = "";
            if (!manual && File.Exists(FileAt("dismissed.txt")))
                dismissed = File.ReadAllText(FileAt("dismissed.txt")).Trim();
            if (Updates.ShouldPrompt(latest.Version, Updates.Current, dismissed, manual))
                ShowUpdate(latest.Version, latest.Summary);
            else if (manual) Log("当前版本 v" + Updates.Current.ToString(3) + "，暂无更新。");
        }
        catch (Exception)
        {
            if (lifetime.IsCancellationRequested) return;
            nextUpdate = DateTime.UtcNow.AddHours(1);
            Log("无法检查 GitHub 更新，稍后重试。节点监测不受影响。");
        }
        finally
        {
            if (!lifetime.IsCancellationRequested)
            {
                update.Enabled = updateMenu.Enabled = true;
                update.Text = "检查更新";
            }
        }
    }
    void ShowUpdate(Version latest, string summary)
    {
        Log("发现新版 v" + latest + "，可在 GitHub 下载。");
        var dialog = new Form {
            Text = "NodeWatch 有新版本", Font = Font, AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi, ClientSize = new Size(425, 194),
            StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false
        };
        var open = new Button { Text = "前往 GitHub 下载", Bounds = new Rectangle(254, 142, 150, 34) };
        var later = new Button { Text = "稍后提醒", Bounds = new Rectangle(136, 142, 108, 34) };
        var skip = new Button { Text = "跳过此版本", Bounds = new Rectangle(18, 142, 108, 34) };
        dialog.Controls.Add(new Label { Text = "当前版本 v" + Updates.Current.ToString(3) + "     最新正式版 v" + latest,
            Bounds = new Rectangle(20, 15, 390, 24) });
        dialog.Controls.Add(new Label { Text = "本次更新　" + summary, UseMnemonic = false,
            AutoEllipsis = true, Bounds = new Rectangle(20, 48, 390, 46) });
        dialog.Controls.Add(new Label { Text = "下载后请从托盘退出旧版，再解压覆盖原程序。",
            Bounds = new Rectangle(20, 105, 390, 25) });
        dialog.Controls.AddRange(new Control[] { open, later, skip });
        open.Click += (s, e) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updates.Release + latest) { UseShellExecute = true });
                dialog.Close();
            }
            catch { MessageBox.Show(dialog, "请在浏览器打开 " + Updates.Release + latest); }
        };
        later.Click += (s, e) => dialog.Close();
        skip.Click += (s, e) =>
        {
            try { Write("dismissed.txt", new[] { latest.ToString() }); }
            catch { Log("未能保存跳过设置。"); }
            dialog.Close();
        };
        dialog.FormClosed += (s, e) => updatePrompt = null;
        updatePrompt = dialog;
        dialog.Show();
    }
    void Tick()
    {
        if (running && manualExpiry > 0) CheckExpiry(manualExpiry, "手填到期时间");
        bool up = NetworkInterface.GetIsNetworkAvailable();
        if (up && DateTime.UtcNow >= nextUpdate) CheckUpdates(false);
        if (running && !up && !busy && !waiting)
        {
            waiting = true;
            status.Text = "等待网络连接，联网后自动继续";
            ControlsState();
        }
        if (!schedule.Begin(DateTime.UtcNow, up, busy)) return;
        status.Text = automatic ? "正在自动检测樱花猫…" : "正在连接控制接口…";
        Run(2);
    }
    async void Run(int mode, bool detectNow = false)
    {
        if (busy)
            return;
        busy = true;
        ControlsState();
        cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        bool discovering = detectNow || automatic, connected = false;
        try
        {
            Endpoint found = null;
            if (discovering)
            {
                if (mode == 0 || !waiting) Log("正在检测樱花猫控制接口…");
                found = await Task.Run(() => WindowsDiscovery.Find(ct), ct);
                ct.ThrowIfCancellationRequested();
                if (found == null)
                {
                    if (mode != 2 || !waiting) Log("未找到唯一可确认的樱花猫控制接口，请确认客户端已启动。");
                    return;
                }
            }
            using (var api = new Controller(found?.Port ?? (int)port.Value, found?.Key ?? key.Text.Trim(), ct))
            {
                var initial = await api.Read();
                ct.ThrowIfCancellationRequested();
                connected = true;
                if (found != null)
                {
                    bool changed = !automatic || port.Value != found.Port || key.Text != found.Key;
                    port.Value = found.Port;
                    key.Text = found.Key;
                    automatic = true;
                    discovering = false;
                    if (changed || mode == 0)
                        Log("已验证控制端口 " + found.Port + (found.Key.Length == 0 ? "，接口无需密钥" : "，已回填密钥"));
                    if ((changed || !File.Exists(FileAt("settings.txt"))) && mode != 0) Persist();
                }
                if (mode == 2)
                {
                    if (waiting || displayed == null) Log("已连接樱花猫，开始监测，每 5 分钟检测一次");
                    waiting = false;
                    bound = Binding();
                    PaintNodes(initial);
                }
                if (mode == 0)
                {
                    bound = Binding();
                    PaintNodes(initial);
                    Persist();
                    Log("读取成功 " + initial.Group + "。核对当前节点与樱花猫一致后再启动。");
                    return;
                }
                if (mode == 1)
                    SavePool();
                if (mode == 2)
                {
                    bool updated = await api.Refresh(initial);
                    Log(updated ? "已请求更新关联 HTTP 订阅" : "未发现可单独更新的 HTTP 订阅，读取客户端现有节点");
                    if (updated)
                        await Task.Delay(1500, ct);
                    var plan = await api.ReadPlan(initial);
                    ct.ThrowIfCancellationRequested();
                    if (manualExpiry == 0) CheckExpiry(plan.Deadline, "订阅到期时间");
                    if (alerts.UsedUp(plan.Exhausted)) Notify(Notice.Quota, Notice.QuotaMessage);
                    if (!plan.Exhausted.HasValue || (manualExpiry == 0 && plan.Deadline == 0))
                        Log("未获取" + (!plan.Exhausted.HasValue ? "流量数据 " : "") + (manualExpiry == 0 && plan.Deadline == 0 ? "到期时间" : "") + "，缺失项不判断");
                }
                State s = await api.Read();
                ct.ThrowIfCancellationRequested();
                if (!initial.Same(s))
                {
                    await Task.Delay(1500, ct);
                    if (!s.Same(await api.Read()) || s.Group != initial.Group || s.Mode != initial.Mode || s.Current != initial.Current)
                        throw new Exception("列表或选择变化，保留原名单并跳过");
                }
                ct.ThrowIfCancellationRequested();
                bound = Binding();
                PaintNodes(s);
                var list = s.Nodes.Where(n => all.Checked || pool.Contains(n)).ToList();
                if (list.Count == 0)
                    throw new Exception("名单全部缺失，已保留备份并跳过");
                if (mode == 2 && !pool.SetEquals(list))
                {
                    await Task.Delay(1000, ct);
                    if (!s.Same(await api.Read()))
                        throw new Exception("名单不稳定，本轮跳过");
                    ct.ThrowIfCancellationRequested();
                    Write("pool.txt", list.ToArray());
                    pool = new HashSet<string>(list);
                    Log("已同步名单，保留上次备份");
                }
                Log("检测 " + list.Count + " 个节点，当前 " + s.Current);
                var times = new Dictionary<string, int>();
                for (int i = 0; i < list.Count; i += 5)
                {
                    var batch = list.Skip(i).Take(5).ToArray();
                    var results = await Task.WhenAll(batch.Select(n => api.Probe(n)));
                    ct.ThrowIfCancellationRequested();
                    for (int j = 0; j < batch.Length; j++)
                        times[batch[j]] = results[j];
                    status.Text = "检测中  " + times.Count + " / " + list.Count + "     ·     当前 " + NodeLabel.Display(s.Current);
                }
                int current;
                string state = !times.TryGetValue(s.Current, out current) ? "池外，保持手选" : current == 0 ? "超时" : current < 0 ? "未知" : current + " ms";
                var valid = times.Where(x => x.Value > 0).OrderBy(x => x.Value).ToList();
                status.Text = "当前 " + NodeLabel.Display(s.Current) + "  " + state + "    ·    可用 " + valid.Count + " / " + list.Count;
                Log(status.Text + "，超时 " + times.Values.Count(v => v == 0) + "，未知 " + times.Values.Count(v => v < 0));
                if (valid.Count > 0)
                    Log("最低延迟 " + valid[0].Key + "  " + valid[0].Value + " ms");
                Log("超时示例 " + (times.FirstOrDefault(x => x.Value == 0).Key ?? "无"));
                if (mode == 2 && NetworkInterface.GetIsNetworkAvailable() && alerts.AllDown(times, list.Count))
                    Notify(Notice.Down, Notice.DownMessage(list.Count));
                var target = Policy.Target(s.Current, list, times);
                if (mode == 1 || target == null)
                {
                    Log(mode == 1 ? "手动测速完成，未切换" : "保持当前节点");
                    return;
                }
                ct.ThrowIfCancellationRequested();
                if (!NetworkInterface.GetIsNetworkAvailable())
                    return;
                await api.Switch(s, target);
                Log("已确认切换到 " + target);
                status.Text = "已切换到 " + NodeLabel.Display(target);
            }
        }
        catch (OperationCanceledException) { if (!ct.IsCancellationRequested) Log("控制接口响应超时，跳过本轮"); }
        catch (InvalidOperationException ex) when (discovering && ex.Message.StartsWith("已找到樱花猫")) { Log(ex.Message); }
        catch (Exception) when (discovering) { Log("自动检测未通过，请检查客户端配置、密钥和代理模式。原设置已保留。"); }
        catch (System.Net.Http.HttpRequestException) { Log("本地接口连接失败，请确认樱花猫已启动并开放 Clash 控制端口。"); }
        catch (Exception e) { Log(e is ArgumentException || e is InvalidOperationException ? "接口数据或参数无效，跳过本轮" : e.Message); }
        finally
        {
            if (mode == 2 && running && !connected && !ct.IsCancellationRequested)
            {
                schedule.Retry(DateTime.UtcNow);
                status.Text = "等待樱花猫控制接口，15 秒后自动重试。暂停后可手动配置";
                if (!waiting) Log(status.Text);
                waiting = true;
            }
            busy = false;
            cancellation.Dispose();
            cancellation = null;
            ControlsState();
        }
    }
    void Reveal()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }
    public MonitorForm()
    {
        Directory.CreateDirectory(Folder);
        Text = "樱花猫节点监测  ·  NodeWatch " + Updates.Current.ToString(3);
        Font = new Font("Microsoft YaHei UI", 9);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(810, 535);
        BackColor = Color.FromArgb(247, 248, 252);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Add(new Label { Text = "樱花猫   /   节点选择", Font = new Font(Font.FontFamily, 15, FontStyle.Bold) }, 20, 15, 260, 38);
        Info("手填到期时间", 289, 23, 98);
        Add(expiry, 389, 18, 190, 28);
        var apply = new Button { Text = "保存", Enabled = false };
        Add(apply, 585, 17, 60, 30);
        try
        {
            if (File.Exists(FileAt("expiry.txt")) && long.TryParse(File.ReadAllText(FileAt("expiry.txt")), out long saved) && saved > 0)
            {
                expiry.Value = DateTimeOffset.FromUnixTimeSeconds(saved).LocalDateTime;
                expiry.Checked = true;
                manualExpiry = saved;
            }
        }
        catch { Log("到期时间读取失败，请重新设置"); }
        expiry.ValueChanged += (sender, args) => apply.Enabled = true;
        apply.Click += (sender, args) =>
        {
            try
            {
                long next = expiry.Checked ? new DateTimeOffset(expiry.Value).ToUnixTimeSeconds() : 0;
                next -= next % 60;
                Write("expiry.txt", new[] { next.ToString() });
                manualExpiry = next;
                Log(next > 0 ? "已保存手填到期时间 " + expiry.Text : "已取消手填，使用订阅到期时间");
                apply.Enabled = false;
            }
            catch { Log("到期时间保存失败"); }
        };
        Add(auto, 660, 17, 134, 28);
        Info("控制端口", 20, 67, 65);
        Add(port, 88, 63, 90, 26);
        Info("本机密钥（可空）", 194, 67, 125);
        key.UseSystemPasswordChar = true;
        Add(key, 320, 63, 109, 26);
        Add(detect, 439, 59, 94, 34);
        Add(read, 542, 59, 115, 34);
        Add(check, 668, 59, 120, 34);
        Add(status, 20, 108, 766, 28);
        Add(all, 20, 143, 180, 29);
        Add(save, 220, 140, 105, 32);
        Info("运行记录", 345, 148, 180);
        Add(update, 672, 140, 116, 32);
        update.Enabled = updateMenu.Enabled = !Preview;
        update.Click += (s, e) => CheckUpdates(true);
        updateMenu.Click += (s, e) => CheckUpdates(true);
        Add(nodes, 20, 182, 305, 282);
        Add(log, 345, 182, 443, 282);
        Add(start, 665, 480, 123, 38);
        start.BackColor = Color.FromArgb(208, 231, 255);
        Info("每 5 分钟检测  ·  仅当前节点超时才切至最低延迟  ·  关闭窗口收至托盘", 20, 490, 640);
        try
        {
            LoadSettings();
        }
        catch { running = automatic = false; Log("配置读取失败，请重新读取并保存"); }
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using (var k = Registry.CurrentUser.OpenSubKey(path))
        {
            auto.Checked = k != null && k.GetValue(AppName) != null;
        }
        if (Preview)
        {
            Text += "  ·  独立测试";
            running = false;
            auto.Checked = auto.Enabled = false;
        }
        auto.Click += (s, e) =>
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(path))
                {
                    if (auto.Checked)
                        k.SetValue(AppName, "\"" + Application.ExecutablePath + "\" --tray");
                    else
                        k.DeleteValue(AppName, false);
                }
            }
            catch { auto.Checked = !auto.Checked; Log("登录启动设置失败"); }
        };
        detect.Click += (s, e) => Run(0, true);
        read.Click += (s, e) => Run(0);
        check.Click += (s, e) => Run(1);
        start.Click += (s, e) => Toggle();
        save.Click += (s, e) => { try { SavePool(); Log("名单已保存"); } catch (Exception ex) { Log(ex.Message); } };
        all.CheckedChanged += (s, e) => { if (displayed != null) PaintNodes(displayed); ControlsState(); };
        port.ValueChanged += (s, e) => { automatic = false; ControlsState(); };
        key.TextChanged += (s, e) => { automatic = false; ControlsState(); };
        tray.DoubleClick += (s, e) => Reveal();
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("打开面板", null, (s, e) => Reveal());
        tray.ContextMenuStrip.Items.Add(updateMenu);
        tray.ContextMenuStrip.Items.Add("暂停监测", null, (s, e) => { if (running) Toggle(); });
        tray.ContextMenuStrip.Items.Add("退出", null, (s, e) => { quitting = true; Close(); });
        FormClosing += (s, e) => { if (!Preview && !quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } else { lifetime.Cancel(); updatePrompt?.Close(); cancellation?.Cancel(); tray.Dispose(); } };
        timer.Tick += (s, e) => Tick();
        timer.Start();
        ControlsState();
        Shown += (s, e) =>
        {
            if (Environment.GetCommandLineArgs().Contains("--tray")) Hide();
            if (Preview) Run(0, true);
            else if (!running) status.Text = "已暂停";
            Tick();
        };
    }
    [STAThread]
    static void Main()
    {
        if (Environment.GetCommandLineArgs().Contains("--demo") || string.Equals(Path.GetFileName(Application.ExecutablePath), "NW013Demo.exe", StringComparison.OrdinalIgnoreCase))
        {
            Application.EnableVisualStyles();
            Notice.Demo();
            return;
        }
        bool first;
        using (var m = new Mutex(true, @"Local\NodeWatchSakura_v1" + (Preview ? "_Test014" : ""), out first))
        {
            if (!first)
            {
                MessageBox.Show("程序已运行，请双击托盘图标。");
                return;
            }
            Application.EnableVisualStyles();
            Application.Run(new MonitorForm());
        }
    }
}

sealed class Notice : Form
{
    public const string Expired = "樱花猫套餐已到期", Quota = "套餐已用尽", Down = "所有节点均不可用";
    public const string QuotaMessage = "本期流量已用尽，请在樱花猫查看重置时间或续费。";
    public static string DateMessage(string source, DateTime date) =>
        source + "为 " + date.ToString("yyyy-MM-dd HH:mm") + "，请核对续费状态。";
    public static string DownMessage(int count) =>
        "监测名单内 " + count + " 个节点全部超时，请检查网络或樱花猫服务。";

    static readonly List<Notice> active = new List<Notice>();
    readonly Timer timeout = new Timer { Interval = 20000 };
    protected override bool ShowWithoutActivation => true;

    void LabelAt(string text, int x, int y, int w, int h, float size, Color color, bool bold = false)
    {
        Controls.Add(new Label { Text = text, Bounds = new Rectangle(x,y,w,h), ForeColor = color,
            Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel) });
    }
    void Card(string title, string message, int top)
    {
        Color accent = title == Down ? Color.FromArgb(184,87,9) : Color.FromArgb(196,41,76);
        Controls.Add(new Panel { BackColor = accent, Bounds = new Rectangle(20,top+18,4,60) });
        LabelAt(title, 40,top+13,390,31,20,Color.FromArgb(24,35,56),true);
        LabelAt(message,40,top+47,424,48,15,Color.FromArgb(65,80,102));
    }
    Notice(bool demo)
    {
        FormBorderStyle = FormBorderStyle.FixedSingle;
        ControlBox = false;
        Text = "";
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.White;
        ClientSize = new Size(484,demo ? 354 : 146);
        StartPosition = demo ? FormStartPosition.CenterScreen : FormStartPosition.Manual;
        Controls.Add(new Panel { BackColor = Color.FromArgb(239,244,251), Bounds = new Rectangle(0,0,484,46) });
        LabelAt("NodeWatch   /   樱花猫",20,12,225,26,15,Color.FromArgb(36,77,145),true);
        Controls[1].BackColor = Controls[0].BackColor;
        Controls[1].BringToFront();
        if (demo)
        {
            LabelAt("通知演示 · 模拟数据",265,13,155,25,14,Color.DarkSlateBlue);
            Controls[2].BackColor = Color.FromArgb(239,244,251);
            Controls[2].BringToFront();
        }
        var close = new Button { Text = "×", FlatStyle = FlatStyle.Flat, Bounds = new Rectangle(438,5,36,36),
            BackColor = Color.FromArgb(239,244,251), ForeColor = Color.DarkSlateGray, Font = new Font("Segoe UI",14) };
        close.FlatAppearance.BorderSize = 0;
        close.Click += (s,e) => Close();
        Controls.Add(close);
        close.BringToFront();
        if (demo) timeout.Interval = 120000;
        timeout.Tick += (s,e) => Close();
        FormClosed += (s,e) => { timeout.Dispose(); active.Remove(this); };
        Shown += (s,e) => timeout.Start();
    }
    public static void Popup(string title, string message)
    {
        var form = new Notice(false);
        form.Card(title,message,46);
        var area = Screen.PrimaryScreen.WorkingArea;
        int y = area.Bottom - form.Height - 16;
        while (active.Any(f => Math.Abs(f.Top - y) < form.Height + 8)) y -= form.Height + 8;
        form.Location = new Point(area.Right - form.Width - 16,Math.Max(area.Top,y));
        active.Add(form);
        form.Show();
    }
    public static void Demo()
    {
        var form = new Notice(true);
        var sample = new Alerts();
        if (sample.Expired(100,101)) form.Card(Expired,DateMessage("订阅到期时间",DateTime.Today),46);
        if (sample.UsedUp(true)) form.Card(Quota,QuotaMessage,148);
        if (sample.AllDown(Enumerable.Range(1,88).ToDictionary(i => i.ToString(), i => 0),88))
            form.Card(Down,DownMessage(88),250);
        foreach (int y in new[] {148,250})
            form.Controls.Add(new Panel { BackColor = Color.FromArgb(224,230,240), Bounds = new Rectangle(20,y,444,1) });
        Application.Run(form);
    }
}
