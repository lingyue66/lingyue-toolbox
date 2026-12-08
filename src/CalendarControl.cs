using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 万年历：月视图（7×6 网格），每日显示农历与节日；头部显示干支年、生肖、当月节气缺失提示。
    /// 月份切换按钮 + 回今天。农历换算见 LunarCalendar。
    /// </summary>
    public class CalendarControl : UserControl, IToolboxModule
    {
        private Panel topBar;
        private Label lblTitle, lblYearInfo;
        private Button btnPrev, btnNext, btnToday;
        private TableLayoutPanel grid;
        private DateTime viewMonth;    // 当月 1 号
        private readonly Dictionary<int, Label> dayCells = new Dictionary<int, Label>();

        public CalendarControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            viewMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            BuildUi();
            MinimumSize = new Size(700, 400);
            LayoutChildren();
            Rebuild();
        }

        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label("万年历", Theme.Title, Theme.Text, 24, 14);
            topBar.Controls.Add(lblTitle);

            lblYearInfo = new Label();
            lblYearInfo.Font = Theme.Small;
            lblYearInfo.ForeColor = Theme.Accent;
            lblYearInfo.AutoSize = true;
            lblYearInfo.BackColor = Color.Transparent;
            topBar.Controls.Add(lblYearInfo);

            btnPrev = Theme.Button("◀ 上月", 24, 54, 88, false, false);
            btnNext = Theme.Button("下月 ▶", 116, 54, 88, false, false);
            btnToday = Theme.Button("回到今天", 208, 54, 96, false, false);
            btnPrev.Click += delegate { viewMonth = viewMonth.AddMonths(-1); Rebuild(); };
            btnNext.Click += delegate { viewMonth = viewMonth.AddMonths(1); Rebuild(); };
            btnToday.Click += delegate
            {
                viewMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                Rebuild();
            };
            topBar.Controls.AddRange(new Control[] { btnPrev, btnNext, btnToday });

            grid = new TableLayoutPanel();
            grid.ColumnCount = 7;
            grid.RowCount = 7;
            grid.BackColor = Theme.Bg;
            grid.Padding = new Padding(16, 8, 16, 8);
            Controls.Add(grid);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null && grid != null) LayoutChildren();
        }

        public void Relayout() { LayoutChildren(); }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 92);
            grid.SetBounds(0, 92, w, Math.Max(100, h - 92));
        }

        // ================= 渲染 =================
        private void Rebuild()
        {
            grid.Controls.Clear();
            dayCells.Clear();
            grid.ColumnStyles.Clear();
            for (int i = 0; i < 7; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            grid.RowStyles.Clear();
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));   // 星期表头
            for (int i = 0; i < 6; i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            foreach (var wd in new[] { "一", "二", "三", "四", "五", "六", "日" })
            {
                var h = new Label();
                h.Text = "周" + wd;
                h.Font = Theme.Bold;
                h.ForeColor = Theme.Sub;
                h.TextAlign = ContentAlignment.MiddleCenter;
                h.Dock = DockStyle.Fill;
                h.BackColor = Theme.Panel2;
                h.Margin = new Padding(1);
                grid.Controls.Add(h, Array.IndexOf(new[] { "一", "二", "三", "四", "五", "六", "日" }, wd), 0);
            }

            // 周一为第一列
            int firstCol = ((int)viewMonth.DayOfWeek + 6) % 7;
            int days = DateTime.DaysInMonth(viewMonth.Year, viewMonth.Month);
            int row = 1, col = firstCol;
            var today = DateTime.Today;

            for (int d = 1; d <= days; d++)
            {
                var date = new DateTime(viewMonth.Year, viewMonth.Month, d);
                var lunar = LunarCalendar.SolarToLunar(date);
                bool isToday = date == today;

                var cell = MakeDayCell(date, lunar, isToday);
                grid.Controls.Add(cell, col, row);
                dayCells[d] = (Label)((Panel)cell).Controls[0];

                col++;
                if (col == 7) { col = 0; row++; }
            }

            // 年份信息行
            var lv = LunarCalendar.SolarToLunar(new DateTime(viewMonth.Year, viewMonth.Month, 1));
            lblYearInfo.Text = string.Format("农历{0}年（{1}年）· 公历 {2} 年 {3} 月",
                LunarCalendar.GengZhiYear(lv.Year), LunarCalendar.Animal(lv.Year),
                viewMonth.Year, viewMonth.Month);
            lblYearInfo.Location = new Point(320, 62);
        }

        private Control MakeDayCell(DateTime date, LunarCalendar.LunarDate lunar, bool isToday)
        {
            var cell = new Panel();
            cell.BackColor = isToday ? Color.FromArgb(33, 43, 60) : Theme.Panel;
            cell.Margin = new Padding(1);
            cell.Dock = DockStyle.Fill;

            var top = new Label();
            top.Font = isToday ? Theme.Bold : Theme.Body;
            top.ForeColor = isToday ? Theme.Accent : Theme.Text;
            top.Text = date.Day.ToString();
            top.AutoSize = true;
            top.Location = new Point(10, 6);
            top.BackColor = Color.Transparent;
            cell.Controls.Add(top);

            // 节日优先，其次农历日序（初一显示月名）
            string label = "";
            Color lc = Theme.Sub;
            string festival = LunarCalendar.LunarFestival(lunar.Month, lunar.Day, lunar.IsLeapMonth);
            string solarF = LunarCalendar.SolarFestival(date.Month, date.Day);
            if (festival.Length > 0)
            {
                label = festival;
                lc = Theme.Warn;
                top.ForeColor = Theme.Warn;
            }
            else if (solarF.Length > 0)
            {
                label = solarF;
                lc = Theme.Warn;
                top.ForeColor = Theme.Warn;
            }
            else if (LunarCalendar.IsLunarYearLastDay(lunar))
            {
                label = "除夕";
                lc = Theme.Warn;
                top.ForeColor = Theme.Warn;
            }
            else
            {
                label = lunar.Day == 1
                    ? ((lunar.IsLeapMonth ? "闰" : "") + (new[] { "正", "二", "三", "四", "五", "六", "七", "八", "九", "十", "冬", "腊" })[lunar.Month - 1] + "月")
                    : LunarCalendar.ShortDayText(lunar.Day);
                if (lunar.Day == 1 || lunar.Day == 15) lc = Theme.Sub;
            }

            var bottom = new Label();
            bottom.Font = Theme.Small;
            bottom.ForeColor = lc;
            bottom.Text = label;
            bottom.AutoSize = true;
            bottom.Location = new Point(10, 28);
            bottom.BackColor = Color.Transparent;
            cell.Controls.Add(bottom);

            return cell;
        }
    }
}