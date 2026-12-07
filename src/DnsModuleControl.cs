using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.VisualBasic;

namespace DnsKeeper
{
    /// <summary>
    /// DNS 模块。工具箱里的一个功能页，只负责 DNS 测速与切换。
    /// 依赖：DnsPool（清单）、DnsProbe（测速）、AdapterService（写系统）。
    /// </summary>
    public class DnsModuleControl : UserControl, IToolboxModule
    {
        private Panel topBar, toolbar, bottom, progTrack, progFill;
        private Label lblStatus, lblAdmin, lblAdapter;
        private ComboBox cmbAdapter;
        private Button btnScan, btnTestSel, btnApply, btnRestore, btnFlush, btnAdd, btnExport, btnHelp;
        private CheckBox chkDoh;
        private DataGridView grid;
        private RichTextBox logBox;
        private DarkScrollBar scrollBar;

        private List<DnsEntry> pool = new List<DnsEntry>();
        private List<AdapterInfo> adapters = new List<AdapterInfo>();
        private Dictionary<string, DnsResult> results = new Dictionary<string, DnsResult>();
        private bool busy = false;

        public DnsModuleControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(820, 420);
            LayoutChildren();
            LoadPool();
            RefreshAdapters();
            UpdateHeader();
            WriteLog("就绪。建议先点「测速全部」，再点「应用最快」。", Theme.Sub);
            WriteLog("数据目录：" + AppPaths.Root, Theme.Sub);
            WriteLog("切换前会自动备份，点「恢复原 DNS」可随时还原。", Theme.Sub);
            if (AdapterService.IsAdmin())
                WriteLog("已获得管理员权限，可以切换 DNS。", Theme.Good);
            else
                WriteLog("当前不是管理员：可以测速，但无法切换 DNS。", Theme.Bad);
        }

        // ================= 布局 =================
        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblAdapter = Theme.Label("目标网卡", Theme.Small, Theme.Sub, 16, 22);
            topBar.Controls.Add(lblAdapter);

            cmbAdapter = new ComboBox();
            cmbAdapter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAdapter.FlatStyle = FlatStyle.Flat;
            cmbAdapter.BackColor = Theme.Panel2;
            cmbAdapter.ForeColor = Theme.Text;
            cmbAdapter.Font = Theme.Body;
            cmbAdapter.SetBounds(76, 16, 230, 26);
            cmbAdapter.SelectedIndexChanged += delegate { UpdateHeader(); };
            topBar.Controls.Add(cmbAdapter);

            lblStatus = new Label();
            lblStatus.Font = Theme.Small;
            lblStatus.ForeColor = Theme.Sub;
            lblStatus.AutoSize = false;
            lblStatus.BackColor = Color.Transparent;
            lblStatus.Text = "正在读取网卡…";
            topBar.Controls.Add(lblStatus);

            lblAdmin = new Label();
            lblAdmin.Font = Theme.Bold;
            lblAdmin.AutoSize = false;
            lblAdmin.TextAlign = ContentAlignment.MiddleRight;
            lblAdmin.BackColor = Color.Transparent;
            topBar.Controls.Add(lblAdmin);

            toolbar = new Panel();
            toolbar.BackColor = Theme.Bg;
            Controls.Add(toolbar);

            btnScan = Theme.Button("测速全部", 16, 8, 96, true, false);
            btnTestSel = Theme.Button("测速勾选", 126, 8, 96, false, false);
            btnApply = Theme.Button("应用最快", 236, 8, 96, true, false);
            btnRestore = Theme.Button("恢复原 DNS", 346, 8, 104, false, true);
            btnFlush = Theme.Button("清缓存", 340, 52, 78, false, false);
            btnAdd = Theme.Button("添加地址", 426, 52, 88, false, false);
            btnExport = Theme.Button("导出 CSV", 522, 52, 88, false, false);
            btnHelp = Theme.Button("模块说明", 618, 52, 78, false, false);
            toolbar.Controls.AddRange(new Control[] {
                btnScan, btnTestSel, btnApply, btnRestore, btnFlush, btnAdd, btnExport, btnHelp });

