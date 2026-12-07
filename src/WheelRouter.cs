using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 全局滚轮路由：鼠标悬停在哪张表格上，滚轮就滚哪张，不必先点一下拿焦点。
    /// WinForms 默认把 WM_MOUSEWHEEL 只发给焦点控件，这是本类存在的唯一原因。
    /// </summary>
    public class WheelRouter : IMessageFilter
    {
        private const int WM_MOUSEWHEEL = 0x020A;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT p);

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL) return false;

            long lp = m.LParam.ToInt64();
            int x = (short)(lp & 0xFFFF);
            int y = (short)((lp >> 16) & 0xFFFF);

            var grid = FindGridAt(new Point(x, y));
            if (grid == null) return false;

            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if (delta == 0) return false;

            int step = delta > 0 ? -3 : 3;
            int max = grid.Rows.Count - grid.DisplayedRowCount(true);
            if (max < 0) max = 0;
            int first = grid.FirstDisplayedScrollingRowIndex;
            if (first < 0) first = 0;
            int target = first + step;
            if (target < 0) target = 0;
            if (target > max) target = max;

            try { grid.FirstDisplayedScrollingRowIndex = target; }
            catch { }

            return true;   // 已消化，避免再重复滚一次
        }

        /// <summary>从鼠标下的窗口向上找 DataGridView（也认自绘滚动条）。</summary>
        private static DataGridView FindGridAt(Point screen)
        {
            IntPtr h = WindowFromPoint(new POINT { X = screen.X, Y = screen.Y });
            if (h == IntPtr.Zero) return null;

            Control c = Control.FromHandle(h);
            while (c != null)
            {
                var g = c as DataGridView;
                if (g != null) return g;

                var bar = c as DarkScrollBar;
                if (bar != null && bar.Grid != null) return bar.Grid;

                c = c.Parent;
            }
            return null;
        }
    }
}