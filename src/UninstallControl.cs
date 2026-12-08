using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.VisualBasic.FileIO;
using System.Text;

namespace DnsKeeper
{
    /// <summary>
    /// 软件清理模块：已装软件列表 / 调用官方卸载器 / 残留与无效注册表条目扫描。
    /// 纪律：删除注册表前逐项 reg.exe export 备份；文件夹与快捷方式进回收站；一切需用户勾选确认。
    /// </summary>
    public class UninstallControl : UserControl, IToolboxModule
    {
        private Panel topBar, toolbar;
        private Label lblTitle, lblQueue;
        private Button btnRefresh, btnUninstall, btnResidual, btnInvalid, btnClean;
        private DataGridView gridApps;
        private DataGridView listQueue;
        private DarkScrollBar scrollApps, scrollQueue;
        private bool busy = false;

        private List<AppEntry> apps = new List<AppEntry>();

        private class AppEntry
        {
            public string DisplayName = "";
            public string Publisher = "";
            public string Version = "";
            public double SizeMb = 0;
            public string InstallLoc = "";
            public string UninstallString = "";
            public string RegPath = "";
            public string HiveKey = "HKLM";   // HKLM / HKCU
        }

        public UninstallControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(700, 400);
            LayoutChildren();
            LoadApps();
        }

        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label("软件清理", Theme.Title, Theme.Text, 24, 12);
            topBar.Controls.Add(lblTitle);

            toolbar = new Panel();
            toolbar.BackColor = Theme.Bg;
            Controls.Add(toolbar);

            btnRefresh = Theme.Button("刷新列表", 16, 10, 96, false, false);
            btnUninstall = Theme.Button("卸载选中", 120, 10, 96, true, false);
            btnResidual = Theme.Button("扫残留", 224, 10, 96, false, false);
            btnInvalid = Theme.Button("扫无效条目", 328, 10, 104, false, false);
            btnClean = Theme.Button("清除勾选", 444, 10, 96, false, true);
            toolbar.Controls.AddRange(new Control[] { btnRefresh, btnUninstall, btnResidual, btnInvalid, btnClean });

            lblQueue = Theme.Label("清理队列为空。先扫残留或扫无效条目，勾选后点「清除勾选」。", Theme.Small, Theme.Sub, 16, 56);
            toolbar.Controls.Add(lblQueue);

            gridApps = MakeGrid();
            Controls.Add(gridApps);
            scrollApps = new DarkScrollBar(gridApps);
            Controls.Add(scrollApps);
            Theme.Darken(gridApps);

            listQueue = MakeQueueGrid();
            Controls.Add(listQueue);
            scrollQueue = new DarkScrollBar(listQueue);
            Controls.Add(scrollQueue);

            btnRefresh.Click += delegate { LoadApps(); };
            btnUninstall.Click += delegate { UninstallSelected(); };
            btnResidual.Click += delegate { ScanResidual(); };
            btnInvalid.Click += delegate { ScanInvalid(); };
            btnClean.Click += delegate { CleanChecked(); };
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