            chkDoh = new CheckBox();
            chkDoh.Text = "同时启用 DoH 加密（Win11 22H2+）";
            chkDoh.Font = Theme.Small;
            chkDoh.ForeColor = Theme.Sub;
            chkDoh.BackColor = Theme.Bg;
            chkDoh.AutoSize = true;
            chkDoh.SetBounds(16, 60, 300, 22);
            toolbar.Controls.Add(chkDoh);

            grid = new DataGridView();
            grid.BackgroundColor = Theme.Panel;
            grid.BorderStyle = BorderStyle.None;
            grid.ScrollBars = ScrollBars.None;
            grid.Tag = "nosb";
            grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = true;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.Font = Theme.Body;
            grid.GridColor = Theme.Line;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = 38;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Panel2;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Sub;
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.Bold;
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Panel2;
            grid.DefaultCellStyle.BackColor = Theme.Panel;
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(45, 78, 105);
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(20, 25, 36);
            grid.RowTemplate.Height = 34;
            Controls.Add(grid);
            scrollBar = new DarkScrollBar(grid);
            Controls.Add(scrollBar);
            Theme.Darken(grid);

            AddColumn("Use", "选用", 45, false, true);
            AddColumn("Name", "名称", 105, true, false);
            AddColumn("Addr", "DNS 地址", 125, true, false);
            AddColumn("Group", "分组", 60, true, false);
            AddColumn("Avg", "平均 ms", 68, true, false);
            AddColumn("Min", "最小 ms", 62, true, false);
            AddColumn("Jitter", "抖动 ms", 62, true, false);
            AddColumn("Succ", "成功率", 72, true, false);
            AddColumn("Hijack", "劫持检测", 80, true, false);
            AddColumn("Score", "评分", 58, true, false);
            AddColumn("Status", "状态", 65, true, false);

            bottom = new Panel();
            bottom.BackColor = Theme.Bg;
            Controls.Add(bottom);

            progTrack = new Panel();
            progTrack.BackColor = Color.FromArgb(62, 76, 100);
            bottom.Controls.Add(progTrack);

            progFill = new Panel();
            progFill.BackColor = Theme.Accent;
            progFill.SetBounds(0, 1, 0, 12);
            progTrack.Controls.Add(progFill);

            logBox = new RichTextBox();
            logBox.ReadOnly = true;
            logBox.ScrollBars = RichTextBoxScrollBars.Vertical;
            logBox.BorderStyle = BorderStyle.None;
            logBox.BackColor = Theme.Panel;
            logBox.ForeColor = Theme.Sub;
            logBox.Font = Theme.Mono;
            logBox.DetectUrls = false;
            bottom.Controls.Add(logBox);

