using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 网络监控模块：实时速率（每秒采样）+ 1 分钟滚动曲线 + 按日流量统计。
    /// 速率采样用 IPGlobalProperties（用户态 API，无驱动依赖）。
    /// 思路参考 TrafficMonitor 的功能形态（Anti-996 许可，不抄代码，仅借鉴功能设计）。
    /// </summary>
    public class NetMonitorControl : UserControl, IToolboxModule
    {
        private Panel topBar;
        private Label lblTitle, lblUp, lblDown, lblDay, lblPos;
        private ComboBox cmbAdapter, cmbPos;
        private CheckBox chkStrip, chkTransparent;
        private Panel chartPanel;
        private TableLayoutPanel table;
        private readonly System.Windows.Forms.Timer timer;

        private readonly object stateLock = new object();
        private DateTime lastSample = DateTime.MinValue;
        private ulong lastIn = 0, lastOut = 0;
        private readonly Queue<double> historyIn = new Queue<double>();   // KB/s，最近 60 秒
        private readonly Queue<double> historyOut = new Queue<double>();
        private bool offline = false;
        private bool offlineNotified = false;
        private string currentNic = "";

        public NetMonitorControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(700, 400);
            LayoutChildren();
            LoadAdapters();
            LoadSelection();
            Sample();   // 首次采样拿基线

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += delegate
            {
                lock (stateLock) { Sample(); }
                UpdateUi();
            };
            timer.Start();
            UpdateUi();
        }

        // ================= 界面 =================
        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label("网络监控", Theme.Title, Theme.Text, 24, 14);
            topBar.Controls.Add(lblTitle);

            cmbAdapter = new ComboBox();
            cmbAdapter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAdapter.FlatStyle = FlatStyle.Flat;
            cmbAdapter.BackColor = Theme.Panel2;
            cmbAdapter.ForeColor = Theme.Text;
            cmbAdapter.Font = Theme.Body;
            cmbAdapter.SetBounds(24, 54, 260, 26);
            cmbAdapter.SelectedIndexChanged += delegate { SaveSelection(); Sample(); UpdateUi(); };
            topBar.Controls.Add(cmbAdapter);

            lblUp = MakeMetric("↑ 上行", 24, 92);
            lblDown = MakeMetric("↓ 下行", 250, 92);
            lblDay = MakeMetric("今日流量", 480, 92);
            topBar.Controls.AddRange(new Control[] { lblUp, lblDown, lblDay });

            // ---- 任务栏条选项 ----
            chkStrip = new CheckBox();
            chkStrip.Text = "在任务栏显示网速";
            chkStrip.Font = Theme.Body;
            chkStrip.ForeColor = Theme.Text;
            chkStrip.BackColor = Theme.Panel;
            chkStrip.AutoSize = true;
            chkStrip.SetBounds(700, 56, 160, 22);
            topBar.Controls.Add(chkStrip);

            lblPos = Theme.Label("位置", Theme.Small, Theme.Sub, 870, 60);
            topBar.Controls.Add(lblPos);

            cmbPos = new ComboBox();
            cmbPos.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbPos.FlatStyle = FlatStyle.Flat;
            cmbPos.BackColor = Theme.Panel2;
            cmbPos.ForeColor = Theme.Text;
            cmbPos.Font = Theme.Small;
            cmbPos.Items.Add("屏幕左下角");
            cmbPos.Items.Add("托盘左侧");
            cmbPos.SetBounds(900, 55, 116, 24);
            topBar.Controls.Add(cmbPos);

            chkTransparent = new CheckBox();
            chkTransparent.Text = "透明背景";
            chkTransparent.Font = Theme.Small;
            chkTransparent.ForeColor = Theme.Text;
            chkTransparent.BackColor = Theme.Panel;
            chkTransparent.AutoSize = true;
            chkTransparent.SetBounds(1030, 57, 96, 22);
            topBar.Controls.Add(chkTransparent);

            chkStrip.CheckedChanged += delegate { PushStripOptions(); };
            cmbPos.SelectedIndexChanged += delegate { PushStripOptions(); };
            chkTransparent.CheckedChanged += delegate { PushStripOptions(); };
            LoadStripOptions();

            chartPanel = new Panel();
            chartPanel.BackColor = Theme.Panel;
            chartPanel.Paint += ChartPaint;
            Controls.Add(chartPanel);

            table = new TableLayoutPanel();
            table.BackColor = Theme.Bg;
            table.ColumnCount = 2;
            table.RowCount = 1;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            table.Padding = new Padding(20, 10, 20, 10);
            Controls.Add(table);
        }

        private static Label MakeMetric(string prefix, int x, int y)
        {
            var l = new Label();
            l.Text = prefix + "：—";
            l.Font = Theme.Bold;
            l.ForeColor = Theme.Accent;
            l.AutoSize = true;
            l.BackColor = Color.Transparent;
            l.Location = new Point(x, y);
            return l;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null) LayoutChildren();
        }

        public void Relayout() { LayoutChildren(); }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 130);

            // 选项行跟随右缘，窄窗口时左移避免压住指标
            int optRight = Math.Max(24, w - 24);
            chkTransparent.SetBounds(optRight - 96, 57, 96, 22);
            cmbPos.SetBounds(optRight - 96 - 8 - 116, 55, 116, 24);
            lblPos.SetBounds(optRight - 96 - 8 - 116 - 40, 60, 36, 20);
            chkStrip.SetBounds(optRight - 96 - 8 - 116 - 40 - 8 - 160, 56, 160, 22);

            int chartH = (int)(h * 0.30);
            if (chartH < 90) chartH = 90;
            chartPanel.SetBounds(0, 130, w, chartH);
            table.SetBounds(0, 130 + chartH, w, Math.Max(80, h - 130 - chartH));
        }

        // ================= 任务栏条选项 =================
        private void LoadStripOptions()
        {
            var f = FindForm() as ToolboxForm;
            if (f == null) return;
            bool on, trayLeft, transparent;
            f.GetStripOptions(out on, out trayLeft, out transparent);
            chkStrip.Checked = on;
            cmbPos.SelectedIndex = trayLeft ? 1 : 0;
            chkTransparent.Checked = transparent;
        }

        private void PushStripOptions()
        {
            var f = FindForm() as ToolboxForm;
            if (f == null) return;
            f.SetStripOptions(chkStrip.Checked,
                cmbPos.SelectedIndex == 1,
                chkTransparent.Checked);
        }

        // ================= 数据 =================
        private List<string> nicNames = new List<string>();

        private void LoadAdapters()
        {
            nicNames.Clear();
            cmbAdapter.Items.Clear();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                nicNames.Add(nic.Name);
                cmbAdapter.Items.Add(nic.Name + "  (" + nic.Description + ")");
            }
            if (nicNames.Count > 0 && cmbAdapter.SelectedIndex < 0) cmbAdapter.SelectedIndex = 0;
        }

        private NetworkInterface SelectedNic()
        {
            int i = cmbAdapter.SelectedIndex;
            if (i < 0 || i >= nicNames.Count) return null;
            return NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.Name == nicNames[i]);
        }

        /// <summary>每秒采样一次，算出瞬时速率 KB/s。</summary>
        private void Sample()
        {
            var nic = SelectedNic();
            bool nowOffline = nic == null || nic.OperationalStatus != OperationalStatus.Up;

            if (nowOffline)
            {
                lock (historyIn) historyIn.Enqueue(0);
                lock (historyOut) historyOut.Enqueue(0);
                lock (historyIn) { if (historyIn.Count > 60) historyIn.Dequeue(); }
                lock (historyOut) { if (historyOut.Count > 60) historyOut.Dequeue(); }
                offline = true;
                if (offline && !offlineNotified)
                {
                    offlineNotified = true;
                    // 交给托盘（若外壳已建）——气泡
                    var f = FindForm() as ToolboxForm;
                    if (f != null) f.NotifyOffline(nicNames.Count > 0 ? nicNames[cmbAdapter.SelectedIndex < 0 ? 0 : cmbAdapter.SelectedIndex] : "网络");
                }
                return;
            }

            offline = false;
            offlineNotified = false;

            var stats = nic.GetIPv4Statistics();
            ulong inBytes = (ulong)stats.BytesReceived;
            ulong outBytes = (ulong)stats.BytesSent;

            if (lastSample != DateTime.MinValue)
            {
                double sec = (DateTime.Now - lastSample).TotalSeconds;
                if (sec > 0.2)
                {
                    double inKbs = (inBytes - lastIn) / 1024.0 / sec;
                    double outKbs = (outBytes - lastOut) / 1024.0 / sec;
                    if (inKbs < 0) inKbs = 0;
                    if (outKbs < 0) outKbs = 0;
                    lock (historyIn) { historyIn.Enqueue(inKbs); if (historyIn.Count > 60) historyIn.Dequeue(); }
                    lock (historyOut) { historyOut.Enqueue(outKbs); if (historyOut.Count > 60) historyOut.Dequeue(); }

                    TrafficLog.Add(inKbs / 1024.0 * sec, outKbs / 1024.0 * sec);   // MB 落盘
                }
            }

            lastSample = DateTime.Now;
            lastIn = inBytes;
            lastOut = outBytes;
        }

        private void UpdateUi()
        {
            double curIn = 0, curOut = 0;
            lock (historyIn) curIn = historyIn.Count > 0 ? historyIn.Last() : 0;
            lock (historyOut) curOut = historyOut.Count > 0 ? historyOut.Last() : 0;

            lblUp.Text = "↑ 上行：" + SpeedText(curOut);
            lblDown.Text = "↓ 下行：" + SpeedText(curIn);
            lblUp.ForeColor = curOut > 1024 ? Theme.Warn : Theme.Accent;
            lblDown.ForeColor = curIn > 1024 ? Theme.Warn : Theme.Accent;

            var day = TrafficLog.Today();
            lblDay.Text = string.Format("今日流量：↓ {0}  ↑ {1}", HumanMB(day.Item1), HumanMB(day.Item2));

            if (offline) lblUp.Text = "↑ 网卡离线/未连接";
            chartPanel.Invalidate();
        }

        private static string SpeedText(double kbs)
        {
            if (kbs < 1) return kbs.ToString("F0") + " KB/s";
            if (kbs < 1024) return kbs.ToString("F1") + " KB/s";
            return (kbs / 1024).ToString("F2") + " MB/s";
        }

        private static string HumanMB(double mb)
        {
            if (mb < 1024) return mb.ToString("F1") + " MB";
            return (mb / 1024).ToString("F2") + " GB";
        }

        // ================= 曲线 =================
        private void ChartPaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            double[] up, down;
            lock (historyIn) down = historyIn.ToArray();
            lock (historyOut) up = historyOut.ToArray();
            double max = 1;
            foreach (var v in down) if (v > max) max = v;
            foreach (var v in up) if (v > max) max = v;
            // 至少留 1 KB/s 级别，避免全 0 时除零
            if (max < 1) max = 1;

            int w = chartPanel.ClientSize.Width;
            int h = chartPanel.ClientSize.Height;
            using (var penGrid = new Pen(Color.FromArgb(35, 44, 60)))
            {
                for (int i = 1; i < 4; i++)
                    g.DrawLine(penGrid, 0, h * i / 4, w, h * i / 4);
            }

            DrawSeries(g, down, max, w, h, Theme.Accent);    // 下行 = 蓝
            DrawSeries(g, up, max, w, h, Theme.Warn);        // 上行 = 黄

            // 刻度：当前峰值
            TextRenderer.DrawText(g, "峰值 " + SpeedText(max), Theme.Small,
                new Rectangle(8, 6, 200, 18), Theme.Sub, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "最近 60 秒  蓝=下行  黄=上行", Theme.Small,
                new Rectangle(w - 260, 6, 250, 18), Theme.Sub,
                TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        }

        private static void DrawSeries(Graphics g, double[] data, double max, int w, int h, Color color)
        {
            if (data.Length < 2) return;
            using (var path = new GraphicsPath())
            {
                for (int i = 0; i < data.Length; i++)
                {
                    float x = (float)(w - (data.Length - i) * (w / 60.0));
                    float y = (float)(h - data[i] / max * (h - 12) - 4);
                    if (i == 0) path.AddLine(x, y, x, y);
                    else path.AddLine(path.GetLastPoint().X, path.GetLastPoint().Y, x, y);
                }
                using (var pen = new Pen(color, 1.6f))
                    g.DrawPath(pen, path);
            }
        }

        // ================= 选择记忆 =================
        private void LoadSelection()
        {
            try
            {
                var f = Path.Combine(AppPaths.Root, "window.json");
                if (!File.Exists(f)) return;
                var d = new JavaScriptSerializer()
                    .Deserialize<Dictionary<string, object>>(File.ReadAllText(f, System.Text.Encoding.UTF8));
                object v;
                if (d != null && d.TryGetValue("nic", out v) && v != null)
                {
                    currentNic = v.ToString();
                    for (int i = 0; i < nicNames.Count; i++)
                        if (nicNames[i] == currentNic) { cmbAdapter.SelectedIndex = i; break; }
                }
            }
            catch { }
        }

        private void SaveSelection()
        {
            try
            {
                if (cmbAdapter.SelectedIndex < 0) return;
                currentNic = nicNames[cmbAdapter.SelectedIndex];
                var f = Path.Combine(AppPaths.Root, "window.json");
                Dictionary<string, object> d;
                var ser = new JavaScriptSerializer();
                if (File.Exists(f))
                    d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(f, System.Text.Encoding.UTF8)) ?? new Dictionary<string, object>();
                else d = new Dictionary<string, object>();
                d["nic"] = currentNic;
                File.WriteAllText(f, ser.Serialize(d), System.Text.Encoding.UTF8);
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && timer != null) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// 按日流量统计：累计值追加到 %LOCALAPPDATA%\DNSSwitcher\traffic.json。
    /// 只记当日一行 + 保留最近 92 天。
    /// </summary>
    internal static class TrafficLog
    {
        private static readonly object LogLock = new object();
        private static readonly string File =
            Path.Combine(AppPaths.Root, "traffic.json");

        /// <summary>累计一次采样（MB）。</summary>
        public static void Add(double downMb, double upMb)
        {
            lock (LogLock)
            {
                try
                {
                    var ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = null;
                    if (System.IO.File.Exists(File))
                        d = ser.Deserialize<Dictionary<string, object>>(
                            System.IO.File.ReadAllText(File, System.Text.Encoding.UTF8));
                    if (d == null) d = new Dictionary<string, object>();

                    string today = DateTime.Now.ToString("yyyy-MM-dd");
                    Dictionary<string, object> row = null;
                    object o;
                    if (d.TryGetValue(today, out o) && o is Dictionary<string, object>)
                        row = (Dictionary<string, object>)o;
                    if (row == null) row = new Dictionary<string, object>();

                    double prevDown = ToD(row, "down"), prevUp = ToD(row, "up");
                    row["down"] = prevDown + downMb;
                    row["up"] = prevUp + upMb;
                    d[today] = row;

                    // 修剪：只保留最近 92 天
                    var keys = d.Keys.Where(k => k.Length == 10).OrderBy(k => k).ToList();
                    while (keys.Count > 92)
                    {
                        d.Remove(keys[0]);
                        keys.RemoveAt(0);
                    }

                    System.IO.File.WriteAllText(File, ser.Serialize(d), System.Text.Encoding.UTF8);
                }
                catch { }
            }
        }

        /// <summary>当日累计（MB），返回 (down, up)。</summary>
        public static Tuple<double, double> Today()
        {
            lock (LogLock)
            {
                try
                {
                    if (!System.IO.File.Exists(File)) return Tuple.Create(0.0, 0.0);
                    var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                        System.IO.File.ReadAllText(File, System.Text.Encoding.UTF8));
                    if (d == null) return Tuple.Create(0.0, 0.0);
                    object o;
                    string today = DateTime.Now.ToString("yyyy-MM-dd");
                    if (d.TryGetValue(today, out o) && o is Dictionary<string, object>)
                    {
                        var row = (Dictionary<string, object>)o;
                        return Tuple.Create(ToD(row, "down"), ToD(row, "up"));
                    }
                }
                catch { }
                return Tuple.Create(0.0, 0.0);
            }
        }

        /// <summary>最近 N 天（含今日）每日流量，返回 [(日期, down, up)]。</summary>
        public static List<Tuple<string, double, double>> Recent(int days)
        {
            var list = new List<Tuple<string, double, double>>();
            lock (LogLock)
            {
                try
                {
                    if (!System.IO.File.Exists(File)) return list;
                    var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                        System.IO.File.ReadAllText(File, System.Text.Encoding.UTF8));
                    if (d == null) return list;
                    for (int i = 0; i < days; i++)
                    {
                        var day = DateTime.Now.AddDays(-i).ToString("yyyy-MM-dd");
                        object o;
                        if (d.TryGetValue(day, out o) && o is Dictionary<string, object>)
                        {
                            var row = (Dictionary<string, object>)o;
                            list.Add(Tuple.Create(day, ToD(row, "down"), ToD(row, "up")));
                        }
                        else list.Add(Tuple.Create(day, 0.0, 0.0));
                    }
                }
                catch { }
            }
            return list;
        }

        private static double ToD(Dictionary<string, object> row, string key)
        {
            object v;
            if (row != null && row.TryGetValue(key, out v))
            {
                double r;
                if (double.TryParse(Convert.ToString(v), out r)) return r;
            }
            return 0;
        }
    }
}