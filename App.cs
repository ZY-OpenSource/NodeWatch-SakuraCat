using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using System.Globalization;

public partial class MonitorWindow : Window
{
    const string AppName = "NodeWatchSakura";
    static readonly bool Preview = string.Equals(Path.GetFileName(Forms.Application.ExecutablePath), "NW020Test.exe", StringComparison.OrdinalIgnoreCase);
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Preview ? "NodeWatchSakura-Test020" : AppName);
    static string FileAt(string n)
    {
        return Path.Combine(Folder, n);
    }
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon { Text = "樱花猫节点监测" };
    readonly Dictionary<string, CheckBox> choices = new Dictionary<string, CheckBox>();
    readonly Dictionary<string, TextBlock> delays = new Dictionary<string, TextBlock>();
    bool dark;
    string activeNode;
    int PortNumber
    {
        get
        {
            if (!int.TryParse(port.Text, out var n) || n < 1 || n > 65535)
                throw new Exception("请输入 1 至 65535 之间的控制端口");
            return n;
        }
        set { port.Text = value.ToString(); }
    }
    bool IncludeAll => all.IsChecked == true;
    void UseTheme(bool night)
    {
        dark = night;
        theme.Content = night ? "浅色模式" : "深色模式";
        void Set(string name, string light, string shade)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(night ? shade : light));
            brush.Freeze();
            Resources[name] = brush;
        }
        Set("CanvasColor", "#EFF4F5", "#10181E");
        Set("PanelColor", "#FFFFFF", "#19262E");
        Set("Ink", "#172E35", "#EBF4F5");
        Set("Muted", "#546B76", "#A0B6BF");
        Set("Subtle", "#E9F0F2", "#2B3D47");
        Set("Accent", "#08796F", "#56D6BF");
        Set("Good", "#087451", "#64DEAF");
        Set("Slow", "#995300", "#FFBE6F");
        Set("Bad", "#BD3645", "#FF8996");
    }
    HashSet<string> pool = new HashSet<string>();
    readonly Alerts alerts = new Alerts();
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
    int previousPort, failures;
    string lastFailure;
    readonly MonitorSchedule schedule = new MonitorSchedule();
    bool running { get => schedule.Enabled; set => schedule.Enabled = value; }
    bool automatic { get => schedule.Automatic; set => schedule.Automatic = value; }
    string bound = "";
    CancellationTokenSource cancellation;
    string Binding()
    {
        return port.Text + "|" + key.Password;
    }
    void Log(string text)
    {
        var line = DateTime.Now.ToString("MM-dd HH:mm:ss") + "  " + text + Environment.NewLine;
        if (log.Text.Length > 45000)
            log.Clear();
        log.AppendText(NodeLabel.Display(line));
        log.ScrollToEnd();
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
        if (Preview) return;
        var token = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Password), null, DataProtectionScope.CurrentUser));
        Write("settings.txt", new[] { PortNumber.ToString(), token, IncludeAll.ToString(), running.ToString(), automatic.ToString(), "v2" });
    }
    void LoadSettings()
    {
        if (File.Exists(FileAt("pool.txt")))
            pool = new HashSet<string>(File.ReadAllLines(FileAt("pool.txt")));
        if (!File.Exists(FileAt("settings.txt")))
            return;
        var a = File.ReadAllLines(FileAt("settings.txt"));
        PortNumber = int.Parse(a[0]);
        key.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(a[1]), null, DataProtectionScope.CurrentUser));
        all.IsChecked = bool.Parse(a[2]);
        schedule.Restore(a, File.Exists(FileAt("pool.txt")));
        if (automatic && a.Length > 4 && bool.Parse(a[4])) previousPort = PortNumber;
        if (!automatic) bound = Binding();
    }
    void PaintNodes(State s)
    {
        displayed = s;
        if (!s.Nodes.SequenceEqual(nodes.Children.Cast<DockPanel>().Select(row => (string)row.Tag)))
        {
            nodes.Children.Clear();
            choices.Clear();
            delays.Clear();
            foreach (string name in s.Nodes)
            {
                var row = new DockPanel { Tag = name, Margin = new Thickness(0, 6, 10, 6) };
                var delay = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(delay, Dock.Right);
                var label = new TextBlock { Text = NodeLabel.Display(name), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0,0,6,0) };
                var choice = new CheckBox { Content = label, ToolTip = label.Text };
                row.Children.Add(delay);
                row.Children.Add(choice);
                nodes.Children.Add(row);
                choices[name] = choice;
                delays[name] = delay;
            }
        }
        empty.Visibility = s.Nodes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SetCurrent(s.Current);
        foreach (string name in s.Nodes)
        {
            choices[name].IsChecked = IncludeAll || pool.Contains(name);
            choices[name].IsEnabled = !busy && !running && !IncludeAll;
            ShowDelay(delays[name], null);
        }
        ShowDelay(latency, null);
        available.Text = "—";
        progress.Value = 0;
        status.Text = "已读取 " + s.Nodes.Count + " 个非香港节点";
    }
    void SetCurrent(string name)
    {
        activeNode = name;
        currentNode.Text = NodeLabel.Display(name);
        currentNode.ToolTip = currentNode.Text;
        foreach (var pair in choices)
        {
            var label = (TextBlock)pair.Value.Content;
            label.SetResourceReference(TextBlock.ForegroundProperty, pair.Key == name ? "Accent" : "Ink");
            label.FontWeight = pair.Key == name ? FontWeights.Bold : FontWeights.Normal;
        }
    }
    static void ShowDelay(TextBlock block, int? ms)
    {
        block.Text = Dashboard.DelayText(ms);
        block.SetResourceReference(TextBlock.ForegroundProperty, Dashboard.DelayColor(ms));
    }
    void ReportBatch(Dictionary<string, int> times, int total)
    {
        progress.Maximum = total;
        progress.Value = times.Count;
        available.Text = times.Values.Count(x => x > 0) + " / " + total;
        if (times.TryGetValue(activeNode, out int ms)) ShowDelay(latency, ms);
        status.Text = "测速中   " + times.Count + " / " + total;
    }
    void SavePool()
    {
        if (!IncludeAll)
        {
            var sel = new HashSet<string>(choices.Where(item => item.Value.IsChecked == true).Select(item => item.Key));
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
        port.IsEnabled = key.IsEnabled = read.IsEnabled = detect.IsEnabled = idle;
        all.IsEnabled = save.IsEnabled = check.IsEnabled = idle && ready;
        foreach (var choice in choices.Values) choice.IsEnabled = idle && ready && !IncludeAll;
        start.IsEnabled = !Preview && (running || (idle && (Binding() == bound || automatic)));
        start.Content = running ? "暂停监测" : "启动监测";
        start.Background = running ? (Brush)Resources["Subtle"] : Brushes.Teal;
        start.Foreground = running ? (Brush)Resources["Ink"] : Brushes.White;
        hint.Text = running ? "暂停后可手动操作" : busy ? "请等待本轮完成" : ready ? "可修改节点名单" : "请先检测或读取节点";
        phase.Text = busy ? "检测中" : !running ? "已暂停" : waiting ? "等待连接" : "监测中";
        string tone = busy ? "Accent" : !running ? "Muted" : waiting ? "Slow" : "Good";
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, tone);
        phase.SetResourceReference(TextBlock.ForegroundProperty, tone);
        tray.Text = "樱花猫 · " + phase.Text;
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
                failures = 0;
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
    readonly Forms.ToolStripMenuItem updateMenu = new Forms.ToolStripMenuItem("检查更新");
    readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    DateTime nextUpdate = DateTime.MinValue;
    Window updatePrompt;
    async void CheckUpdates(bool manual)
    {
        if (lifetime.IsCancellationRequested || Preview || !update.IsEnabled) return;
        if (updatePrompt != null) { if (manual) updatePrompt.Activate(); return; }
        update.IsEnabled = updateMenu.Enabled = false;
        update.Content = "检查中…";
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
                update.IsEnabled = updateMenu.Enabled = true;
                update.Content = "检查更新";
            }
        }
    }
    void ShowUpdate(Version latest, string summary)
    {
        Log("发现新版 v" + latest + "，可在 GitHub 下载。");
        var stack = new StackPanel { Margin = new Thickness(22) };
        var dialog = new Window {
            Icon = Icon, Title = "NodeWatch 有新版本", FontFamily = FontFamily, FontSize = 13,
            Background = Background, Foreground = Foreground, Width = 480,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, Content = stack
        };
        ConfigureFocus(dialog);
        dialog.Resources["Accent"] = Resources["Accent"];
        stack.Children.Add(new TextBlock { Text = "v" + Updates.Current.ToString(3) + "   →   v" + latest, FontSize = 22, FontWeight = FontWeights.Bold });
        stack.Children.Add(new TextBlock { Text = "本次更新　" + summary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,14,0,10) });
        stack.Children.Add(new TextBlock { Text = "完整解压后打开新版程序，按提示升级。", TextWrapping = TextWrapping.Wrap });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,20,0,0) };
        stack.Children.Add(actions);
        Button ActionButton(string text)
        {
            var button = new Button { Content = text, Style = (Style)Resources[typeof(Button)], Margin = new Thickness(0,0,8,0), Background = (Brush)Resources["Subtle"], Foreground = Foreground };
            actions.Children.Add(button);
            return button;
        }
        var skip = ActionButton("跳过此版本");
        var later = ActionButton("稍后提醒");
        var open = ActionButton("前往 GitHub 下载");
        open.Background = Brushes.Teal;
        open.Foreground = Brushes.White;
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
        dialog.Closed += (s, e) => updatePrompt = null;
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
        Run(2);
    }
    async void Run(int mode, bool detectNow = false)
    {
        if (busy)
            return;
        busy = true;
        var action = detectNow ? detect : mode == 1 ? check : automatic ? detect : read;
        var original = action.Content;
        action.Content = action == detect ? "检测中…" : mode == 1 ? "测速中…" : "读取中…";
        status.Text = (string)action.Content;
        progress.Value = 0;
        ControlsState();
        cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        bool discovering = detectNow || automatic, connected = false;
        var report = new ConnectionReport { Manual = !discovering };
        string reason = null;
        void ShowReport(string summary)
        {
            if (diagnosis.Text == summary) return;
            diagnosis.Text = summary;
            diagnosis.Visibility = Visibility.Visible;
            Log(summary.Replace("\n", " · "));
        }
        try
        {
            Endpoint found = null;
            if (discovering)
            {
                if (mode == 0 || !waiting) Log("正在检测樱花猫控制接口…");
                int saved = previousPort;
                found = await Task.Run(() => WindowsDiscovery.Find(ct, saved, report), ct);
                ct.ThrowIfCancellationRequested();
            }
            report.Stage = "读取节点";
            report.Selected = found?.Port ?? PortNumber;
            using (var api = new Controller(report.Selected, found?.Key ?? key.Password.Trim(), ct))
            {
                var initial = await api.Read();
                ct.ThrowIfCancellationRequested();
                connected = true;
                ShowReport(report.Render());
                failures = 0;
                previousPort = found?.Port ?? PortNumber;
                if (found != null)
                {
                    bool changed = !automatic || port.Text != found.Port.ToString() || key.Password != found.Key;
                    PortNumber = found.Port;
                    key.Password = found.Key;
                    automatic = true;
                    discovering = false;
                    if (changed || mode == 0 || waiting)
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
                if (mode == 1 && !Preview)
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
                var list = s.Nodes.Where(n => IncludeAll || pool.Contains(n)).ToList();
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
                    {
                        times[batch[j]] = results[j];
                        ShowDelay(delays[batch[j]], results[j]);
                    }
                    ReportBatch(times, list.Count);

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
                SetCurrent(target);
                ShowDelay(latency, times[target]);
                Log("已确认切换到 " + target);
                status.Text = "已切换到 " + NodeLabel.Display(target);
            }
        }
        catch (Exception ex) when (!connected && !ct.IsCancellationRequested)
        {
            reason = ex is DiscoveryFailure ? ex.Message : report.Stage + " · " + ConnectionReport.Describe(ex);
            ShowReport(report.Render(reason));
        }
        catch (OperationCanceledException) { if (!ct.IsCancellationRequested) Log("控制接口响应超时，跳过本轮"); }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (System.Net.Http.HttpRequestException) { Log("本地接口连接失败，请确认樱花猫已启动并开放 Clash 控制端口。"); }
        catch (Exception e) { Log(e is ArgumentException || e is InvalidOperationException ? "接口数据或参数无效，跳过本轮" : e.Message); }
        finally
        {
            if (mode == 2 && running && !connected && !ct.IsCancellationRequested)
            {
                schedule.Retry(DateTime.UtcNow);
                failures++;
                status.Text = "等待樱花猫控制接口，15 秒后第 " + failures + " 次重试。暂停后可手动配置";
                if (failures <= 3 || failures % 10 == 0 || reason != lastFailure)
                    Log(status.Text);
                lastFailure = reason;
                waiting = true;
            }
            if (ct.IsCancellationRequested) status.Text = "已暂停";
            else if (status.Text == (string)action.Content || (status.Text.StartsWith("测速中") && progress.Value < progress.Maximum))
                status.Text = "本轮未完成，请查看运行记录";
            action.Content = original;
            busy = false;
            cancellation.Dispose();
            cancellation = null;
            ControlsState();
        }
    }
    void Reveal()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }
    const string DateFormat = "yyyy-MM-dd HH:mm";
    void ConfigureExpiry()
    {
        expiry.Text = DateTime.Now.ToString(DateFormat, CultureInfo.InvariantCulture);
        try
        {
            if (File.Exists(FileAt("expiry.txt")) && long.TryParse(File.ReadAllText(FileAt("expiry.txt")), out long saved) && saved > 0)
            {
                expiry.Text = DateTimeOffset.FromUnixTimeSeconds(saved).LocalDateTime.ToString(DateFormat, CultureInfo.InvariantCulture);
                manual.IsChecked = true;
                manualExpiry = saved;
            }
        }
        catch { Log("到期时间读取失败，请重新设置"); }
        expiry.TextChanged += (s, e) => apply.IsEnabled = true;
        manual.Click += (s, e) => apply.IsEnabled = true;
        apply.Click += (s, e) =>
        {
            try
            {
                long next = 0;
                if (manual.IsChecked == true)
                {
                    if (!DateTime.TryParseExact(expiry.Text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
                        || value <= new DateTime(1970, 1, 2) || TimeZoneInfo.Local.IsInvalidTime(value))
                    {
                        Log("请输入有效的本机到期时间，格式为 yyyy-MM-dd HH:mm");
                        return;
                    }
                    next = new DateTimeOffset(value).ToUnixTimeSeconds();
                }
                Write("expiry.txt", new[] { next.ToString() });
                manualExpiry = next;
                Log(next > 0 ? "已保存手填到期时间 " + expiry.Text : "已取消手填，使用订阅到期时间");
                apply.IsEnabled = false;
            }
            catch { Log("到期时间保存失败"); }
        };
    }
    // Windows can keep focus cues enabled after a mouse click.
    static void ConfigureFocus(Window window)
    {
        window.Resources["KeyboardRing"] = Visibility.Hidden;
        window.PreviewMouseDown += (s, e) => window.Resources["KeyboardRing"] = Visibility.Hidden;
        window.PreviewKeyDown += (s, e) => window.Resources["KeyboardRing"] = Visibility.Visible;
    }
    public MonitorWindow()
    {
        InitializeComponent();
        ConfigureFocus(this);
        bool firstRun = !Directory.Exists(Folder);
        Directory.CreateDirectory(Folder);
        Title = "樱花猫节点监测  ·  NodeWatch v" + Updates.Current.ToString(3);
        UseTheme(File.Exists(FileAt("dark")));
        theme.Click += (s, e) =>
        {
            UseTheme(!dark);
            ControlsState();
            try
            {
                if (dark) File.WriteAllText(FileAt("dark"), "1");
                else File.Delete(FileAt("dark"));
            }
            catch { Log("外观设置未能保存"); }
        };
        settings.Click += (s, e) =>
        {
            bool show = advanced.Visibility != Visibility.Visible;
            advanced.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            settings.Content = show ? "高级设置  －" : "高级设置  ＋";
        };
        ConfigureExpiry();
        update.IsEnabled = updateMenu.Enabled = !Preview;
        update.Click += (s, e) => CheckUpdates(true);
        updateMenu.Click += (s, e) => CheckUpdates(true);
        try
        {
            if (!Preview) LoadSettings();
        }
        catch { running = automatic = false; Log("配置读取失败，请重新读取并保存"); }
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Run";
        void SetStartup(bool enabled)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(path))
            {
                if (enabled)
                    k.SetValue(AppName, "\"" + Forms.Application.ExecutablePath + "\" --tray");
                else
                    k.DeleteValue(AppName, false);
            }
        }
        auto.IsChecked = false;
        if (Preview)
        {
            Title += "  ·  独立测试";
            running = false;
            auto.IsEnabled = false;
        }
        else
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(path))
                    auto.IsChecked = k != null && k.GetValue(AppName) != null;
                if (firstRun && auto.IsChecked != true)
                {
                    SetStartup(true);
                    auto.IsChecked = true;
                }
            }
            catch { Log("无法读取或启用登录启动，请检查权限。"); }
            auto.Click += (s, e) =>
            {
                try { SetStartup(auto.IsChecked == true); }
                catch { auto.IsChecked = !auto.IsChecked; Log("登录启动设置失败"); }
            };
        }
        detect.Click += (s, e) => Run(0, true);
        read.Click += (s, e) => Run(0);
        check.Click += (s, e) => Run(1);
        start.Click += (s, e) => Toggle();
        save.Click += (s, e) => { try { SavePool(); Log("名单已保存"); } catch (Exception ex) { Log(ex.Message); } };
        all.Click += (s, e) => { if (displayed != null) PaintNodes(displayed); ControlsState(); };
        port.TextChanged += (s, e) => { automatic = false; ControlsState(); };
        key.PasswordChanged += (s, e) => { automatic = false; ControlsState(); };
        tray.DoubleClick += (s, e) => Reveal();
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("打开面板", null, (s, e) => Reveal());
        tray.ContextMenuStrip.Items.Add(updateMenu);
        tray.ContextMenuStrip.Items.Add("暂停监测", null, (s, e) => { if (running) Toggle(); });
        tray.ContextMenuStrip.Items.Add("退出", null, (s, e) => { quitting = true; Close(); });
        try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath); }
        catch (Exception) { Log("无法读取应用图标，使用系统图标"); }
        if (tray.Icon == null) tray.Icon = (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        tray.Visible = true;
        Closing += (s, e) =>
        {
            if (!Preview && !quitting) { e.Cancel = true; Hide(); }
        };
        Closed += (s, e) =>
        {
            timer.Stop();
            lifetime.Cancel();
            updatePrompt?.Close();
            cancellation?.Cancel();
            var icon = tray.Icon;
            tray.Dispose();
            icon?.Dispose();
        };
        timer.Tick += (s, e) => Tick();
        ControlsState();
        Loaded += OnFirstLoad;
    }
    void OnFirstLoad(object sender, RoutedEventArgs args)
    {
        Loaded -= OnFirstLoad;
        timer.Start();
        if (Environment.GetCommandLineArgs().Contains("--tray")) Hide();
        if (Preview) Run(1, true);
        else if (!running) status.Text = "已暂停";
        Tick();
        Upgrade.SignalReady();
    }
    [STAThread]
    static void Main()
    {
        if (Environment.GetCommandLineArgs().Contains("--demo") || string.Equals(Path.GetFileName(Forms.Application.ExecutablePath), "NW013Demo.exe", StringComparison.OrdinalIgnoreCase))
        {
            Forms.Application.EnableVisualStyles();
            Notice.Demo();
            return;
        }
        bool first;
        using (var m = new Mutex(true, @"Local\NodeWatchSakura_v1" + (Preview ? "_Test020" : ""), out first))
        {
            if (!first)
            {
                m.Dispose(); // Release our duplicate handle before launching the replacement.
                if (!Preview && !Environment.GetCommandLineArgs().Contains("--tray"))
                    Upgrade.OnDuplicate(Forms.Application.ExecutablePath);
                return;
            }
            Forms.Application.EnableVisualStyles();
            Forms.WindowsFormsSynchronizationContext.AutoInstall = false;
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.SessionEnding += (s, e) => ((MonitorWindow)app.MainWindow).quitting = true;
            app.Run(new MonitorWindow());
        }
    }
}