            btnScan.Click += delegate { InvokeTest(false); };
            btnTestSel.Click += delegate { InvokeTest(true); };
            btnApply.Click += delegate { ApplyBest(); };
            btnRestore.Click += delegate { DoRestore(); };
            btnFlush.Click += delegate { DoFlush(); };
            btnAdd.Click += delegate { AddCustom(); };
            btnExport.Click += delegate { ExportCsv(); };
            btnHelp.Click += delegate { ShowHelp(); };
        }

        private void AddColumn(string name, string header, int weight, bool readOnly, bool isCheck)
        {
            DataGridViewColumn col;
            if (isCheck)
            {
                var c = new DataGridViewCheckBoxColumn();
                c.CellTemplate.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                col = c;
            }
            else
            {
                col = new DataGridViewTextBoxColumn();
            }
            col.Name = name;
            col.HeaderText = header;
            col.FillWeight = weight;
            col.ReadOnly = isCheck ? false : readOnly;
            grid.Columns.Add(col);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (topBar == null || toolbar == null || grid == null || bottom == null || progTrack == null) return;
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            topBar.SetBounds(0, 0, w, 64);
            toolbar.SetBounds(0, 64, w, 104);

            int gridH = h - 168 - 150;
            if (gridH < 80) gridH = 80;
            grid.SetBounds(0, 168, w - 12, gridH);

            bottom.SetBounds(0, h - 150, w, 150);

            lblStatus.SetBounds(320, 18, Math.Max(120, w - 560), 30);
            lblAdmin.SetBounds(Math.Max(0, w - 240), 16, 224, 26);

            progTrack.SetBounds(0, 6, w, 14);
            logBox.SetBounds(0, 26, w, 124);
        }

        // ================= 数据 =================
        private void LoadPool()
        {
            pool = DnsPool.All();
            grid.Rows.Clear();
            foreach (var e in pool) AddRow(e);
            if (grid.Rows.Count > 0)
            {
                grid.ClearSelection();
                grid.FirstDisplayedScrollingRowIndex = 0;
            }
        }

        private void AddRow(DnsEntry e)
        {
            int i = grid.Rows.Add();
            var row = grid.Rows[i];
            row.Tag = e;
            row.Cells["Use"].Value = e.Enabled;
            row.Cells["Name"].Value = e.Name;
            row.Cells["Addr"].Value = e.Address;
            row.Cells["Group"].Value = e.Group;
            row.Cells["Avg"].Value = "—";
            row.Cells["Min"].Value = "—";
            row.Cells["Jitter"].Value = "—";
            row.Cells["Succ"].Value = "—";
            row.Cells["Hijack"].Value = "—";
            row.Cells["Score"].Value = "—";
            row.Cells["Status"].Value = "未测";
            if (e.Group == "IPv6") row.DefaultCellStyle.ForeColor = Theme.Sub;
        }

        private void RefreshAdapters()
        {
            int sel = cmbAdapter.SelectedIndex;
            adapters = AdapterService.List();
            cmbAdapter.Items.Clear();
            foreach (var a in adapters) cmbAdapter.Items.Add(a.Display);
            if (cmbAdapter.Items.Count > 0)
                cmbAdapter.SelectedIndex = (sel >= 0 && sel < cmbAdapter.Items.Count) ? sel : 0;
        }

        private AdapterInfo SelectedAdapter()
        {
            int i = cmbAdapter.SelectedIndex;
            if (i < 0 || i >= adapters.Count) return null;
            return adapters[i];
        }

        private void UpdateHeader()
        {
            var a = SelectedAdapter();
            if (a != null)
            {
                lblStatus.Text = string.Format("当前：{0}  ·  IPv4 {1}  ·  网关 {2}  ·  DNS {3}  ·  {4}",
                    a.Alias,
                    string.IsNullOrEmpty(a.Ipv4) ? "无" : a.Ipv4,
                    string.IsNullOrEmpty(a.Gateway) ? "无" : a.Gateway,
                    string.IsNullOrEmpty(a.DnsText) ? "未配置" : a.DnsText,
                    a.Dhcp ? "自动 DHCP" : "手动");
            }
            else lblStatus.Text = "未检测到已连接的网络适配器";

            if (AdapterService.IsAdmin())
            {
                lblAdmin.Text = "● 管理员模式";
                lblAdmin.ForeColor = Theme.Good;
            }
            else
            {
                lblAdmin.Text = "● 普通权限";
                lblAdmin.ForeColor = Theme.Bad;
            }
        }

        // ================= 日志与进度 =================
        private void WriteLog(string text, Color color)
        {
            logBox.SelectionStart = logBox.TextLength;
            logBox.SelectionLength = 0;
            logBox.SelectionColor = color;
            logBox.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + "\r\n");
            logBox.SelectionStart = logBox.TextLength;
            logBox.ScrollToCaret();
            Application.DoEvents();
        }

        private void SetProgress(int done, int total)
        {
            if (total <= 0) total = 1;
            double ratio = Math.Min(1.0, (double)done / total);
            progFill.Width = (int)(progTrack.Width * ratio);
            Application.DoEvents();
        }

        // ================= 测速 =================
        private void InvokeTest(bool onlyChecked)
        {
            if (busy) { WriteLog("正在测速中，请稍候…", Theme.Warn); return; }
            busy = true;
            btnScan.Enabled = false;
            btnTestSel.Enabled = false;
            btnApply.Enabled = false;
            results.Clear();

            var targets = new List<DataGridViewRow>();
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.IsNewRow) continue;
                if (onlyChecked && !IsChecked(row)) continue;
                targets.Add(row);
            }

            int done = 0;
            SetProgress(0, targets.Count);
            WriteLog("开始测速，超时阈值 800ms，每个服务器 3 次真实解析 + 1 次劫持探测…", Theme.Sub);

            try
            {
                foreach (var row in targets)
                {
                    var entry = row.Tag as DnsEntry;
                    if (entry == null) continue;
                    row.Cells["Status"].Value = "测试中…";
                    row.Cells["Status"].Style.ForeColor = Theme.Accent;
                    Application.DoEvents();

                    var r = DnsProbe.Measure(entry, 800);
                    results[entry.Address] = r;
                    FillResult(row, r);

                    done++;
                    SetProgress(done, targets.Count);
                    WriteLog(string.Format("  {0,-18} 平均 {1,6} ms · 抖动 {2,5} ms · 成功率 {3,4} · {4} · 评分 {5}",
                        entry.Address, r.Avg, r.Jitter, r.Success.ToString("P0"), r.Hijack, r.Score), Theme.Sub);
                }

                var top = results.Values
                    .Where(x => x.Score > 0 && x.Avg < 9999)
                    .OrderByDescending(x => x.Score).ThenBy(x => x.Avg)
                    .Take(3).ToList();
                if (top.Count > 0)
                {
                    var parts = top.Select(x => string.Format("{0}（{1}分/{2}ms）", x.Server, x.Score, x.Avg));
                    WriteLog("最快前三：" + string.Join("  >  ", parts.ToArray()), Theme.Good);
                }
                WriteLog("测速完成。可勾选「选用」后点「应用最快」，或直接点「应用最快」自动选取评分最高的一项。", Theme.Good);
            }
            catch (Exception ex)
            {
                WriteLog("测速出错：" + ex.Message, Theme.Bad);
            }
            finally
            {
                busy = false;
                btnScan.Enabled = true;
                btnTestSel.Enabled = true;
                btnApply.Enabled = true;
                SetProgress(0, 1);
            }
        }

        private bool IsChecked(DataGridViewRow row)
        {
            object v = row.Cells["Use"].Value;
            return v != null && v is bool && (bool)v;
        }

        private void FillResult(DataGridViewRow row, DnsResult r)
        {
            bool dead = r.Avg >= 9999;
            row.Cells["Avg"].Value = dead ? "超时" : (object)r.Avg;
            row.Cells["Min"].Value = dead ? "—" : (object)r.Min;
            row.Cells["Jitter"].Value = dead ? "—" : (object)r.Jitter;
            row.Cells["Succ"].Value = dead ? "0%" : r.Success.ToString("P0");
            row.Cells["Hijack"].Value = r.Hijack;
            row.Cells["Score"].Value = dead ? 0 : r.Score;
            row.Cells["Status"].Value = r.Status;

            if (r.Status == "不可用")
            {
                row.DefaultCellStyle.ForeColor = Theme.Bad;
                row.Cells["Status"].Style.ForeColor = Theme.Bad;
            }
            else if (r.Status == "不稳定" || r.Hijack == "疑似劫持")
            {
                row.DefaultCellStyle.ForeColor = Theme.Warn;
            }
            else
            {
                row.DefaultCellStyle.ForeColor = Theme.Text;
                row.Cells["Score"].Style.ForeColor = Theme.Good;
                row.Cells["Hijack"].Style.ForeColor = Theme.Good;
            }
        }

        // ================= 应用 / 恢复 =================
        private void ApplyBest()
        {
            var a = SelectedAdapter();
            if (a == null) { WriteLog("没有可用的网卡", Theme.Bad); return; }
            if (!AdapterService.IsAdmin())
            {
                MessageBox.Show("切换系统 DNS 需要管理员权限。\n请关闭程序，右键「灵岳工具箱」→ 以管理员身份运行。",
                    "需要管理员权限", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var cands = new List<DnsResult>();
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.IsNewRow) continue;
                var e = row.Tag as DnsEntry;
                if (e == null) continue;
                if (!IsChecked(row)) continue;
                DnsResult r;
                if (!results.TryGetValue(e.Address, out r)) continue;
                if (r.Status == "不可用") continue;
                cands.Add(r);
            }

            if (cands.Count == 0)
            {
                var ans = MessageBox.Show(
                    "没有可用的测速结果。\n\n建议先点「测速全部」，再应用。\n\n是否改为手动输入一个 DNS 地址？",
                    "没有测速结果", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (ans != DialogResult.Yes) return;

                string input = Interaction.InputBox("输入一个 DNS 地址（例如 223.5.5.5）", "手动切换 DNS", "223.5.5.5");
                if (string.IsNullOrEmpty(input)) return;
                input = input.Trim();
                var manual = new DnsResult();
                manual.Server = input;
                manual.Name = "手动";
                manual.Status = "可用";
                cands.Add(manual);
            }

            var sorted = cands.OrderByDescending(x => x.Score).ThenBy(x => x.Avg).ToList();
            var primary = sorted[0];
            DnsResult secondary = sorted.Count > 1 ? sorted[1] : null;

            var list = new List<string>();
            list.Add(primary.Server);
            if (secondary != null) list.Add(secondary.Server);

            string msg = string.Format(
                "将把 {0} 的 DNS 设置为：\n\n主：{1}\n备：{2}\n\n当前：{3}\n\n切换前会自动备份当前设置。",
                a.Alias, primary.Server,
                secondary == null ? "无" : secondary.Server,
                string.IsNullOrEmpty(a.DnsText) ? "未配置" : a.DnsText);

            if (MessageBox.Show(msg, "确认切换 DNS", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            try
            {
                string backup = AdapterService.SaveBackup(a);

                string tpl = "";
                var entry = pool.FirstOrDefault(x => x.Address == primary.Server);
                if (entry != null) tpl = entry.Doh;

                string info = AdapterService.Apply(a, list.ToArray(), chkDoh.Checked, tpl);
                WriteLog(info, Theme.Good);
                WriteLog("原配置已备份：" + backup, Theme.Sub);

                RefreshAdapters();
                UpdateHeader();
                MessageBox.Show(info + "\n\n可用「恢复原 DNS」一键还原。", "切换成功",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                WriteLog("切换失败：" + ex.Message, Theme.Bad);
                MessageBox.Show("切换失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void DoRestore()
        {
            var a = SelectedAdapter();
            if (a == null) return;
            if (!AdapterService.IsAdmin())
            {
                MessageBox.Show("恢复设置同样需要管理员权限。", "需要管理员权限", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show(string.Format("将把 {0} 的 DNS 恢复为上一次备份的状态。继续？", a.Alias),
                "恢复原 DNS", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            try
            {
                string info = AdapterService.Restore(a);
                WriteLog(info, Theme.Good);
                RefreshAdapters();
                UpdateHeader();
                MessageBox.Show(info, "已恢复", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                WriteLog("恢复失败：" + ex.Message, Theme.Bad);
                MessageBox.Show("恢复失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void DoFlush()
        {
            bool ok = AdapterService.FlushDns();
            WriteLog(ok ? "DNS 缓存已清空" : "清缓存失败", ok ? Theme.Good : Theme.Bad);
        }

        // ================= 自定义 / 导出 =================
        private void AddCustom()
        {
            string input = Interaction.InputBox(
                "输入 DNS 地址，多个用逗号分隔：\n例如 223.5.5.5, 119.29.29.29", "添加 DNS 地址", "");
            if (string.IsNullOrEmpty(input)) return;

            var existing = DnsPool.LoadCustom();
            int added = 0;
            foreach (var raw in input.Split(new[] { ',', ' ', '\t', '，' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string addr = raw.Trim();
                if (!IsValidAddress(addr))
                {
                    WriteLog("地址格式不对，已跳过：" + addr, Theme.Warn);
                    continue;
                }
                bool dup = pool.Any(x => x.Address == addr);
                if (dup) { WriteLog("已存在，跳过：" + addr, Theme.Warn); continue; }

                var e = new DnsEntry();
                e.Name = "自定义";
                e.Address = addr;
                e.Group = "自定义";
                e.Note = "手动添加";
                e.Doh = "";
                e.Enabled = true;
                pool.Add(e);
                AddRow(e);
                existing.Add(e);
                added++;
            }
            if (added > 0)
            {
                DnsPool.SaveCustom(existing);
                WriteLog("已添加并保存 " + added + " 个地址到自定义列表", Theme.Good);
            }
        }

        private static bool IsValidAddress(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.Contains(":")) return true;
            var parts = s.Split('.');
            if (parts.Length != 4) return false;
            foreach (var p in parts)
            {
                int v;
                if (!int.TryParse(p, out v) || v < 0 || v > 255) return false;
            }
            return true;
        }

        private void ExportCsv()
        {
            if (results.Count == 0) { WriteLog("还没有测速结果可导出", Theme.Warn); return; }

            var dlg = new SaveFileDialog();
            dlg.Filter = "CSV 文件 (*.csv)|*.csv";
            dlg.FileName = "dns-benchmark-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv";
            if (dlg.ShowDialog() != DialogResult.OK) return;

            var sb = new StringBuilder();
            sb.AppendLine("名称,地址,分组,平均ms,最小ms,抖动ms,成功率,劫持,评分,状态");
            foreach (var r in results.Values.OrderByDescending(x => x.Score))
            {
                sb.AppendFormat("{0},{1},{2},{3},{4},{5},{6},{7},{8},{9}\r\n",
                    r.Name, r.Server, "", r.Avg, r.Min, r.Jitter, r.Success, r.Hijack, r.Score, r.Status);
            }
            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
            WriteLog("已导出：" + dlg.FileName, Theme.Good);
        }

        private void ShowHelp()
        {
            string help =
                "DNS 管家（模块）\n\n" +
                "1. 测速：对每个公开 DNS 做 3 次真实域名解析 + 1 次不存在域名探测。\n" +
                "   「平均 ms」就是该 DNS 在你这条线路上的真实解析耗时。\n\n" +
                "2. 切换：点「应用最快」，自动取评分最高且已勾选的两个地址，\n" +
                "   分别设为主 DNS 和备用 DNS，并清空缓存。\n\n" +
                "3. 恢复：每次切换前自动备份，点「恢复原 DNS」还原；\n" +
                "   原先自动获取的会还原成自动获取。\n\n" +
                "4. 评分：延迟最多扣 60，抖动最多扣 20，失败按比例扣 40，\n" +
                "   疑似劫持再扣 20。所以「最快」不等于「评分最高」。\n\n" +
                "数据位置：" + AppPaths.Root;
            MessageBox.Show(help, "DNS 模块说明", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

    public void Relayout() { LayoutChildren(); }
    }
}
