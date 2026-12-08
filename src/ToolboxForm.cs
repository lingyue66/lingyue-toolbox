using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 工具箱外壳：顶部标识 + 左侧模块导航 + 右侧内容区。
    /// 只认识 ModuleRegistry，不认识任何具体模块，新增模块无需改这里。
    /// </summary>
    public class ToolboxForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private Panel header, navPanel, content;
        private ListBox nav;
        private Label lblVersion;
        private NotifyIcon tray;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem miTaskbar;
        private TaskbarStrip taskbarStrip;

        private List<ModuleDef> modules = new List<ModuleDef>();
        private Dictionary<int, Control> cache = new Dictionary<int, Control>();
        private bool realClose = false;   // 区分「最小化到托盘」与真退出

        public ToolboxForm()
        {
            Text = "灵岳工具箱";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            BuildUi();

            var wa = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(1000, 640);

            // 默认窗口模式启动：常规尺寸居中显示，需要全屏时自己点最大化
            int w0 = Math.Min(1180, Math.Max(1000, wa.Width - 120));
            int h0 = Math.Min(740, Math.Max(640, wa.Height - 120));
            Size = new Size(w0, h0);
            StartPosition = FormStartPosition.Manual;
            Location = new Point(
                wa.X + Math.Max(0, (wa.Width - w0) / 2),
                wa.Y + Math.Max(0, (wa.Height - h0) / 2));

            // 窗口位置/尺寸记忆：存在 window.json 就恢复（仍不记忆最大化态）
            RestoreWindowPos(wa);

            LoadModules();
            LayoutChildren();
            BuildTray();

            // 首项是分组标题行，选第一个真模块
            if (modules.Count > 0) nav.SelectedIndex = ModuleToNavIndex(0);
        }

        /// <summary>按名称直达某个模块（供命令行参数 / 快捷方式使用）。</summary>
        public bool SelectModule(string title)
        {
            if (string.IsNullOrEmpty(title) || nav.Items.Count == 0) return false;
            for (int i = 0; i < modules.Count; i++)
            {
                var m = modules[i];
                if (m.Title == title || m.Title.StartsWith(title))
                {
                    nav.SelectedIndex = ModuleToNavIndex(i);
                    return true;
                }
            }
            return false;
        }

        private void BuildUi()
        {
            header = new Panel();
            header.BackColor = Theme.Panel;
            Controls.Add(header);

            var logo = new Panel();
            logo.BackColor = Color.Transparent;
            logo.SetBounds(24, 20, 24, 24);
            logo.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var b1 = new SolidBrush(Theme.Brand))
                using (var b2 = new SolidBrush(Theme.BrandYellow))
                {
                    e.Graphics.FillRectangle(b1, 0, 0, 12, 24);
                    e.Graphics.FillRectangle(b2, 12, 0, 12, 24);
                }
            };
            header.Controls.Add(logo);

            var title = Theme.Label("灵岳工具箱", Theme.Title, Theme.Text, 58, 12);
            header.Controls.Add(title);

            var sub = Theme.Label("本地工具集合 · 数据不上传", Theme.Small, Theme.Sub, 60, 42);
            header.Controls.Add(sub);

            lblVersion = new Label();
            lblVersion.Text = "v2.7.2";
            lblVersion.Font = Theme.Small;
            lblVersion.ForeColor = Theme.Sub;
            lblVersion.TextAlign = ContentAlignment.MiddleRight;
            lblVersion.BackColor = Color.Transparent;
            header.Controls.Add(lblVersion);

            navPanel = new Panel();
            navPanel.BackColor = Theme.Panel;
            Controls.Add(navPanel);

            nav = new ListBox();
            nav.DrawMode = DrawMode.OwnerDrawVariable;
            nav.ItemHeight = 58;
            nav.BorderStyle = BorderStyle.None;
            nav.BackColor = Theme.Panel;
            nav.ForeColor = Theme.Text;
            nav.Font = Theme.Body;
            nav.DrawItem += Nav_DrawItem;
            nav.MeasureItem += Nav_MeasureItem;
            nav.SelectedIndexChanged += delegate
            {
                if (nav.SelectedIndex >= 0)
                {
                    int idx = NavIndexToModule(nav.SelectedIndex);
                    if (idx >= 0) ShowModule(idx);
                }
            };
            navPanel.Controls.Add(nav);

            content = new Panel();
            content.BackColor = Theme.Bg;
            Controls.Add(content);
        }

        private void LoadModules()
        {
            modules = ModuleRegistry.All();
            nav.BeginUpdate();
            nav.Items.Clear();
            string lastGroup = null;
            foreach (var m in modules)
            {
                // 与前一项分组不同且分组名非空时，先插入一行分组标题
                if (!string.IsNullOrEmpty(m.Group) && m.Group != lastGroup)
                {
                    nav.Items.Add(new NavGroupItem(m.Group));
                    lastGroup = m.Group;
                }
                else if (string.IsNullOrEmpty(m.Group)) lastGroup = null;
                nav.Items.Add(m);
            }
            nav.EndUpdate();
        }

        /// <summary>导航占位类型：分组标题行。</summary>
        private class NavGroupItem
        {
            public string Text;
            public NavGroupItem(string text) { Text = text; }
            public override string ToString() { return Text; }
        }

        /// <summary>导航列表位置 → 模块索引（跳过分组标题行）。</summary>
        private int NavIndexToModule(int navIndex)
        {
            int moduleCount = -1;
            for (int i = 0; i <= navIndex && i < nav.Items.Count; i++)
            {
                if (nav.Items[i] is ModuleDef) moduleCount++;
            }
            return moduleCount;
        }

        /// <summary>模块索引 → 导航列表位置；模块索引无效（点中分组行）返回 -1。</summary>
        private int ModuleToNavIndex(int moduleIndex)
        {
            int mc = -1;
            for (int i = 0; i < nav.Items.Count; i++)
            {
                if (nav.Items[i] is ModuleDef)
                {
                    mc++;
                    if (mc == moduleIndex) return i;
                }
            }
            return -1;
        }

        private void Nav_MeasureItem(object sender, MeasureItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= nav.Items.Count) return;
            e.ItemHeight = nav.Items[e.Index] is NavGroupItem ? 24 : 58;
        }

        private void Nav_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= nav.Items.Count) return;

            // 分组标题行：小字标题 + 下划线，不参与选中
            var group = nav.Items[e.Index] as NavGroupItem;
            if (group != null)
            {
                using (var bg = new SolidBrush(Theme.Panel))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                TextRenderer.DrawText(e.Graphics, group.Text, Theme.Bold,
                    new Rectangle(e.Bounds.X + 20, e.Bounds.Y + 8, e.Bounds.Width - 40, 16),
                    Theme.Sub, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                using (var pen = new Pen(Theme.Line))
                    e.Graphics.DrawLine(pen, e.Bounds.X + 20, e.Bounds.Bottom - 6, e.Bounds.Right - 12, e.Bounds.Bottom - 6);
                return;
            }

            var m = nav.Items[e.Index] as ModuleDef;
            if (m == null) return;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (var bg = new SolidBrush(selected ? Theme.Panel2 : Theme.Panel))
                e.Graphics.FillRectangle(bg, e.Bounds);

            if (selected)
            {
                using (var accent = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(accent, new Rectangle(e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height));
            }

            var iconRect = new Rectangle(e.Bounds.X + 20, e.Bounds.Y + 17, 24, 24);
            using (var iconBg = new SolidBrush(selected ? Theme.Accent : Theme.Line))
                e.Graphics.FillRectangle(iconBg, iconRect);
            using (var iconFg = new SolidBrush(selected ? Color.FromArgb(10, 25, 35) : Theme.Sub))
                e.Graphics.DrawString(m.Title.Substring(0, 1), Theme.Bold, iconFg,
                    iconRect.X + 6, iconRect.Y + 3);

            using (var t = new SolidBrush(selected ? Theme.Text : Theme.Text))
                e.Graphics.DrawString(m.Title, Theme.Bold, t, e.Bounds.X + 58, e.Bounds.Y + 9);
            TextRenderer.DrawText(e.Graphics, m.Subtitle, Theme.Small,
                new Rectangle(e.Bounds.X + 58, e.Bounds.Y + 30, e.Bounds.Width - 70, 18),
                Theme.Sub, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void ShowModule(int index)
        {
            foreach (Control c in content.Controls) c.Visible = false;

            Control ctl;
            if (!cache.TryGetValue(index, out ctl))
            {
                ctl = modules[index].Create();
                ctl.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                ctl.SetBounds(0, 0, content.Width, content.Height);
                content.Controls.Add(ctl);
                cache[index] = ctl;
            }
            ctl.Visible = true;
            ctl.BringToFront();
            currentModule = ctl;
        }

        private Control currentModule;

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (header == null || navPanel == null || content == null || nav == null || lblVersion == null) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            const int headerH = 72;
            const int navW = 220;

            // 带最大化状态创建窗口时不会有 Resize 事件，首帧尺寸不可靠；
            // 用窗口真实客户区（含边框修正）而非构造期缓存值
            if (WindowState == FormWindowState.Maximized)
            {
                var cr = ClientRectangle;
                if (cr.Width > w) w = cr.Width;
                if (cr.Height > h) h = cr.Height;
            }

            header.SetBounds(0, 0, w, headerH);
            lblVersion.SetBounds(w - 140, 14, 116, 24);
            navPanel.SetBounds(0, headerH, navW, Math.Max(0, h - headerH));
            nav.SetBounds(8, 8, navW - 16, Math.Max(0, h - headerH - 16));
            content.SetBounds(navW, headerH, Math.Max(0, w - navW), Math.Max(0, h - headerH));

            // 主动通知当前模块重排：不依赖子控件 OnResize 的触发时序，最大化/拖拽后都能铺满
            if (currentModule != null)
            {
                currentModule.SetBounds(0, 0, content.ClientSize.Width, content.ClientSize.Height);
                var m = currentModule as IToolboxModule;
                if (m != null) m.Relayout();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int v = 1;
                DwmSetWindowAttribute(Handle, 20, ref v, 4);
            }
            catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // 窗口真正显示后按最终客户区重排一次，覆盖"构造期尺寸偏小"的情况
            LayoutChildren();
            if (currentModule != null)
            {
                var m = currentModule as IToolboxModule;
                if (m != null) m.Relayout();
            }
        }

        // ================= 托盘 =================
        private void BuildTray()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.BackColor = Theme.Panel;
            trayMenu.ForeColor = Theme.Text;

            var miShow = new ToolStripMenuItem("显示主窗口");
            miShow.Click += delegate { ShowFromTray(); };
            trayMenu.Items.Add(miShow);

            miTaskbar = new ToolStripMenuItem("任务栏显示网速");
            miTaskbar.CheckOnClick = true;
            miTaskbar.Checked = false;
            miTaskbar.Click += delegate { ToggleTaskbarStrip(miTaskbar.Checked); };
            trayMenu.Items.Add(miTaskbar);

            trayMenu.Items.Add(new ToolStripSeparator());

            var miExit = new ToolStripMenuItem("退出");
            miExit.Click += delegate
            {
                realClose = true;
                Close();
            };
            trayMenu.Items.Add(miExit);

            tray = new NotifyIcon();
            tray.Text = "灵岳工具箱";
            tray.Icon = MakeTrayIcon();
            tray.ContextMenuStrip = trayMenu;
            tray.Visible = true;
            tray.MouseDoubleClick += delegate { ShowFromTray(); };

            // 恢复上次的任务栏条开关
            if (ReadTaskbarFlag()) ToggleTaskbarStrip(true);
        }

        private void ToggleTaskbarStrip(bool on)
        {
            try
            {
                if (on)
                {
                    if (taskbarStrip == null)
                    {
                        taskbarStrip = new TaskbarStrip();
                        ApplyStripOptionsFromConfig();
                        var n = PickActiveNic();
                        taskbarStrip.TrackNic(n, n != null ? n.Name : "");
                    }
                    taskbarStrip.Start();
                }
                else if (taskbarStrip != null)
                {
                    taskbarStrip.Stop();
                }
                SaveTaskbarFlag(on);
                if (miTaskbar != null) miTaskbar.Checked = on;
            }
            catch { }
        }

        /// <summary>从配置读任务栏条选项（位置/透明）。</summary>
        private void ApplyStripOptionsFromConfig()
        {
            if (taskbarStrip == null) return;
            var cfg = ConfigSnapshot();
            taskbarStrip.Anchor = ReadBool(cfg, "stripTrayLeft", false) ? StripAnchor.TrayLeft : StripAnchor.LeftCorner;
            taskbarStrip.Transparent = ReadBool(cfg, "stripTransparent", true);
        }

        /// <summary>供网络监控页调用的选项入口。</summary>
        public void SetStripOptions(bool enabled, bool trayLeft, bool transparent)
        {
            try
            {
                var cfg = ConfigSnapshot();
                cfg["taskbar"] = enabled;
                cfg["stripTrayLeft"] = trayLeft;
                cfg["stripTransparent"] = transparent;
                WriteConfig(cfg);

                if (!enabled)
                {
                    if (taskbarStrip != null) taskbarStrip.Stop();
                    if (miTaskbar != null) miTaskbar.Checked = false;
                    return;
                }

                if (taskbarStrip == null)
                {
                    taskbarStrip = new TaskbarStrip();
                    var n = PickActiveNic();
                    taskbarStrip.TrackNic(n, n != null ? n.Name : "");
                }
                taskbarStrip.Anchor = trayLeft ? StripAnchor.TrayLeft : StripAnchor.LeftCorner;
                taskbarStrip.Transparent = transparent;
                taskbarStrip.Start();
                if (miTaskbar != null) miTaskbar.Checked = true;
            }
            catch { }
        }

        /// <summary>供网络监控页读取当前选项。</summary>
        public void GetStripOptions(out bool enabled, out bool trayLeft, out bool transparent)
        {
            var cfg = ConfigSnapshot();
            enabled = ReadBool(cfg, "taskbar", false);
            trayLeft = ReadBool(cfg, "stripTrayLeft", false);
            transparent = ReadBool(cfg, "stripTransparent", true);
        }

        private Dictionary<string, object> ConfigSnapshot()
        {
            try
            {
                string f = WindowConfigFile;
                if (System.IO.File.Exists(f))
                {
                    var d = new System.Web.Script.Serialization.JavaScriptSerializer()
                        .Deserialize<Dictionary<string, object>>(System.IO.File.ReadAllText(f, System.Text.Encoding.UTF8));
                    if (d != null) return d;
                }
            }
            catch { }
            return new Dictionary<string, object>();
        }

        private static bool ReadBool(Dictionary<string, object> cfg, string key, bool def)
        {
            object v;
            if (cfg != null && cfg.TryGetValue(key, out v) && v != null)
            {
                string s = Convert.ToString(v).ToLowerInvariant();
                if (s == "true" || s == "1") return true;
                if (s == "false" || s == "0") return false;
            }
            return def;
        }

        private void WriteConfig(Dictionary<string, object> cfg)
        {
            try
            {
                new System.Web.Script.Serialization.JavaScriptSerializer()
                    .Serialize(cfg);
                System.IO.File.WriteAllText(WindowConfigFile,
                    new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(cfg),
                    System.Text.Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>挑一个正在用的网卡给任务栏条采样。</summary>
        private static System.Net.NetworkInformation.NetworkInterface PickActiveNic()
        {
            try
            {
                var list = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                             && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                    .ToList();
                // 优先有默认网关的
                var withGw = list.FirstOrDefault(n =>
                {
                    try { return n.GetIPProperties().GatewayAddresses.Count > 0; }
                    catch { return false; }
                });
                return withGw ?? (list.Count > 0 ? list[0] : null);
            }
            catch { return null; }
        }

        private bool ReadTaskbarFlag()
        {
            try
            {
                string f = WindowConfigFile;
                if (!System.IO.File.Exists(f)) return false;
                var d = new System.Web.Script.Serialization.JavaScriptSerializer()
                    .Deserialize<Dictionary<string, object>>(System.IO.File.ReadAllText(f, System.Text.Encoding.UTF8));
                object v;
                if (d != null && d.TryGetValue("taskbar", out v))
                    return Convert.ToString(v) == "True" || Convert.ToString(v) == "true" || Convert.ToString(v) == "1";
            }
            catch { }
            return false;
        }

        private void SaveTaskbarFlag(bool on)
        {
            try
            {
                string f = WindowConfigFile;
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                Dictionary<string, object> d = new Dictionary<string, object>();
                if (System.IO.File.Exists(f))
                {
                    var old = ser.Deserialize<Dictionary<string, object>>(
                        System.IO.File.ReadAllText(f, System.Text.Encoding.UTF8));
                    if (old != null) d = old;
                }
                d["taskbar"] = on;
                System.IO.File.WriteAllText(f, ser.Serialize(d), System.Text.Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>网络监控模块的离线提醒入口。</summary>
        public void NotifyOffline(string nicName)
        {
            if (tray == null || !tray.Visible) return;
            tray.ShowBalloonTip(2500, "网络监控", nicName + " 已断开连接，请检查网线/Wi-Fi。",
                ToolTipIcon.Warning);
        }

        /// <summary>32×32 红黄双色块托盘图标（与 LOGO 一致，不依赖磁盘文件）。</summary>
        private static Icon MakeTrayIcon()
        {
            try
            {
                using (var bmp = new Bitmap(32, 32))
                {
                    using (var g = Graphics.FromImage(bmp))
                    using (var b1 = new SolidBrush(Theme.Brand))
                    using (var b2 = new SolidBrush(Theme.BrandYellow))
                    {
                        g.FillRectangle(b1, 0, 0, 16, 32);
                        g.FillRectangle(b2, 16, 0, 16, 32);
                    }
                    return Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch { return SystemIcons.Application; }
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        /// <summary>点 X：隐藏到托盘继续常驻；托盘右键「退出」或双击图标恢复。</summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!realClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                tray.ShowBalloonTip(1200, "灵岳工具箱", "已最小化到托盘，双击图标恢复，右键可退出。",
                    ToolTipIcon.Info);
                return;
            }
            SaveWindowPos();
            if (taskbarStrip != null)
            {
                try { taskbarStrip.Stop(); taskbarStrip.Dispose(); } catch { }
                taskbarStrip = null;
            }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            base.OnFormClosing(e);
        }

        // ================= 窗口位置记忆 =================
        private static string WindowConfigFile
        {
            get { return System.IO.Path.Combine(AppPaths.Root, "window.json"); }
        }

        private void RestoreWindowPos(Rectangle wa)
        {
            try
            {
                if (!System.IO.File.Exists(WindowConfigFile)) return;
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, int>>(
                    System.IO.File.ReadAllText(WindowConfigFile, System.Text.Encoding.UTF8));
                int x, y, w, h;
                if (d.TryGetValue("x", out x) && d.TryGetValue("y", out y) &&
                    d.TryGetValue("w", out w) && d.TryGetValue("h", out h))
                {
                    // 尺寸钳制；坐标必须在可见屏幕范围内（防止记忆了已拔掉的副屏位置）
                    if (w < 1000 || h < 640) return;
                    w = Math.Min(w, Screen.PrimaryScreen.Bounds.Width);
                    h = Math.Min(h, Screen.PrimaryScreen.Bounds.Height);
                    var visible = Screen.FromPoint(new Point(x + w / 2, y + h / 2)).WorkingArea;
                    if (x < visible.X - 40 || y < visible.Y - 40 ||
                        x + w > visible.Right + 40 || y + h > visible.Bottom + 40) return;

                    Size = new Size(w, h);
                    Location = new Point(x, y);
                }
            }
            catch { }
        }

        private void SaveWindowPos()
        {
            try
            {
                var d = new Dictionary<string, int>();
                d["x"] = Location.X;
                d["y"] = Location.Y;
                d["w"] = Size.Width;
                d["h"] = Size.Height;
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                System.IO.File.WriteAllText(WindowConfigFile, ser.Serialize(d), System.Text.Encoding.UTF8);
            }
            catch { }
        }
    }
}