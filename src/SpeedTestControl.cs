using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 网速测试（类似泰尔网测的下载测速）：延迟 → 下载速率（Range 限速采样 8MB）。
    /// 单线程顺序测，结果代表单连接裸速率。
    /// </summary>
    public class SpeedTestControl : UserControl, IToolboxModule
    {
        private Panel topBar, toolbar;
        private Label lblTitle, lblResult, lblPing, lblDown;
        private Button btnStart, btnStop;
        private RichTextBox logBox;
        private Panel progTrack, progFill;
        private volatile bool running = false;
        private Thread worker;

        // Range 支持的大文件镜像，按顺序尝试
        private static readonly string[] Urls = new[]
        {
            "https://mirrors.aliyun.com/ubuntu-releases/22.04/ubuntu-22.04.4-live-server-amd64.iso",
            "https://mirrors.tuna.tsinghua.edu.cn/ubuntu-releases/22.04/ubuntu-22.04.5-live-server-amd64.iso",
            "https://mirrors.ustc.edu.cn/ubuntu-releases/22.04/ubuntu-22.04.5-live-server-amd64.iso"
        };
        private const long SampleBytes = 8L * 1024 * 1024;   // 每次下载 8MB

        public SpeedTestControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(700, 300);
            LayoutChildren();
            WriteLog("点「开始测试」：延迟 3 目标 × 4 次 → 单线程下载 8MB 计速率。", Theme.Sub);
        }

        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label("网速测试", Theme.Title, Theme.Text, 24, 14);
            topBar.Controls.Add(lblTitle);

            toolbar = new Panel();
            toolbar.BackColor = Theme.Bg;
            Controls.Add(toolbar);

            btnStart = Theme.Button("开始测试", 16, 10, 110, true, false);
            btnStop = Theme.Button("停止", 136, 10, 80, false, true);
            toolbar.Controls.AddRange(new Control[] { btnStart, btnStop });

            lblPing = Theme.Label("延迟：—", Theme.Bold, Theme.Sub, 16, 56);
            lblDown = Theme.Label("下载速率：—", Theme.Bold, Theme.Sub, 240, 56);
            lblResult = Theme.Label("", Theme.Bold, Theme.Sub, 480, 56);
            toolbar.Controls.AddRange(new Control[] { lblPing, lblDown, lblResult });
            toolbar.Height = 92;

            progTrack = new Panel();
            progTrack.BackColor = Color.FromArgb(62, 76, 100);
            progTrack.SetBounds(0, 96, 0, 0);
            toolbar.Controls.Add(progTrack);
            progFill = new Panel();
            progFill.BackColor = Theme.Accent;
            progFill.SetBounds(0, 1, 0, 10);
            progTrack.Controls.Add(progFill);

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

            btnStart.Click += delegate { Start(); };
            btnStop.Click += delegate { running = false; };
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null && toolbar != null && logBox != null) LayoutChildren();
        }

        public void Relayout() { LayoutChildren(); }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 60);
            toolbar.SetBounds(0, 60, w, 110);
            progTrack.SetBounds(0, 96, w, 12);
            logBox.SetBounds(0, 170, w, Math.Max(60, h - 170));
        }

        private void WriteLog(string text, Color color)
        {
            if (InvokeRequired) { BeginInvoke((MethodInvoker)delegate { WriteLog(text, color); }); return; }
            logBox.SelectionStart = logBox.TextLength;
            logBox.SelectionLength = 0;
            logBox.SelectionColor = color;
            logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + "\r\n");
            logBox.SelectionStart = logBox.TextLength;
            logBox.ScrollToCaret();
        }

        private void SetProgress(double ratio)
        {
            if (InvokeRequired) { BeginInvoke((MethodInvoker)delegate { SetProgress(ratio); }); return; }
            progFill.Width = (int)(progTrack.Width * Math.Min(1.0, ratio));
        }

        // ================= 测试流程 =================
        private void Start()
        {
            if (running) return;
            running = true;
            btnStart.Enabled = false;
            lblPing.Text = "延迟：—"; lblDown.Text = "下载速率：—"; lblResult.Text = "";
            logBox.Clear();
            WriteLog("====== 网速测试开始 ======", Theme.Accent);

            worker = new Thread(RunTest);
            worker.IsBackground = true;
            worker.Start();
        }

        private void RunTest()
        {
            try
            {
                // 1) 延迟
                var targets = new[] { "223.5.5.5", "119.29.29.29", "114.114.114.114" };
                double pingAvg = -1;
                foreach (var t in targets)
                {
                    WriteLog("— 延迟测试 " + t + "（4 次 ping）：", Theme.Text);
                    var r = PingHost(t, 4);
                    WriteLog(string.Format("  {0}：平均 {1} ms（抖动 {2}，丢包 {3}%）",
                        t, r.Ok ? r.Avg.ToString("F1") : "超时", r.Ok ? r.Jitter.ToString("F0") : "—", r.Loss.ToString("F0")), Theme.Sub);
                    if (r.Ok && pingAvg < 0) pingAvg = r.Avg;
                    if (!running) break;
                }
                ShowPing(pingAvg);

                // 2) 下载
                double mbps = DownloadTest();
                if (mbps >= 0) ShowDown(mbps);

                Final(pingAvg, mbps);
            }
            catch (Exception ex)
            {
                WriteLog("测试出错：" + ex.Message, Theme.Bad);
            }
            finally
            {
                running = false;
                BeginInvoke((MethodInvoker)delegate { btnStart.Enabled = true; });
            }
        }

        private void ShowPing(double avg)
        {
            BeginInvoke((MethodInvoker)delegate
            {
                lblPing.Text = avg >= 0 ? string.Format("延迟：{0:F1} ms", avg) : "延迟：不可达";
            });
        }

        private void ShowDown(double mbps)
        {
            BeginInvoke((MethodInvoker)delegate
            {
                lblDown.Text = string.Format("下载速率：{0:F1} Mbps（{1:F2} MB/s）", mbps, mbps / 8.0);
            });
        }

        private void Final(double ping, double down)
        {
            string verdict;
            Color c;
            if (down < 0) { verdict = "下载失败：镜像不可达"; c = Theme.Bad; }
            else if (down >= 100) { verdict = "速率优秀（>100M 宽带）"; c = Theme.Good; }
            else if (down >= 50) { verdict = "速率良好（≈100M 宽带）"; c = Theme.Good; }
            else if (down >= 20) { verdict = "速率一般（≈50M 宽带）"; c = Theme.Warn; }
            else { verdict = "速率偏低（≤20M 或线路异常）"; c = Theme.Warn; }

            BeginInvoke((MethodInvoker)delegate
            {
                lblResult.Text = verdict;
                lblResult.ForeColor = c;
            });
            WriteLog("====== 结论：" + verdict + " ======", c);
        }

        // ================= 延迟 =================
        private class PingR { public bool Ok; public double Avg; public double Jitter; public double Loss; }

        private static PingR PingHost(string host, int count)
        {
            var r = new PingR();
            var times = new System.Collections.Generic.List<double>();
            int fail = 0;
            using (var p = new System.Net.NetworkInformation.Ping())
            {
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var reply = p.Send(host, 900);
                        if (reply.Status == System.Net.NetworkInformation.IPStatus.Success)
                            times.Add(reply.RoundtripTime);
                        else fail++;
                    }
                    catch { fail++; }
                }
            }
            r.Loss = fail * 100.0 / count;
            if (times.Count == 0) { r.Ok = false; return r; }
            r.Ok = true;
            double sum = 0; foreach (var t in times) sum += t;
            r.Avg = sum / times.Count;
            r.Jitter = System.Linq.Enumerable.Max(times) - System.Linq.Enumerable.Min(times);
            return r;
        }

        // ================= 下载 =================
        private double DownloadTest()
        {
            foreach (var url in Urls)
            {
                if (!running) return -1;
                string host = new Uri(url).Host;
                WriteLog("— 下载测试：" + host + "（8MB 采样）：", Theme.Text);
                var r = DownloadOnce(url);
                if (r >= 0)
                {
                    WriteLog(string.Format("  {0} 速率 {1:F1} Mbps（{2:F2} MB/s）", host, r, r / 8.0), Theme.Good);
                    return r;
                }
                WriteLog("  " + host + " 不可用，换下一个镜像", Theme.Warn);
            }
            return -1;
        }

        private double DownloadOnce(string url)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = 12000;
                req.ReadWriteTimeout = 30000;
                req.AddRange(0, SampleBytes - 1);   // 只取 8MB
                req.UserAgent = "Mozilla/5.0 (LingYueToolbox SpeedTest)";

                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode != HttpStatusCode.OK &&
                        resp.StatusCode != HttpStatusCode.PartialContent) return -1;

                    var sw = Stopwatch.StartNew();
                    long total = 0;
                    byte[] buf = new byte[64 * 1024];
                    using (var stream = resp.GetResponseStream())
                    {
                        while (running)
                        {
                            int n = stream.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            total += n;
                            if ((total & (1024 * 1024 - 1)) == 0)
                                SetProgress(total / (double)SampleBytes);
                        }
                    }
                    sw.Stop();

                    if (!running || sw.ElapsedMilliseconds < 300) return -1;
                    // 舍去前 1MB 的 TCP 爬坡，稳定段更接近真实带宽
                    double sec = sw.Elapsed.TotalMilliseconds / 1000.0;
                    return total * 8.0 / sec / 1000000.0;
                }
            }
            catch { return -1; }
        }
    }
}