            foreach (var def in new object[][]
            {
                new object[]{ "Name", "名称", 220 }, new object[]{ "Publisher", "发布者", 120 },
                new object[]{ "Size", "大小", 80 }, new object[]{ "Loc", "安装位置", 200 }
            })
            {
                var c = new DataGridViewTextBoxColumn();
                c.Name = (string)def[0];
                c.HeaderText = (string)def[1];
                c.FillWeight = (int)def[2];
                g.Columns.Add(c);
            }
            return g;
        }

        /// <summary>清理队列表格：带勾选列，全部走深色主题（ListView 的表头无法着色，会露白）。</summary>
        private DataGridView MakeQueueGrid()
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
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.MultiSelect = false;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.Font = Theme.Body;
            g.GridColor = Theme.Line;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.ColumnHeadersHeight = 34;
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
            g.RowTemplate.Height = 30;

            var chk = new DataGridViewCheckBoxColumn();
            chk.Name = "Sel";
            chk.HeaderText = "选择";
            chk.FillWeight = 45;
            chk.ReadOnly = false;
            chk.CellTemplate.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            g.Columns.Add(chk);

            foreach (var def in new object[][]
            {
                new object[]{ "Kind", "类型", 80 }, new object[]{ "Obj", "对象", 380 }, new object[]{ "Note", "说明", 200 }
            })
            {
                var c = new DataGridViewTextBoxColumn();
                c.Name = (string)def[0];
                c.HeaderText = (string)def[1];
                c.FillWeight = (int)def[2];
                c.ReadOnly = true;
                g.Columns.Add(c);
            }
            return g;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null && toolbar != null && gridApps != null) LayoutChildren();
        }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 60);
            toolbar.SetBounds(0, 60, w, 88);
            int avail = h - 148;
            if (avail < 180) avail = 180;
            // 队列为空时只留表头高度，把空间全给上面；扫出条目后自动展开到 40%
            bool queueEmpty = listQueue.Rows.Count == 0;
            int queueH = queueEmpty ? 40 : avail * 2 / 5;
            int gridH = avail - queueH;
            if (gridH < 100) gridH = 100;
            if (queueH < 40) queueH = 40;
            gridApps.SetBounds(0, 148, w - 12, gridH);
            listQueue.SetBounds(0, 148 + gridH, w - 12, queueH);
        }

        // ================= 已装软件 =================
        private void LoadApps()
        {
            if (busy) return;
            busy = true;
            apps.Clear();
            gridApps.Rows.Clear();

            Collect(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            Collect(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall");
            Collect(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");

            apps.Sort((x, y) => string.Compare(x.DisplayName, y.DisplayName, StringComparison.CurrentCulture));

            foreach (var a in apps)
            {
                int i = gridApps.Rows.Add();
                var row = gridApps.Rows[i];
                row.Tag = a;
                row.Cells["Name"].Value = a.DisplayName;
                row.Cells["Publisher"].Value = a.Publisher;
                row.Cells["Size"].Value = a.SizeMb > 0 ? a.SizeMb.ToString("F0") + " MB" : "—";
                row.Cells["Loc"].Value = a.InstallLoc;
            }
            busy = false;
        }

        private void Collect(RegistryKey hive, string sub)
        {
            try
            {
                using (var key = hive.OpenSubKey(sub))
                {
                    if (key == null) return;
                    foreach (var name in key.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = key.OpenSubKey(name))
                            {
                                if (k == null) continue;
                                var dn = k.GetValue("DisplayName") as string;
                                if (string.IsNullOrEmpty(dn)) continue;
                                var sc = k.GetValue("SystemComponent");
                                if (sc is int && (int)sc == 1) continue;
                                if (name.IndexOf("KB", StringComparison.Ordinal) == 0 && name.Length > 4) continue; // 系统补丁

                                var a = new AppEntry();
                                a.DisplayName = dn;
                                a.Publisher = (k.GetValue("Publisher") as string) ?? "";
                                a.Version = (k.GetValue("DisplayVersion") as string) ?? "";
                                a.InstallLoc = (k.GetValue("InstallLocation") as string) ?? "";
                                a.UninstallString = (k.GetValue("UninstallString") as string) ?? "";
                                a.RegPath = sub + "\\" + name;
                                a.HiveKey = hive == Registry.LocalMachine ? "HKLM" : "HKCU";
                                object size = k.GetValue("EstimatedSize");
                                if (size is int) a.SizeMb = (int)size / 1024.0;
                                if (!apps.Any(x => x.RegPath == a.RegPath)) apps.Add(a);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        // ================= 卸载 =================
        private AppEntry SelectedApp()
        {
            if (gridApps.SelectedCells.Count == 0) return null;
            return gridApps.SelectedCells[0].OwningRow.Tag as AppEntry;
        }

        private void UninstallSelected()
        {
            var a = SelectedApp();
            if (a == null) return;
            if (string.IsNullOrEmpty(a.UninstallString))
            {
                MessageBox.Show("该条目没有卸载命令（可能是残留条目），请直接用「扫无效条目」处理。",
                    "无法卸载", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(string.Format(
                "将启动 {0} 的官方卸载程序：\n\n{1}\n\n请在弹出的卸载向导里完成卸载；\n完成后回到本工具点「扫残留」清尾巴。继续？",
                a.DisplayName, a.UninstallString),
                "确认卸载", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

            try
            {
                var psi = ParseUninstallString(a.UninstallString);
                Process p = Process.Start(psi);
                if (p != null)
                {
                    // 保存卸载前快照，退出后自动扫描残留
                    var name = a.DisplayName;
                    var saved = a;
                    p.EnableRaisingEvents = true;
                    p.Exited += delegate
                    {
                        // 卸载器常拉子进程收尾，父进程先退：轮询等注册表条目真正消失（最多约 20 秒）
                        System.Threading.Timer poll = null;
                        int[] polls = { 0 };
                        poll = new System.Threading.Timer(delegate
                        {
                            bool gone = false;
                            try
                            {
                                var hive = saved.HiveKey == "HKCU"
                                    ? Microsoft.Win32.Registry.CurrentUser
                                    : Microsoft.Win32.Registry.LocalMachine;
                                gone = hive.OpenSubKey(saved.RegPath) == null;
                            }
                            catch { gone = true; }
                            polls[0]++;
                            if (gone || polls[0] >= 14)
                            {
                                try { if (poll != null) poll.Dispose(); } catch { }
                                try
                                {
                                    BeginInvoke((MethodInvoker)delegate
                                    {
                                        LoadApps();
                                        lblQueue.Text = "卸载完成，正在自动扫描 " + name + " 的残留…";
                                        lblQueue.ForeColor = Theme.Sub;
                                        ScanResidualCore(saved);
                                    });
                                }
                                catch { }
                            }
                        }, null, 1500, 1500);
                    };
                    MessageBox.Show("卸载程序已启动。\n\n它跑完后会自动刷新列表并扫描残留，结果直接列在下方队列，无需手动操作。",
                        "已启动卸载", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else MessageBox.Show("启动卸载程序失败。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>拆 UninstallString：带引号的整体执行，带参数的分开传。</summary>
        private static ProcessStartInfo ParseUninstallString(string us)
        {
            var s = us.Trim();
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                if (end > 0)
                {
                    var file = s.Substring(1, end - 1);
                    var rest = s.Substring(end + 1).Trim();
                    var psi = new ProcessStartInfo(file, rest);
                    psi.UseShellExecute = true;
                    return psi;
                }
            }
            var psi2 = new ProcessStartInfo(s);
            psi2.UseShellExecute = true;
            return psi2;
        }

        // ================= 扫描 =================
        private void ScanInvalid()
        {
            if (busy) return;
            busy = true;
            listQueue.Rows.Clear();
            int found = 0;
            foreach (var a in apps)
            {
                if (string.IsNullOrEmpty(a.UninstallString)) continue;
                var exe = ExtractExePath(a.UninstallString);
                // 严格判定：卸载器不存在 且（无安装目录或目录也不存在）才算孤儿。
                // 只看一条会误伤：很多在用软件（微信/WeGame）的卸载字符串指向旧版本路径。
                bool exeMissing = !string.IsNullOrEmpty(exe) && !File.Exists(exe);
                bool locGone = string.IsNullOrEmpty(a.InstallLoc) || !Directory.Exists(a.InstallLoc);
                if (exeMissing && locGone)
                {
                    AddQueue("注册表条目", a.HiveKey + "\\" + a.RegPath,
                        "卸载程序与安装目录均不存在：" + a.DisplayName);
                    found++;
                }
            }
            Done(found, "无效条目");
            busy = false;
        }

        private enum LiveState { Installed, NotFound }

        /// <summary>实时查文件系统判定软件是否仍安装（不依赖列表快照）。</summary>
        private static LiveState FindLiveState(AppEntry a)
        {
            try
            {
                var uexe = string.IsNullOrEmpty(a.UninstallString) ? "" : ExtractExePath(a.UninstallString);
                bool uexeExists = uexe.Length > 0 && File.Exists(uexe);
                // 安装目录若存在但已被掏空（无 exe），视为已卸载（卸载器常留壳目录）
                bool dirAlive = false;
                if (!string.IsNullOrEmpty(a.InstallLoc) && Directory.Exists(a.InstallLoc))
                {
                    dirAlive = Directory.GetFiles(a.InstallLoc, "*.exe", System.IO.SearchOption.AllDirectories).Length > 0;
                }
                if (uexeExists || dirAlive) return LiveState.Installed;
                return LiveState.NotFound;
            }
            catch { return LiveState.NotFound; }
        }

        private static string ExtractExePath(string us)
        {
            var s = us.Trim();
            if (s.StartsWith("\""))
            {
                int end = s.IndexOf('"', 1);
                if (end > 0) return s.Substring(1, end - 1);
            }
            int sp = s.IndexOf(' ');
            return sp > 0 ? s.Substring(0, sp) : s;
        }

        private void ScanResidual()
        {
            var a = SelectedApp();
            if (a == null)
            {
                MessageBox.Show("先在列表里点选一个软件，再扫它的残留。", "未选择", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            ScanResidualCore(a);
        }

        /// <summary>
        /// 残留扫描核心：直接接收条目快照，不依赖列表选中。
        /// 卸载后条目已从注册表消失时，自动扫描仍能拿卸载前的快照继续。
        /// </summary>
        private void ScanResidualCore(AppEntry a)
        {
            // 实时判安装状态：不用列表快照，重新查文件系统。
            // 卸载刚完成时（注册表条目已删、目录已空）这里自然放行。
            var live = FindLiveState(a);
            if (live == LiveState.Installed)
            {
                var choice = MessageBox.Show(
                    a.DisplayName + " 看起来仍处于安装状态（卸载程序与安装目录都还在）。\n\n" +
                    "· 若你还没卸载：先点「卸载选中」\n" +
                    "· 若你已手动删除过文件：选「是」仍然扫描\n\n" +
                    "选「否」重新检测，或「取消」退出。",
                    "该软件仍在安装状态",
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                if (choice == DialogResult.Cancel) return;
                if (choice == DialogResult.No)
                {
                    // 重新检测：再查一次文件系统（不依赖列表选中）
                    live = FindLiveState(a);
                    if (live == LiveState.Installed)
                    {
                        MessageBox.Show("重新检测后它仍在安装状态，已中止扫描。", "仍在安装状态",
                            MessageBoxButtons.OK, MessageBoxIcon.Stop);
                        return;
                    }
                }
                // Yes：用户确认文件已手动删过，继续扫
            }

            if (busy) return;
            busy = true;
            listQueue.Rows.Clear();
            int found = 0;
            var tokens = SplitTokens(a.DisplayName);

            // 1) 常见目录残留
            foreach (var root in ResidualRoots())
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var dir in Directory.GetDirectories(root))
                    {
                        var name = Path.GetFileName(dir);
                        if (tokens.Count > 0 && tokens.Any(t => name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            AddQueue("文件夹", dir, "按名称匹配的残留目录");
                            found++;
                        }
                    }
                }
                catch { }
            }

            // 2) 开始菜单快捷方式
            foreach (var smRoot in StartMenuRoots())
            {
                try
                {
                    if (!Directory.Exists(smRoot)) continue;
                    foreach (var f in Directory.GetFiles(smRoot, "*.lnk", System.IO.SearchOption.AllDirectories))
                    {
                        var baseName = Path.GetFileNameWithoutExtension(f);
                        if (tokens.Count > 0 && tokens.Any(t => baseName.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            AddQueue("快捷方式", f, "指向已卸载程序的快捷方式");
                            found++;
                        }
                    }
                }
                catch { }
            }

            // 3) 卸载键本身若指向不存在的程序，也算残留
            if (!string.IsNullOrEmpty(a.UninstallString))
            {
                var exe = ExtractExePath(a.UninstallString);
                if (!string.IsNullOrEmpty(exe) && !File.Exists(exe))
                {
                    AddQueue("注册表条目", a.HiveKey + "\\" + a.RegPath,
                        "卸载键指向不存在的文件");
                    found++;
                }
            }

            Done(found, "残留");
            busy = false;
        }

        private static List<string> SplitTokens(string name)
        {
            var stop = new HashSet<string> { "setup", "update", "install", "x64", "x86", "version", "助手", "工具" };
            var parts = name.Split(new[] { ' ', '（', '）', '(', ')', '-', '_', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var toks = parts.Where(p => p.Length >= 2 && !stop.Contains(p.ToLower())).Distinct().ToList();
            if (toks.Count == 0 && name.Trim().Length >= 2) toks.Add(name.Trim());
            return toks;
        }

        private static IEnumerable<string> ResidualRoots()
        {
            yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            yield return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }

        private static IEnumerable<string> StartMenuRoots()
        {
            yield return Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Microsoft\Windows\Start Menu\Programs");
        }

        private void AddQueue(string kind, string path, string detail)
        {
            int i = listQueue.Rows.Add();
            var row = listQueue.Rows[i];
            row.Cells["Sel"].Value = true;
            row.Cells["Kind"].Value = kind;
            row.Cells["Obj"].Value = path;
            row.Cells["Note"].Value = detail;
        }

        private void Done(int found, string what)
        {
            lblQueue.Text = found == 0
                ? "没有发现" + what + "。"
                : string.Format("发现 {0} 项{1}，已全部勾选。确认无误后点「清除勾选」；不想要的取消勾选。", found, what);
            lblQueue.ForeColor = found == 0 ? Theme.Sub : Theme.Warn;
            LayoutChildren();   // 队列有/无条目时高度不同，扫完立即重排
        }

        // ================= 清除 =================
        private void CleanChecked()
        {
            var items = new List<DataGridViewRow>();
            foreach (DataGridViewRow row in listQueue.Rows)
            {
                if (row.IsNewRow) continue;
                object v = row.Cells["Sel"].Value;
                if (v is bool && (bool)v) items.Add(row);
            }
            if (items.Count == 0)
            {
                MessageBox.Show("清理队列为空或没有勾选项。", "无可清理", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("即将清除以下 " + items.Count + " 项：");
            foreach (var it in items)
                sb.AppendLine("  · [" + it.Cells["Kind"].Value + "] " + it.Cells["Obj"].Value);
            sb.AppendLine();
            sb.AppendLine("文件夹与快捷方式 → 回收站（可还原）");
            sb.AppendLine("注册表条目 → 先导出 .reg 备份再删除");
            if (MessageBox.Show(sb.ToString(), "确认清除", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                return;

            int ok = 0, fail = 0;
            foreach (var it in items)
            {
                try
                {
                    string kind = Convert.ToString(it.Cells["Kind"].Value);
                    string path = Convert.ToString(it.Cells["Obj"].Value);
                    if (kind == "注册表条目") ok += DeleteRegKey(path) ? 1 : 0;
                    else
                    {
                        if (Directory.Exists(path))
                            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                        else if (File.Exists(path))
                            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                        ok++;
                    }
                }
                catch (Exception ex)
                {
                    fail++;
                    it.DefaultCellStyle.ForeColor = Theme.Bad;
                    it.Cells["Note"].Value = "失败：" + ex.Message;
                }
            }

            MessageBox.Show(string.Format("完成：成功 {0}，失败 {1}。备份在 {2}\\backup\\reg-*", ok, fail, AppPaths.Root),
                "清除完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            LoadApps();
        }

        /// <summary>删除注册表键。先用 reg.exe export 备份到 backup 目录。</summary>
        private static bool DeleteRegKey(string fullPath)
        {
            // fullPath 形如 HKLM\SOFTWARE\...\Uninstall\xxx 或 HKCU\...
            var hiveStr = fullPath.StartsWith("HKCU", StringComparison.OrdinalIgnoreCase) ? "HKCU" : "HKLM";
            var sub = fullPath.Substring(fullPath.IndexOf('\\') + 1);
            var backup = Path.Combine(AppPaths.BackupDir,
                string.Format("reg-{0}-{1}.reg", hiveStr, DateTime.Now.ToString("yyyyMMdd-HHmmssfff")));
            int rc = AdapterService.Run("reg.exe", string.Format("export \"{0}\" \"{1}\" /y", fullPath, backup), 15000);
            if (rc != 0) return false; // 备份失败就不删

            if (hiveStr == "HKCU") Registry.CurrentUser.DeleteSubKeyTree(sub, false);
            else Registry.LocalMachine.DeleteSubKeyTree(sub, false);
            return true;
        }

    public void Relayout() { LayoutChildren(); }
    }
}
