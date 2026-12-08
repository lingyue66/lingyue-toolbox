using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 信息页基类：标题栏 + 刷新按钮 + 键值表格。五个硬件检测模块共用，
    /// 新的信息类模块继承后只写 LoadData() 即可。
    /// </summary>
    public class InfoPageBase : UserControl, IToolboxModule
    {
        protected Panel topBar;
        protected Label lblTitle;
        protected Button btnRefresh;
        protected TableLayoutPanel table;
        private readonly string pageTitle;

        protected InfoPageBase(string title)
        {
            pageTitle = title;
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(700, 300);
            LayoutChildren();
        }

        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label(pageTitle, Theme.Title, Theme.Text, 24, 14);
            topBar.Controls.Add(lblTitle);

            btnRefresh = Theme.Button("刷新", 24, 54, 80, false, false);
            btnRefresh.Click += delegate { LoadData(); };
            topBar.Controls.Add(btnRefresh);

            table = new TableLayoutPanel();
            table.BackColor = Theme.Bg;
            table.ColumnCount = 2;
            table.RowCount = 1;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            table.Padding = new Padding(20, 10, 20, 10);
            table.AutoScroll = false;
            Controls.Add(table);
            Theme.Darken(table);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null && table != null) LayoutChildren();
        }

        public void Relayout() { LayoutChildren(); }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 92);
            table.SetBounds(0, 92, w, Math.Max(60, h - 92));
        }

        protected virtual void LoadData()
        {
            table.Controls.Clear();
            table.RowCount = 0;
        }

        protected void AddSection(string name)
        {
            var l = new Label();
            l.Text = name;
            l.Font = Theme.Bold;
            l.ForeColor = Theme.Accent;
            l.AutoSize = true;
            l.Margin = new Padding(0, 14, 0, 2);
            l.BackColor = Color.Transparent;
            table.RowCount++;
            table.Controls.Add(l, 0, table.RowCount - 1);
            table.SetColumnSpan(l, 2);

            var line = new Panel();
            line.BackColor = Theme.Line;
            line.Height = 1;
            line.Margin = new Padding(0, 0, 0, 6);
            table.RowCount++;
            table.Controls.Add(line, 0, table.RowCount - 1);
            table.SetColumnSpan(line, 2);
        }

        protected void AddRow(string name, string value)
        {
            var l = MakeLabel(name, Theme.Sub);
            var v = MakeLabel(value, Theme.Text);
            v.MaximumSize = new Size(Math.Max(200, table.Width - 210), 0);
            table.RowCount++;
            table.Controls.Add(l, 0, table.RowCount - 1);
            table.Controls.Add(v, 1, table.RowCount - 1);
        }

        private static Label MakeLabel(string text, Color color)
        {
            var l = new Label();
            l.Text = text == null ? "" : text;
            l.ForeColor = color;
            l.Font = Theme.Body;
            l.AutoSize = true;
            l.BackColor = Color.Transparent;
            l.Margin = new Padding(0, 4, 8, 4);
            return l;
        }

        // ---------- WMI 辅助 ----------
        /// <summary>
        /// 查询并立即物化结果。注意：ManagementObjectSearcher.Get() 是惰性的，
        /// "无效类"等错误常在枚举时才抛出，所以枚举也要包在 try 里。
        /// 失败返回 null，调用方按"读不到"处理。
        /// </summary>
        protected static ManagementObjectCollection Query(string wql)
        {
            return QueryIn("root\\cimv2", wql);
        }

        /// <summary>在指定命名空间查询（root\WMI 里的类如 SMART、电池容量要走这里）。</summary>
        protected static ManagementObjectCollection QueryIn(string ns, string wql)
        {
            try
            {
                var scope = new ManagementScope("\\\\localhost\\" + ns);
                scope.Connect();
                var s = new ManagementObjectSearcher(scope, new ObjectQuery(wql));
                var col = s.Get();
                // 强制枚举一次，把异常挡在这里
                foreach (ManagementBaseObject m in col) { break; }
                return col;
            }
            catch { return null; }
        }

        protected static string Safe(ManagementBaseObject o, string name)
        {
            try
            {
                var v = o[name];
                return v == null ? "" : v.ToString();
            }
            catch { return ""; }
        }

        protected static string Safe(ManagementBaseObject o, string name, string unit)
        {
            string s = Safe(o, name);
            return s.Length == 0 ? "—" : s + " " + unit;
        }

        protected static double ToDouble(ManagementBaseObject o, string name, double def)
        {
            double r;
            if (double.TryParse(Safe(o, name), out r)) return r;
            return def;
        }

        protected static string HumanBytes(double bytes)
        {
            double gb = bytes / 1024.0 / 1024 / 1024;
            if (gb >= 1) return string.Format("{0:F2} GB", gb);
            return string.Format("{0:F0} MB", bytes / 1024.0 / 1024);
        }
    }
}