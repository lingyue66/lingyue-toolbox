using System;
using System.Collections.Generic;
using System.Drawing;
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

        private List<ModuleDef> modules = new List<ModuleDef>();
        private Dictionary<int, Control> cache = new Dictionary<int, Control>();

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

            LoadModules();
            LayoutChildren();

            if (nav.Items.Count > 0) nav.SelectedIndex = 0;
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
                    nav.SelectedIndex = i;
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
            lblVersion.Text = "v2.3.6";
            lblVersion.Font = Theme.Small;
            lblVersion.ForeColor = Theme.Sub;
            lblVersion.TextAlign = ContentAlignment.MiddleRight;
            lblVersion.BackColor = Color.Transparent;
            header.Controls.Add(lblVersion);

            navPanel = new Panel();
            navPanel.BackColor = Theme.Panel;
            Controls.Add(navPanel);

            nav = new ListBox();
            nav.DrawMode = DrawMode.OwnerDrawFixed;
            nav.ItemHeight = 58;
            nav.BorderStyle = BorderStyle.None;
            nav.BackColor = Theme.Panel;
            nav.ForeColor = Theme.Text;
            nav.Font = Theme.Body;
            nav.DrawItem += Nav_DrawItem;
            nav.SelectedIndexChanged += delegate
            {
                if (nav.SelectedIndex >= 0) ShowModule(nav.SelectedIndex);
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
            foreach (var m in modules) nav.Items.Add(m);
            nav.EndUpdate();
        }

        private void Nav_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= nav.Items.Count) return;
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
            // 窗口真正显示后按最终客户区重排一次，覆盖“构造期尺寸偏小”的情况
            LayoutChildren();
            if (currentModule != null)
            {
                var m = currentModule as IToolboxModule;
                if (m != null) m.Relayout();
            }
        }
    }
}