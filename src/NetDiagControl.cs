using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 网络诊断模块：网关延迟 / 公网延迟 / 丢包 / DNS 解析实测。
    /// 数据来自 AdapterService（网卡）与 Ping/Dns（标准库）。
    /// </summary>
    public class NetDiagControl : UserControl, IToolboxModule
    {
        private Panel topBar, toolbar;
        private Label lblTitle, lblAdapter, lblGw, lblNet, lblDns, lblLink;
        private ComboBox cmbAdapter;
        private Button btnRun, btnGw, btnNet, btnDns;
        private RichTextBox logBox;
        private bool busy = false;

        private List<AdapterInfo> adapters = new List<AdapterInfo>();

        public NetDiagControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(700, 300);
            LayoutChildren();
            RefreshAdapters();
            WriteLog("点「一键体检」开始：网关 10 ping · 公网 10 ping · DNS 解析 3 次。", Theme.Sub);
        }

        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label("网络体检", Theme.Title, Theme.Text, 24, 12);
            topBar.Controls.Add(lblTitle);

            lblAdapter = Theme.Label("网卡", Theme.Small, Theme.Sub, 24, 46);
            topBar.Controls.Add(lblAdapter);

            cmbAdapter = new ComboBox();
            cmbAdapter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAdapter.FlatStyle = FlatStyle.Flat;
            cmbAdapter.BackColor = Theme.Panel2;
            cmbAdapter.ForeColor = Theme.Text;
            cmbAdapter.Font = Theme.Body;
            topBar.Controls.Add(cmbAdapter);

            toolbar = new Panel();
            toolbar.BackColor = Theme.Bg;
            Controls.Add(toolbar);

            btnRun = Theme.Button("一键体检", 16, 10, 110, true, false);
            btnGw = Theme.Button("只测网关", 136, 10, 96, false, false);
            btnNet = Theme.Button("只测公网", 236, 10, 96, false, false);
            btnDns = Theme.Button("只测解析", 336, 10, 96, false, false);
            toolbar.Controls.AddRange(new Control[] { btnRun, btnGw, btnNet, btnDns });

            lblGw = MakeMetric("网关延迟", 16);
            lblNet = MakeMetric("公网延迟", 240);
            lblDns = MakeMetric("DNS 解析", 464);
            lblLink = MakeMetric("链路判定", 688);
            toolbar.Controls.AddRange(new Control[] { lblGw, lblNet, lblDns, lblLink });

            logBox = new RichTextBox();
            logBox.ReadOnly = true;
            logBox.ScrollBars = RichTextBoxScrollBars.Vertical;
            logBox.BorderStyle = BorderStyle.None;
            logBox.BackColor = Theme.Panel;
            logBox.ForeColor = Theme.Sub;
            logBox.Font = Theme.Mono;
            logBox.DetectUrls = false;
            Controls.Add(logBox);
            Theme.Darken(logBox);

            btnRun.Click += delegate { RunAll(); };
            btnGw.Click += delegate { RunGateway(); };
            btnNet.Click += delegate { RunPublic(); };
            btnDns.Click += delegate { RunDnsResolve(); };
            cmbAdapter.SelectedIndexChanged += delegate { LoadAdapterInfo(); };
        }

        private Label MakeMetric(string name, int x)
        {
            var l = new Label();
            l.Text = name + "：—";
            l.Font = Theme.Bold;
            l.ForeColor = Theme.Sub;
            l.AutoSize = false;
            l.Size = new Size(220, 20);
            l.Location = new Point(x, 56);
            l.BackColor = Color.Transparent;
            return l;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null && toolbar != null && logBox != null) LayoutChildren();
        }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 78);
            cmbAdapter.SetBounds(64, 40, 220, 26);
            toolbar.SetBounds(0, 78, w, 88);
            int logY = 166;
            int logH = h - logY;
            if (logH < 60) logH = 60;
            logBox.SetBounds(0, logY, w, logH);
        }

        // ================= 数据 =================
        private void RefreshAdapters()
        {
            int sel = cmbAdapter.SelectedIndex;
            adapters = AdapterService.List();
            cmbAdapter.Items.Clear();
            foreach (var a in adapters) cmbAdapter.Items.Add(a.Display);
            // SelectedIndex 赋值会触发 SelectedIndexChanged → LoadAdapterInfo，
            // 这里不再重复调用，避免网卡信息打两遍
            if (cmbAdapter.Items.Count > 0 && cmbAdapter.SelectedIndex < 0)
                cmbAdapter.SelectedIndex = (sel >= 0 && sel < cmbAdapter.Items.Count) ? sel : 0;
        }

        private void LoadAdapterInfo()
        {
            var a = SelectedAdapter();
            if (a == null) return;
            WriteLog(string.Format("网卡 {0}：IPv4 {1} · 网关 {2} · DNS {3}",
                a.Alias,
                string.IsNullOrEmpty(a.Ipv4) ? "无" : a.Ipv4,
                string.IsNullOrEmpty(a.Gateway) ? "无" : a.Gateway,
                string.IsNullOrEmpty(a.DnsText) ? "未配置" : a.DnsText), Theme.Sub);
        }

        private AdapterInfo SelectedAdapter()
        {
            int i = cmbAdapter.SelectedIndex;
            if (i < 0 || i >= adapters.Count) return null;
            return adapters[i];
        }

        private void WriteLog(string text, Color color)
        {
            logBox.SelectionStart = logBox.TextLength;
            logBox.SelectionLength = 0;
            logBox.SelectionColor = color;
            logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + "\r\n");
            logBox.SelectionStart = logBox.TextLength;
            logBox.ScrollToCaret();
            Application.DoEvents();
        }

        // ================= 测量 =================
        /// <summary>对目标做 N 次 ping，返回统计。本方法逐次 DoEvents 保持界面可动。</summary>
        private static PingStat MeasurePing(string host, int count, RichTextBox log)
        {
            var st = new PingStat();
            st.Host = host;
            var times = new List<double>();
            int fail = 0;
            using (var ping = new Ping())
            {
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var reply = ping.Send(host, 900);
                        if (reply.Status == IPStatus.Success)
                        {
                            times.Add(reply.RoundtripTime);
                            if (log != null)
                                LogLine(log, string.Format("  {0} → {1,4} ms", host, reply.RoundtripTime));
                        }
                        else
                        {
                            fail++;
                            if (log != null)
                                LogLine(log, string.Format("  {0} → {1}", host, reply.Status));
                        }
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        if (log != null)
                            LogLine(log, string.Format("  {0} → 失败：{1}", host, ex.Message));
                    }
                    Application.DoEvents();
                }
            }
            st.Loss = count > 0 ? Math.Round(fail * 100.0 / count, 0) : 100;
            if (times.Count > 0)
            {
                double sum = 0;
                foreach (var t in times) sum += t;
                st.Avg = Math.Round(sum / times.Count, 1);
                st.Min = times[0];
                st.Max = times[0];
                foreach (var t in times)
                {
                    if (t < st.Min) st.Min = t;
                    if (t > st.Max) st.Max = t;
                }
                st.Ok = true;
            }
            else st.Ok = false;
            return st;
        }

        private class PingStat
        {
            public string Host = "";
            public bool Ok = false;
            public double Avg = 0, Min = 0, Max = 0, Loss = 100;
        }

        private static void LogLine(RichTextBox log, string text)
        {
            log.SelectionStart = log.TextLength;
            log.SelectionLength = 0;
            log.SelectionColor = Theme.Sub;
            log.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + "\r\n");
            log.SelectionStart = log.TextLength;
            log.ScrollToCaret();
            Application.DoEvents();
        }

        // ================= 各项检测 =================
        private void RunAll()
        {
            if (busy) return;
            busy = true;
            SetButtons(false);
            try
            {
                WriteLog("====== 开始一键体检 ======", Theme.Accent);
                bool gwOk = RunGateway();
                bool netOk = RunPublic();
                bool dnsOk = RunDnsResolve();

                string verdict;
                Color vc;
                if (gwOk && netOk && dnsOk) { verdict = "良好：链路完整"; vc = Theme.Good; }
                else if (!netOk) { verdict = "断网：公网不可达"; vc = Theme.Bad; }
                else if (!gwOk) { verdict = "注意：到路由器不稳"; vc = Theme.Warn; }
                else { verdict = "注意：DNS 解析异常"; vc = Theme.Warn; }
                lblLink.Text = "链路判定：" + verdict;
                lblLink.ForeColor = vc;
                WriteLog("====== 体检结论：" + verdict + " ======", vc);
            }
            finally
            {
                busy = false;
                SetButtons(true);
            }
        }

        private bool RunGateway()
        {
            var a = SelectedAdapter();
            if (a == null || string.IsNullOrEmpty(a.Gateway))
            {
                lblGw.Text = "网关延迟：无网关";
                lblGw.ForeColor = Theme.Warn;
                WriteLog("该网卡没有默认网关，跳过。", Theme.Warn);
                return false;
            }
            WriteLog("— 网关 " + a.Gateway + " 10 次 ping：", Theme.Text);
            var st = MeasurePing(a.Gateway, 10, logBox);
            lblGw.Text = st.Ok
                ? string.Format("网关延迟：{0} ms（抖动 {1}，丢包 {2}%）", st.Avg, st.Max - st.Min, st.Loss)
                : "网关延迟：不可达";
            lblGw.ForeColor = !st.Ok ? Theme.Bad : (st.Loss > 0 || st.Max - st.Min > 15 ? Theme.Warn : Theme.Good);
            return st.Ok && st.Loss == 0;
        }

        private bool RunPublic()
        {
            WriteLog("— 公网 223.5.5.5 10 次 ping：", Theme.Text);
            var st = MeasurePing("223.5.5.5", 10, logBox);
            if (!st.Ok)
            {
                // 阿里不通再试腾讯，避免单点误判
                WriteLog("— 公网 119.29.29.29 10 次 ping（备用）：", Theme.Text);
                st = MeasurePing("119.29.29.29", 10, logBox);
            }
            lblNet.Text = st.Ok
                ? string.Format("公网延迟：{0} ms（抖动 {1}，丢包 {2}%）", st.Avg, st.Max - st.Min, st.Loss)
                : "公网延迟：不可达";
            lblNet.ForeColor = !st.Ok ? Theme.Bad : (st.Loss > 0 || st.Avg > 60 ? Theme.Warn : Theme.Good);
            return st.Ok;
        }

        private bool RunDnsResolve()
        {
            var hosts = new[] { "www.baidu.com", "www.qq.com", "www.163.com" };
            var times = new List<double>();
            int fail = 0;
            foreach (var h in hosts)
            {
                try
                {
                    var sw = Stopwatch.StartNew();
                    var addrs = Dns.GetHostAddresses(h);
                    sw.Stop();
                    if (addrs.Length == 0) { fail++; continue; }
                    times.Add(Math.Round(sw.Elapsed.TotalMilliseconds, 1));
                    WriteLog(string.Format("  {0} → {1} ms（{2}）", h, Math.Round(sw.Elapsed.TotalMilliseconds, 1), addrs[0]), Theme.Sub);
                }
                catch
                {
                    fail++;
                    WriteLog("  " + h + " → 解析失败", Theme.Bad);
                }
                Application.DoEvents();
            }
            if (times.Count == 0)
            {
                lblDns.Text = "DNS 解析：失败";
                lblDns.ForeColor = Theme.Bad;
                return false;
            }
            double sum = 0;
            foreach (var t in times) sum += t;
            double avg = Math.Round(sum / times.Count, 1);
            lblDns.Text = string.Format("DNS 解析：{0} ms（{1}/3 失败）", avg, fail);
            lblDns.ForeColor = fail > 0 ? Theme.Warn : (avg > 150 ? Theme.Warn : Theme.Good);
            return fail == 0;
        }

        private void SetButtons(bool enabled)
        {
            btnRun.Enabled = enabled;
            btnGw.Enabled = enabled;
            btnNet.Enabled = enabled;
            btnDns.Enabled = enabled;
        }

    public void Relayout() { LayoutChildren(); }
    }
}
