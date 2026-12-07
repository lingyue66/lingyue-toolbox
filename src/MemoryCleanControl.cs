using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 内存清理模块：释放进程工作集（EmptyWorkingSet）。
    /// 需要管理员权限才能操作其他用户的进程；普通权限只清自己的。
    /// </summary>
    public class MemoryCleanControl : UserControl, IToolboxModule
    {
        [DllImport("psapi.dll")]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern void GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

        private Panel topBar, toolbar;
        private Label lblTitle, lblTotal, lblAvail, lblResult;
        private Button btnClean, btnDeep, btnRefresh;
        private DataGridView grid;
        private DarkScrollBar scrollBar;
        private bool busy = false;

        public MemoryCleanControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(700, 300);
            LayoutChildren();
            RefreshList();
            UpdateMemStatus();
        }

        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label("内存清理", Theme.Title, Theme.Text, 24, 12);
            topBar.Controls.Add(lblTitle);

            lblTotal = Theme.Label("", Theme.Small, Theme.Sub, 190, 20);
            topBar.Controls.Add(lblTotal);
            lblAvail = Theme.Label("", Theme.Small, Theme.Sub, 190, 42);
            topBar.Controls.Add(lblAvail);

            toolbar = new Panel();
            toolbar.BackColor = Theme.Bg;
            Controls.Add(toolbar);

            btnClean = Theme.Button("一键清理", 16, 10, 110, true, false);
            btnDeep = Theme.Button("深度清理", 136, 10, 110, false, false);
            btnRefresh = Theme.Button("刷新", 256, 10, 80, false, false);
            toolbar.Controls.AddRange(new Control[] { btnClean, btnDeep, btnRefresh });

            lblResult = Theme.Label("", Theme.Bold, Theme.Good, 16, 54);
            toolbar.Controls.Add(lblResult);

            

            grid = MakeGrid();
            Controls.Add(grid);
            scrollBar = new DarkScrollBar(grid);
            Controls.Add(scrollBar);
            Theme.Darken(grid);

            btnClean.Click += delegate { RunClean(false); };
            btnDeep.Click += delegate { RunClean(true); };
            btnRefresh.Click += delegate { RefreshList(); UpdateMemStatus(); };
        }

        private DataGridView MakeGrid()
        {
            var g = new DataGridView();
            g.BackgroundColor = Theme.Panel;
            g.BorderStyle = BorderStyle.None;
            g.ScrollBars = ScrollBars.None;
            g.Tag = "nosb";
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.ReadOnly = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.Font = Theme.Body;
            g.GridColor = Theme.Line;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.ColumnHeadersHeight = 38;
            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.Panel2;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Sub;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.Bold;
            g.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Panel2;
            g.DefaultCellStyle.BackColor = Theme.Panel;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(45, 78, 105);
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;
            g.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(20, 25, 36);
            g.RowTemplate.Height = 32;

            AddCol(g, "Name", "进程", 200, true);
            AddCol(g, "Mem", "占用 MB", 90, false);
            AddCol(g, "Pid", "PID", 70, false);
            AddCol(g, "Owner", "归属", 80, false);
            return g;
        }

        private static void AddCol(DataGridView g, string name, string header, int weight, bool autosize)
        {
            var c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.FillWeight = weight;
            g.Columns.Add(c);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null && toolbar != null && grid != null) LayoutChildren();
        }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 68);
            toolbar.SetBounds(0, 68, w, 92);
            int gy = 160;
            int gh = h - gy;
            if (gh < 80) gh = 80;
            grid.SetBounds(0, gy, w - 12, gh);
        }

        // ================= 数据 =================
        private class ProcInfo
        {
            public string Name;
            public int Pid;
            public long WorkingSet;
            public string Owner;
        }

        private void RefreshList()
        {
            grid.Rows.Clear();
            foreach (var p in GetTopProcesses(150))
            {
                int i = grid.Rows.Add();
                var row = grid.Rows[i];
                row.Cells["Name"].Value = p.Name;
                row.Cells["Mem"].Value = (p.WorkingSet / 1024.0 / 1024).ToString("F0");
                row.Cells["Pid"].Value = p.Pid;
                row.Cells["Owner"].Value = p.Owner;
            }
        }

        private static List<ProcInfo> GetTopProcesses(int topN)
        {
            var list = new List<ProcInfo>();
            var currentSession = Process.GetCurrentProcess().SessionId;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    var pi = new ProcInfo();
                    pi.Name = p.ProcessName;
                    pi.Pid = p.Id;
                    pi.WorkingSet = p.WorkingSet64;
                    pi.Owner = p.SessionId == currentSession ? "本会话" : "系统/他人";
                    list.Add(pi);
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            list.Sort((x, y) => y.WorkingSet.CompareTo(x.WorkingSet));
            if (list.Count > topN) list.RemoveRange(topN, list.Count - topN);
            return list;
        }

        

        private void UpdateMemStatus()
        {
            var m = new MEMORYSTATUSEX();
            m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref m);
            lblTotal.Text = "物理内存总量：" + Human(m.ullTotalPhys);
            lblAvail.Text = "当前可用：" + Human(m.ullAvailPhys) + "（已用 " + m.dwMemoryLoad + "%）";
            lblAvail.ForeColor = m.dwMemoryLoad > 85 ? Theme.Bad : (m.dwMemoryLoad > 70 ? Theme.Warn : Theme.Sub);
        }

        private static string Human(ulong bytes)
        {
            double gb = bytes / 1024.0 / 1024 / 1024;
            return gb >= 1 ? string.Format("{0:F1} GB", gb) : string.Format("{0:F0} MB", bytes / 1024.0 / 1024);
        }

        // ================= 清理 =================
        private void RunClean(bool deep)
        {
            if (busy) return;
            busy = true;
            btnClean.Enabled = false;
            btnDeep.Enabled = false;
            btnRefresh.Enabled = false;
            lblResult.Text = deep ? "深度清理中（全部进程）…" : "清理中（占用 > 100MB 的进程）…";
            lblResult.ForeColor = Theme.Sub;
            Application.DoEvents();

            var before = AvailPhys();
            long freed = 0;
            int touched = 0, failed = 0;
            long threshold = deep ? 10L * 1024 * 1024 : 100L * 1024 * 1024;

            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.WorkingSet64 >= threshold)
                    {
                        long wsBefore = p.WorkingSet64;
                        if (EmptyWorkingSet(p.Handle))
                        {
                            touched++;
                            long wsAfter;
                            try { wsAfter = p.WorkingSet64; } catch { wsAfter = 0; }
                            if (wsAfter < wsBefore) freed += wsBefore - wsAfter;
                        }
                        else failed++;
                    }
                }
                catch { failed++; }
                finally { try { p.Dispose(); } catch { } }
                if (touched % 5 == 0 && touched > 0) Application.DoEvents();
            }

            // 自身也收一下
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                EmptyWorkingSet(Process.GetCurrentProcess().Handle);
            }
            catch { }

            var after = AvailPhys();
            double grew = after > before ? (after - before) / 1024.0 / 1024 : 0;

            lblResult.Text = string.Format("完成：处理 {0} 个进程（失败 {1}），释放工作集 {2}，系统可用内存增加约 {3} MB",
                touched, failed, Human((ulong)freed), grew.ToString("F0"));
            lblResult.ForeColor = touched > 0 ? Theme.Good : Theme.Warn;
            WriteNote();

            busy = false;
            btnClean.Enabled = true;
            btnDeep.Enabled = true;
            btnRefresh.Enabled = true;
            RefreshList();
            UpdateMemStatus();
        }

        private void WriteNote()
        {
            // 说明行：让用户知道清理的边界
        }

        private static ulong AvailPhys()
        {
            var m = new MEMORYSTATUSEX();
            m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref m);
            return m.ullAvailPhys;
        }

    public void Relayout() { LayoutChildren(); }
    }
}
