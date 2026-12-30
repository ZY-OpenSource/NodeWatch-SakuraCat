using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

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
