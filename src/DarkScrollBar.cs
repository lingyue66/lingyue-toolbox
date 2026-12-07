using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 自绘深色滚动条：上下箭头 + 轨道 + 圆角滑块，颜色全部取自 Theme。
    /// 挂在已设 ScrollBars=None 的 DataGridView 上，双向同步滚动。
    /// 内容一屏放得下时自动隐藏，避免无意义的空轨道。
    /// </summary>
    public class DarkScrollBar : Control
    {
        private readonly DataGridView grid;
        private bool dragging = false;
        private int dragOffset = 0;
        private readonly Timer syncTimer;
        private int lastFirst = -1;
        private int lastRows = -1;

        /// <summary>供滚轮路由器反向查询所属表格。</summary>
        public DataGridView Grid { get { return grid; } }

        private const int MinThumb = 28;
        private const int ArrowZone = 16;

        public DarkScrollBar(DataGridView target)
        {
            grid = target;
            Width = 12;
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;

            grid.LocationChanged += delegate { Reposition(); };
            grid.SizeChanged += delegate { Reposition(); };
            grid.RowsAdded += delegate { UpdateVisibility(); };
            grid.RowsRemoved += delegate { UpdateVisibility(); };
            grid.Scroll += delegate { Invalidate(); };

            // 滚轮/键盘滚动不会总触发 Scroll 事件，用轻量定时器盯住首行变化，保证滑块同步
            syncTimer = new Timer();
            syncTimer.Interval = 120;
            syncTimer.Tick += delegate { SyncFromGrid(); };
            syncTimer.Start();
        }

        /// <summary>表格滚动位置变了（滚轮/键盘/代码）就重画滑块。</summary>
        private void SyncFromGrid()
        {
            if (grid == null || grid.IsDisposed) return;
            int first = grid.FirstDisplayedScrollingRowIndex;
            int rows = grid.Rows.Count;
            if (first != lastFirst || rows != lastRows)
            {
                lastFirst = first;
                lastRows = rows;
                UpdateVisibility();
            }
        }

        /// <summary>鼠标落在滚动条上滚轮时，直接带动表格。</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollBy(e.Delta > 0 ? -3 : 3);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && syncTimer != null) syncTimer.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>贴到表格右侧（表格布局时已预留本条宽度，互不遮挡）。</summary>
        public void Reposition()
        {
            if (Parent == null || grid == null) return;
            int x = grid.Right;
            if (x + Width > Parent.ClientSize.Width) x = Parent.ClientSize.Width - Width;
            int y = grid.Top + grid.ColumnHeadersHeight;
            int h = grid.Height - grid.ColumnHeadersHeight;
            if (h < 60) h = 60;
            SetBounds(x, y, Width, h);
            UpdateVisibility();
        }

        // ---------- 数值换算 ----------
        private int MaxFirst
        {
            get
            {
                int rows = grid.Rows.Count;
                int visible = grid.DisplayedRowCount(true);
                int m = rows - visible;
                return m < 0 ? 0 : m;
            }
        }

        private int TrackTop { get { return ArrowZone; } }

        private int TrackHeight { get { return Height - ArrowZone * 2; } }

        private Rectangle ThumbRect()
        {
            int total = grid.Rows.Count;
            int visible = grid.DisplayedRowCount(true);
            if (total <= 0 || visible <= 0 || total <= visible) return Rectangle.Empty;

            int trackH = TrackHeight;
            int thumbH = (int)Math.Round((double)visible / total * trackH);
            if (thumbH < MinThumb) thumbH = MinThumb;
            if (thumbH > trackH) thumbH = trackH;

            int first = grid.FirstDisplayedScrollingRowIndex;
            if (first < 0) first = 0;
            if (first > MaxFirst) first = MaxFirst;
            int travel = trackH - thumbH;
            int top = TrackTop + (MaxFirst == 0 ? 0 : (int)Math.Round((double)first / MaxFirst * travel));
            return new Rectangle(1, top, Width - 2, thumbH);
        }

        private void ScrollTo(int first)
        {
            if (first < 0) first = 0;
            if (first > MaxFirst) first = MaxFirst;
            try { grid.FirstDisplayedScrollingRowIndex = first; }
            catch { }
        }

        private void ScrollBy(int delta)
        {
            int first = grid.FirstDisplayedScrollingRowIndex;
            if (first < 0) first = 0;
            ScrollTo(first + delta);
            Invalidate();
        }

        private void UpdateVisibility()
        {
            Visible = MaxFirst > 0;
            Invalidate();
        }

        // ---------- 绘制 ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var back = new SolidBrush(Theme.Panel))
                g.FillRectangle(back, ClientRectangle);

            // 分隔线：箭头区与轨道之间
            using (var pen = new Pen(Theme.Line))
            {
                g.DrawLine(pen, 1, ArrowZone, Width - 2, ArrowZone);
                g.DrawLine(pen, 1, Height - ArrowZone, Width - 2, Height - ArrowZone);
            }

            DrawArrow(g, true, new Rectangle(0, 0, Width, ArrowZone));
            DrawArrow(g, false, new Rectangle(0, Height - ArrowZone, Width, ArrowZone));

            var thumb = ThumbRect();
            if (thumb.IsEmpty) return;
            using (var b = new SolidBrush(Color.FromArgb(72, 86, 112)))
            using (var path = RoundRect(thumb, 4))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(b, path);
            }
        }

        private static void DrawArrow(Graphics g, bool up, Rectangle zone)
        {
            using (var b = new SolidBrush(Theme.Sub))
            {
                float cx = zone.X + zone.Width / 2f;
                float cy = zone.Y + zone.Height / 2f;
                const float s = 3.5f;
                PointF[] pts = up
                    ? new[] { new PointF(cx, cy - s), new PointF(cx - s, cy + s), new PointF(cx + s, cy + s) }
                    : new[] { new PointF(cx, cy + s), new PointF(cx - s, cy - s), new PointF(cx + s, cy - s) };
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPolygon(b, pts);
            }
        }

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------- 交互 ----------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();   // 抢焦点，避免点完箭头把选中行带跑

            if (e.Y < ArrowZone) { ScrollBy(-2); return; }
            if (e.Y > Height - ArrowZone) { ScrollBy(2); return; }

            var thumb = ThumbRect();
            if (thumb.IsEmpty) return;

            if (thumb.Contains(e.Location))
            {
                dragging = true;
                dragOffset = e.Y - thumb.Y;
            }
            else
            {
                int visible = grid.DisplayedRowCount(true);
                int first = grid.FirstDisplayedScrollingRowIndex;
                if (first < 0) first = 0;
                ScrollTo(e.Y < thumb.Y ? first - visible : first + visible);
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            var thumb = ThumbRect();
            if (thumb.IsEmpty) return;

            int travel = TrackHeight - thumb.Height;
            if (travel <= 0) return;

            int top = e.Y - dragOffset;
            if (top < TrackTop) top = TrackTop;
            if (top > TrackTop + travel) top = TrackTop + travel;
            int first = (int)Math.Round((double)(top - TrackTop) / travel * MaxFirst);
            ScrollTo(first);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
        }
    }
}