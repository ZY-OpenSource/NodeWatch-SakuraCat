using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
#if NETFRAMEWORK
using System.Windows;
using Microsoft.Win32;
#endif

internal static class Upgrade
{
    const string Name = "NodeWatchSakura";
    const string Exe = Name + ".exe";
    static readonly string[] Files = { Exe + ".config", Exe };

    internal static bool Eligible(string source, string target, string startup, Version old, Version current)
    {
        return old != null && old < current && old.Build >= 0
            && string.Equals(Path.GetFileName(source), Exe, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetFileName(target), Exe, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(source, target, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(startup) || string.Equals(startup, target, StringComparison.OrdinalIgnoreCase));
    }

    static string Digest(string path)
    {
        using (var input = File.OpenRead(path))
        using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(input));
    }

    // Stage on the destination volume before interrupting monitoring.
    internal static void Install(string source, string target, Action stop, Action launch, Action restart)
    {
        string backup = Path.Combine(target, "NodeWatch-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        int replaced = 0;
        bool stopped = false;
        try
        {
            foreach (var file in Files)
            {
                var dest = Path.Combine(target, file);
                var saved = Path.Combine(backup, file);
                var incoming = Path.Combine(source, file);
                if ((File.GetAttributes(dest) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
                    throw new IOException("原文件为只读文件或链接，请手动升级。");
                File.Copy(dest, saved);
                File.Copy(incoming, saved + ".new");
                if (Digest(dest) != Digest(saved) || Digest(incoming) != Digest(saved + ".new"))
                    throw new IOException("升级文件校验失败。");
            }
            stop();
            stopped = true;
            foreach (var file in Files)
            {
                var saved = Path.Combine(backup, file);
                var dest = Path.Combine(target, file);
                if (Digest(dest) != Digest(saved)) throw new IOException("原文件已变化。");
                File.Replace(saved + ".new", dest, null);
                replaced++;
                if (Digest(dest) != Digest(Path.Combine(source, file))) throw new IOException("写入校验失败。");
            }
            launch();
        }
        catch (Exception error)
        {
            try
            {
                while (replaced > 0)
                {
                    var file = Files[--replaced];
                    File.Replace(Path.Combine(backup, file), Path.Combine(target, file), null);
                }
                if (stopped) restart();
            }
            catch (Exception recovery)
            {
                throw new IOException(error.Message + "\n恢复时出错：" + recovery.Message + "\n备份目录：" + backup);
            }
            throw;
        }
        finally
        {
            foreach (var file in Files)
                try { File.Delete(Path.Combine(backup, file + ".new")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

#if NETFRAMEWORK
    internal static void SignalReady()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length == 3 && args[1] == "--upgraded" && Guid.TryParseExact(args[2], "N", out var id))
        {
            try { using (var signal = EventWaitHandle.OpenExisting(@"Local\NodeWatchReady-" + id.ToString("N"))) signal.Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
        }
    }

    static void Info(string text) => MessageBox.Show(text, "NodeWatch", MessageBoxButton.OK, MessageBoxImage.Information);

    internal static void OnDuplicate(string source)
    {
        using (var gate = new Mutex(false, @"Local\NodeWatchSakura_Upgrade", out bool first))
        {
            if (!first) { Info("已有升级窗口，请先完成该操作。"); return; }
            try
            {
                using (var self = Process.GetCurrentProcess())
                {
                    var candidates = Process.GetProcessesByName(Name);
                    try
                    {
                        Process old = null;
                        foreach (var p in candidates)
                        {
                            if (p.Id == self.Id || p.SessionId != self.SessionId) continue;
                            if (old != null) throw new IOException("检测到多个程序，请先从托盘退出旧版。");
                            old = p;
                        }
                        if (old == null) { Info("NodeWatch 已在运行，请从托盘打开。"); return; }
                        var target = old.MainModule.FileName;
                        var assembly = AssemblyName.GetAssemblyName(target);
                        if (assembly.Name != Name || FileVersionInfo.GetVersionInfo(target).ProductName != "NodeWatch SakuraCat")
                            throw new IOException("无法确认旧版身份，请手动升级。");
                        var version = assembly.Version;
                        if (version >= Updates.Current)
                        {
                            Info("NodeWatch v" + version.ToString(3) + " 已在运行，请双击托盘图标打开。");
                            return;
                        }
                        var startup = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", Name, "");
                        if (!string.IsNullOrEmpty(startup) && startup.EndsWith(" --tray")) startup = startup.Substring(0, startup.Length - 7);
                        if (!Eligible(source, target, startup?.Trim('"'), version, Updates.Current))
                            throw new IOException("无法确认原安装位置，请从托盘退出旧版后手动升级。");
                        if (!File.Exists(source + ".config")) throw new IOException("请先完整解压 Windows 压缩包。");
                        var dir = Path.GetDirectoryName(target);
                        var prompt = "检测到旧版本正在运行，是否立即升级？\n\nv" + version.ToString(3) + " → v" + Updates.Current.ToString(3)
                            + "\n安装位置：" + dir + "\n\n将结束旧版进程，备份并替换程序文件，然后启动新版。监测会短暂中断，已保存的设置和名单会保留。";
                        if (MessageBox.Show(prompt, "NodeWatch 升级", MessageBoxButton.YesNo, MessageBoxImage.Question,
                            MessageBoxResult.No) != MessageBoxResult.Yes) return;
                        bool ready = false;
                        void Start()
                        {
                            var id = Guid.NewGuid().ToString("N");
                            using (var signal = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\NodeWatchReady-" + id))
                            using (var child = Process.Start(new ProcessStartInfo(target, "--upgraded " + id) { WorkingDirectory = dir, UseShellExecute = false }))
                            {
                                for (int i = 0; i < 150 && !ready; i++)
                                {
                                    ready = signal.WaitOne(100);
                                    if (child.HasExited) throw new IOException("程序启动后提前退出。");
                                }
                            }
                        }
                        Install(Path.GetDirectoryName(source), dir, () =>
                        {
                            if (old.HasExited || !string.Equals(old.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase)
                                || AssemblyName.GetAssemblyName(target).Version != version)
                                throw new IOException("旧版运行状态已变化，请重新打开新版。");
                            // Legacy windows hide on WM_CLOSE. Stop only the confirmed process.
                            old.Kill();
                            if (!old.WaitForExit(10000)) throw new IOException("旧版未能及时退出，未替换文件。");
                        }, Start, () =>
                        {
                            using (var restored = Process.Start(new ProcessStartInfo(target) { WorkingDirectory = dir, UseShellExecute = false }))
                                if (restored.WaitForExit(1500)) throw new IOException("旧版未能重新启动。");
                        });
                        Info(ready ? "已升级到 NodeWatch v" + Updates.Current.ToString(3) + "。" : "文件已更新，尚未确认启动完成，请查看主窗口。");
                    }
                    finally { foreach (var p in candidates) p.Dispose(); }
                }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "NodeWatch 未完成升级", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
#endif
}
