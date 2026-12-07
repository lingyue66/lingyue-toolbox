using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 系统信息模块：CPU / 内存 / 显卡 / 磁盘 / 系统 / 开机时长。
    /// 全部只读 WMI + DriveInfo + GetTickCount64。
    /// </summary>
    public class SysInfoControl : UserControl, IToolboxModule
    {
        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        private Panel topBar;
        private Label lblTitle;
        private Button btnRefresh;
        private TableLayoutPanel table;

        public SysInfoControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;
            BuildUi();
            MinimumSize = new Size(700, 300);
            LayoutChildren();
            LoadInfo();
        }

        private void BuildUi()
        {
            topBar = new Panel();
            topBar.BackColor = Theme.Panel;
            Controls.Add(topBar);

            lblTitle = Theme.Label("本机配置", Theme.Title, Theme.Text, 24, 14);
            topBar.Controls.Add(lblTitle);

            btnRefresh = Theme.Button("刷新", 24, 52, 80, false, false);
            btnRefresh.Click += delegate { LoadInfo(); };
            topBar.Controls.Add(btnRefresh);

            table = new TableLayoutPanel();
            table.BackColor = Theme.Bg;
            table.ColumnCount = 2;
            table.RowCount = 1;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            table.Padding = new Padding(20, 10, 20, 10);
            Controls.Add(table);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (topBar != null && table != null) LayoutChildren();
        }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            topBar.SetBounds(0, 0, w, 90);
            table.SetBounds(0, 90, w, Math.Max(60, h - 90));
        }

        // ================= 取数 =================
        private void LoadInfo()
        {
            table.SuspendLayout();
            table.Controls.Clear();
            table.RowCount = 0;

            AddSection("系统");
            var os = First("SELECT Caption,Version,BuildNumber FROM Win32_OperatingSystem");
            if (os != null)
                AddRow("Windows", Safe(os, "Caption") + "（Build " + Safe(os, "BuildNumber") + "）");
            AddRow("开机时长", UpTimeText());
            AddRow("CPU", CpuText());
            AddRow("内存", MemText());
            AddRow("显卡", GpuText());

            AddSection("磁盘");
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    double total = d.TotalSize / 1024.0 / 1024 / 1024;
                    double free = d.AvailableFreeSpace / 1024.0 / 1024 / 1024;
                    if (total < 1) continue;
                    double pct = free / total * 100;
                    AddRow(d.Name.TrimEnd('\\') + " 盘",
                        string.Format("{0} 可用 / {1}（剩 {2:F0}%）",
                            HumanSize(free), HumanSize(total), pct));
                }
                catch { }
            }

            AddSection("网络");
            foreach (var a in AdapterService.List())
            {
                AddRow(a.Alias,
                    string.Format("{0} · 网关 {1} · DNS {2}",
                        string.IsNullOrEmpty(a.Ipv4) ? "无 IP" : a.Ipv4,
                        string.IsNullOrEmpty(a.Gateway) ? "无" : a.Gateway,
                        string.IsNullOrEmpty(a.DnsText) ? "未配置" : a.DnsText));
            }
            table.ResumeLayout();
        }

        private void AddSection(string name)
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
            line.Dock = DockStyle.Top;
            table.RowCount++;
            table.Controls.Add(line, 0, table.RowCount - 1);
            table.SetColumnSpan(line, 2);
        }

        private void AddRow(string name, string value)
        {
            var l = MakeLabel(name, Theme.Sub, Theme.Body);
            var v = MakeLabel(value, Theme.Text, Theme.Body);
            v.AutoSize = true;
            v.MaximumSize = new Size(Math.Max(200, table.Width - 190), 0);
            table.RowCount++;
            table.Controls.Add(l, 0, table.RowCount - 1);
            table.Controls.Add(v, 1, table.RowCount - 1);
        }

        private static Label MakeLabel(string text, Color color, Font font)
        {
            var l = new Label();
            l.Text = text;
            l.ForeColor = color;
            l.Font = font;
            l.AutoSize = true;
            l.BackColor = Color.Transparent;
            l.Margin = new Padding(0, 4, 8, 4);
            return l;
        }

        // ================= 各项文本 =================
        private static string UpTimeText()
        {
            try
            {
                var ts = TimeSpan.FromMilliseconds(GetTickCount64());
                if (ts.Days > 0) return string.Format("{0} 天 {1} 小时 {2} 分", ts.Days, ts.Hours, ts.Minutes);
                if (ts.Hours > 0) return string.Format("{0} 小时 {1} 分", ts.Hours, ts.Minutes);
                return string.Format("{0} 分钟", ts.Minutes);
            }
            catch { return "未知"; }
        }

        private static string CpuText()
        {
            var mos = Query("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed FROM Win32_Processor");
            if (mos == null) return "未知";
            var parts = new List<string>();
            foreach (ManagementObject mo in mos)
            {
                using (mo)
                {
                    string name = Safe(mo, "Name");
                    if (name == null) name = "";
                    name = name.Trim();
                    while (name.Contains("  ")) name = name.Replace("  ", " ");
                    string cores = Safe(mo, "NumberOfCores");
                    string logical = Safe(mo, "NumberOfLogicalProcessors");
                    string speed = Safe(mo, "MaxClockSpeed");
                    parts.Add(string.Format("{0}（{1} 核 {2} 线程，{3} MHz）",
                        name, cores, logical, speed));
                }
            }
            return parts.Count > 0 ? string.Join("；", parts.ToArray()) : "未知";
        }

        private static string MemText()
        {
            try
            {
                var mos = Query("SELECT TotalVisibleMemorySize,FreePhysicalMemory FROM Win32_OperatingSystem");
                foreach (ManagementObject mo in mos)
                {
                    using (mo)
                    {
                        double total = Convert.ToDouble(Safe(mo, "TotalVisibleMemorySize")) / 1024 / 1024;
                        double free = Convert.ToDouble(Safe(mo, "FreePhysicalMemory")) / 1024 / 1024;
                        double usedPct = (1 - free / total) * 100;
                        return string.Format("共 {0}，已用 {1:F0}%（剩 {2}）",
                            HumanSize(total), usedPct, HumanSize(free));
                    }
                }
            }
            catch { }
            return "未知";
        }

        private static string GpuText()
        {
            var mos = Query("SELECT Name,AdapterRAM FROM Win32_VideoController");
            if (mos == null) return "未知";
            // WMI 的 AdapterRAM 是 uint32，≥4GB 的显卡会溢出，改从注册表 QWORD 读
            var regRam = GpuRamFromRegistry();
            var parts = new List<string>();
            foreach (ManagementObject mo in mos)
            {
                using (mo)
                {
                    string name = Safe(mo, "Name");
                    if (string.IsNullOrEmpty(name)) continue;
                    parts.Add(name + VramText(name, mo, regRam));
                }
            }
            return parts.Count > 0 ? string.Join("；", parts.ToArray()) : "未知";
        }

        private static string VramText(string name, ManagementObject mo, Dictionary<string, ulong> regRam)
        {
            ulong v;
            if (regRam.TryGetValue(name, out v) && v > 0)
                return string.Format("（显存 {0}）", HumanBytes(v));
            object ram = mo["AdapterRAM"];
            if (ram is uint)
            {
                uint u = (uint)ram;
                if (u > 0 && u < 4000000000u)
                    return string.Format("（显存 {0}）", HumanBytes(u));
            }
            return "（显存 ≥4GB，数值不可读）";
        }

        /// <summary>从注册表显示类键里按 DriverDesc 取显存（REG_QWORD，不溢出）。</summary>
        private static Dictionary<string, ulong> GpuRamFromRegistry()
        {
            var map = new Dictionary<string, ulong>();
            try
            {
                using (var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (root == null) return map;
                    foreach (var sub in root.GetSubKeyNames())
                    {
                        if (sub == "Properties" || !sub.StartsWith("0")) continue;
                        using (var k = root.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            var desc = k.GetValue("DriverDesc") as string;
                            if (string.IsNullOrEmpty(desc)) continue;
                            var raw = k.GetValue("HardwareInformation.qwMemorySize");
                            if (raw == null) continue;
                            ulong v;
                            if (raw is long) v = (ulong)(long)raw;
                            else if (raw is int) v = (ulong)(int)raw;
                            else if (raw is uint) v = (uint)raw;
                            else continue;
                            if (v > 0 && !map.ContainsKey(desc)) map[desc] = v;
                        }
                    }
                }
            }
            catch { }
            return map;
        }

        private static string HumanBytes(ulong bytes)
        {
            double gb = bytes / 1024.0 / 1024 / 1024;
            if (gb >= 1) return string.Format("{0:F0} GB", gb);
            return string.Format("{0:F0} MB", bytes / 1024.0 / 1024);
        }

        private static string HumanSize(double gb)
        {
            if (gb >= 1) return string.Format("{0:F0} GB", gb);
            return string.Format("{0:F0} MB", gb * 1024);
        }

        // ================= WMI 辅助（只读、容错） =================
        private static ManagementObject First(string wql)
        {
            var list = Query(wql);
            if (list == null) return null;
            foreach (ManagementObject mo in list)
            {
                return mo;
            }
            return null;
        }

        private static ManagementObjectCollection Query(string wql)
        {
            try
            {
                var searcher = new ManagementObjectSearcher(wql);
                return searcher.Get();
            }
            catch
            {
                return null;
            }
        }

        private static string Safe(ManagementBaseObject o, string name)
        {
            try
            {
                var v = o[name];
                return v == null ? "" : v.ToString();
            }
            catch { return ""; }
        }

    public void Relayout() { LayoutChildren(); }
    }
}
