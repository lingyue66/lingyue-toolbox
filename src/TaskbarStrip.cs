using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>任务栏条的显示位置。</summary>
    public enum StripAnchor
    {
        LeftCorner,   // 屏幕左下角（按屏幕宽度比例留边）
        TrayLeft      // 托盘区左侧（TrafficMonitor 风格）
    }

    /// <summary>
    /// 任务栏网速条：无边框、置顶、不抢焦点的窄条，覆盖在任务栏上显示 ↑↓ 速率。
    /// 用分层窗口（UpdateLayeredWindow）实现逐像素透明，背景真透明只留文字。
    /// Win11 已不支持第三方 DeskBand，这是"精确覆盖"方案。
    /// </summary>
    public class TaskbarStrip : Form
    {
        private readonly Timer sampler;
        private readonly Timer reposer;
        private double lastIn = 0, lastOut = 0;
        private ulong lastInPending, lastOutPending;
        private DateTime lastSample = DateTime.MinValue;
        private NetworkInterface nic;
        private string nicLabel = "";

        private const int StripWidth = 168;
        private const int Gap = 8;
        private const int FallbackTrayWidth = 260;
        private const double LeftRatio = 0.018;   // 左边缘留白 = 屏幕宽度 1.8%

        /// <summary>位置模式。</summary>
        public StripAnchor Anchor = StripAnchor.LeftCorner;
        /// <summary>true = 背景透明（只显示文字）；false = 深色底。</summary>
        public bool Transparent = true;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int CX, CY; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")] private static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr child, string cls, string title);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_ALPHA = 0x01;

        public TaskbarStrip()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.Black;
            Size = new Size(StripWidth, 44);

            sampler = new Timer();
            sampler.Interval = 1000;
            sampler.Tick += delegate { Sample(); };

            reposer = new Timer();
            reposer.Interval = 2000;
            reposer.Tick += delegate { Reposition(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000080 | 0x08000000 | 0x00080000;   // TOOLWINDOW | NOACTIVATE | LAYERED
                return cp;
            }
        }

        public void TrackNic(NetworkInterface n, string label)
        {
            nic = n;
            nicLabel = label ?? "";
            lastSample = DateTime.MinValue;
        }

        public void Start()
        {
            Show();
            Reposition();
            lastSample = DateTime.MinValue;
            sampler.Start();
            reposer.Start();
        }

        public void Stop()
        {
            sampler.Stop();
            reposer.Stop();
            Hide();
        }

        /// <summary>任务栏几何：优先取真实任务栏窗口，退化为屏幕/工作区差值。</summary>
        private static Rectangle TaskbarRect(out Rectangle screenBounds, out Rectangle work)
        {
            var screen = Screen.PrimaryScreen;
            screenBounds = screen.Bounds;
            work = screen.WorkingArea;

            IntPtr tb = FindWindow("Shell_TrayWnd", null);
            if (tb != IntPtr.Zero)
            {
                RECT r;
                GetWindowRect(tb, out r);
                return new Rectangle(r.L, r.T, r.R - r.L, r.B - r.T);
            }
            int th = screenBounds.Bottom - work.Bottom;
            if (th <= 0) th = 48;
            return new Rectangle(screenBounds.Left, work.Bottom, screenBounds.Width, th);
        }

        private void Reposition()
        {
            try
            {
                Rectangle screen, work;
                var bar = TaskbarRect(out screen, out work);

                // 自动隐藏时任务栏会滑出屏幕：此时一并隐藏
                if (bar.Top >= screen.Bottom - 2 || bar.Bottom <= screen.Top + 2)
                {
                    if (Visible) Hide();
                    return;
                }
                if (!Visible) Show();

                int x;
                if (Anchor == StripAnchor.TrayLeft)
                {
                    IntPtr tb = FindWindow("Shell_TrayWnd", null);
                    int trayLeft = bar.Right - FallbackTrayWidth;
                    IntPtr tray = tb != IntPtr.Zero ? FindWindowEx(tb, IntPtr.Zero, "TrayNotifyWnd", null) : IntPtr.Zero;
                    if (tray != IntPtr.Zero)
                    {
                        RECT tr;
                        GetWindowRect(tray, out tr);
                        trayLeft = tr.L;
                    }
                    x = trayLeft - StripWidth - Gap;
                    if (x < bar.Left + 8) x = bar.Left + 8;
                }
                else
                {
                    // 左下角：按屏幕宽度比例留边
                    x = bar.Left + (int)Math.Round(bar.Width * LeftRatio);
                }

                int y = bar.Top + 2;
                int h = Math.Max(24, bar.Height - 4);

                SetBounds(x, y, StripWidth, h);
                if (IsHandleCreated)
                {
                    SetWindowPos(Handle, HWND_TOPMOST, x, y, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                }
                Render();
            }
            catch { }
        }

        private void Sample()
        {
            try
            {
                if (nic == null || nic.OperationalStatus != OperationalStatus.Up)
                {
                    Render();
                    return;
                }
                var st = nic.GetIPv4Statistics();
                ulong inB = (ulong)st.BytesReceived;
                ulong outB = (ulong)st.BytesSent;

                if (lastSample != DateTime.MinValue)
                {
                    double sec = (DateTime.Now - lastSample).TotalSeconds;
                    if (sec > 0.2)
                    {
                        double inK = (inB - lastInPending) / 1024.0 / sec;
                        double outK = (outB - lastOutPending) / 1024.0 / sec;
                        lastIn = inK < 0 ? 0 : inK;
                        lastOut = outK < 0 ? 0 : outK;
                    }
                }
                lastInPending = inB;
                lastOutPending = outB;
                lastSample = DateTime.Now;
                Render();
            }
            catch { }
        }

        /// <summary>绘制到 32bpp ARGB 位图并推给分层窗口（逐像素透明）。</summary>
        private void Render()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;

            int w = Width, h = Height;
            using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    if (!Transparent)
                    {
                        using (var bg = new SolidBrush(Theme.Panel))
                            g.FillRectangle(bg, 0, 0, w, h);
                    }

                    bool offline = nic == null || nic.OperationalStatus != OperationalStatus.Up;
                    string down = offline ? "离线" : Speed(lastIn);
                    string up = offline ? "—" : Speed(lastOut);

                    var font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
                    using (var bDown = new SolidBrush(offline ? Theme.Bad : Theme.Accent))
                    using (var bUp = new SolidBrush(offline ? Theme.Bad : Theme.Warn))
                    using (var bLbl = new SolidBrush(Color.FromArgb(200, Theme.Sub)))
                    using (var sf = new StringFormat())
                    {
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString("↓", font, bDown, new RectangleF(4, 0, 12, h), sf);
                        g.DrawString(down, font, bDown, new RectangleF(16, 0, 62, h), sf);
                        g.DrawString("↑", font, bUp, new RectangleF(82, 0, 12, h), sf);
                        g.DrawString(up, font, bUp, new RectangleF(94, 0, 62, h), sf);
                    }
                    font.Dispose();
                }

                // 推送到分层窗口
                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
                IntPtr old = SelectObject(memDc, hBmp);

                var ptDst = new POINT { X = Left, Y = Top };
                var size = new SIZE { CX = w, CY = h };
                var ptSrc = new POINT { X = 0, Y = 0 };
                var blend = new BLENDFUNCTION
                {
                    BlendOp = 0,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };

                UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref size, memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);

                SelectObject(memDc, old);
                DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static string Speed(double kbs)
        {
            if (kbs < 1)
            {
                // 不足 1 KB/s 时显示 0.00K，能看见微小流量在动
                return kbs.ToString("F2") + "K";
            }
            if (kbs < 1024) return kbs.ToString("F0") + "K";
            // 1M 以上保留两位小数，与 0.00K 精度一致
            return (kbs / 1024).ToString("F2") + "M";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // 分层窗口由 Render() 统一绘制，这里留空避免闪烁
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (sampler != null) sampler.Dispose();
                if (reposer != null) reposer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}