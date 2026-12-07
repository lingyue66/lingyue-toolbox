using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 全局视觉规范。新增模块直接复用这里的色板与字体，保证工具箱外观统一。
    /// </summary>
    public static class Theme
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumChildProc callback, IntPtr lParam);

        private delegate bool EnumChildProc(IntPtr hWnd, IntPtr lParam);

        /// <summary>
        /// 把控件（含其子窗口：滚动条、勾选框）挂到深色 Explorer 主题。
        /// WinForms 无法给这些系统绘制元素配色，只能走主题方案。
        /// </summary>
        public static void Darken(Control control)
        {
            if (control == null) return;
            control.HandleCreated += delegate
            {
                ApplyDark(control.Handle);
                // 滚动条等子窗口在句柄创建后才生成，稍后再刷一遍
                try
                {
                    control.BeginInvoke((MethodInvoker)delegate { ApplyDark(control.Handle); });
                }
                catch { }
            };
            if (control.IsHandleCreated) ApplyDark(control.Handle);
        }

        private static void ApplyDark(IntPtr handle)
        {
            try { SetWindowTheme(handle, "DarkMode_Explorer", null); }
            catch { }
            try
            {
                EnumChildWindows(handle, delegate(IntPtr h, IntPtr l)
                {
                    try { SetWindowTheme(h, "DarkMode_Explorer", null); } catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }
        public static readonly Color Bg = Color.FromArgb(15, 18, 26);
        public static readonly Color Panel = Color.FromArgb(24, 30, 42);
        public static readonly Color Panel2 = Color.FromArgb(31, 39, 54);
        public static readonly Color Line = Color.FromArgb(45, 55, 72);
        public static readonly Color Text = Color.FromArgb(232, 236, 244);
        public static readonly Color Sub = Color.FromArgb(148, 163, 184);
        public static readonly Color Accent = Color.FromArgb(56, 189, 248);
        public static readonly Color Good = Color.FromArgb(74, 222, 128);
        public static readonly Color Warn = Color.FromArgb(251, 191, 36);
        public static readonly Color Bad = Color.FromArgb(248, 113, 113);
        public static readonly Color Brand = Color.FromArgb(226, 35, 26);
        public static readonly Color BrandYellow = Color.FromArgb(255, 195, 0);

        public static readonly Font Body = new Font("Microsoft YaHei UI", 9F);
        public static readonly Font Bold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        public static readonly Font Title = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold);
        public static readonly Font Small = new Font("Microsoft YaHei UI", 8.5F);
        public static readonly Font Mono = new Font("Consolas", 8.5F);

        /// <summary>统一样式的按钮。primary=强调色，warnStyle=警示文字色。</summary>
        public static Button Button(string text, int x, int y, int w, bool primary, bool warnStyle)
        {
            var b = new Button();
            b.Text = text;
            b.Font = Body;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = Line;
            b.Size = new Size(w, 34);
            b.Location = new Point(x, y);
            b.Cursor = Cursors.Hand;
            if (primary)
            {
                b.BackColor = Accent;
                b.ForeColor = Color.FromArgb(10, 25, 35);
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(125, 211, 252);
            }
            else
            {
                b.BackColor = Panel2;
                b.ForeColor = warnStyle ? Warn : Text;
                b.FlatAppearance.MouseOverBackColor = Line;
            }
            return b;
        }

        public static Label Label(string text, Font font, Color color, int x, int y)
        {
            var l = new Label();
            l.Text = text;
            l.Font = font;
            l.ForeColor = color;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            l.BackColor = Color.Transparent;
            return l;
        }
    }
}