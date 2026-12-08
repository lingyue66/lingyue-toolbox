using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>处理器信息：型号、核心、频率、缓存、实时占用率。</summary>
    public class CpuInfoControl : InfoPageBase
    {
        private PerformanceCounter cpuUsage;
        private readonly Timer usageTimer;
        private Label lblUsage;

        public CpuInfoControl() : base("处理器信息")
        {
            lblUsage = new Label();
            lblUsage.Font = Theme.Bold;
            lblUsage.ForeColor = Theme.Accent;
            lblUsage.AutoSize = true;
            lblUsage.BackColor = Color.Transparent;
            lblUsage.Text = "实时占用率：—";
            topBar.Controls.Add(lblUsage);

            try
            {
                cpuUsage = new PerformanceCounter("Processor Information", "% Processor Time", "_Total", true);
                cpuUsage.NextValue();   // 首次采样丢弃
            }
            catch { cpuUsage = null; }

            usageTimer = new Timer();
            usageTimer.Interval = 1000;
            usageTimer.Tick += delegate { UpdateUsage(); };
            usageTimer.Start();

            LoadData();
        }

        private void UpdateUsage()
        {
            if (cpuUsage == null) return;
            try
            {
                float v = cpuUsage.NextValue();
                lblUsage.Text = string.Format("实时占用率：{0:F0}%", v);
                lblUsage.ForeColor = v > 85 ? Theme.Bad : (v > 60 ? Theme.Warn : Theme.Accent);
            }
            catch { }
        }

        protected override void LoadData()
        {
            base.LoadData();
            var mos = Query("SELECT * FROM Win32_Processor");
            if (mos == null) { AddRow("读取失败", "WMI 不可用"); return; }

            foreach (ManagementObject mo in mos)
            {
                using (mo)
                {
                    AddSection(Safe(mo, "Name").Trim());
                    AddRow("厂商", VendorName(Safe(mo, "Manufacturer")));
                    AddRow("规格", Safe(mo, "Description"));
                    AddRow("物理核心", Safe(mo, "NumberOfCores") + " 核");
                    AddRow("逻辑线程", Safe(mo, "NumberOfLogicalProcessors") + " 线程");
                    AddRow("基础频率", Safe(mo, "MaxClockSpeed") + " MHz");
                    AddRow("当前频率", Safe(mo, "CurrentClockSpeed") + " MHz");
                    AddRow("电压", Safe(mo, "CurrentVoltage").Length > 0 ? Safe(mo, "CurrentVoltage") + " V" : "—");
                    AddRow("插槽", Safe(mo, "SocketDesignation"));
                    AddRow("架构", ArchName(Safe(mo, "Architecture")));
                    AddRow("L2 缓存", HumanCache(Safe(mo, "L2CacheSize")));
                    AddRow("L3 缓存", HumanCache(Safe(mo, "L3CacheSize")));
                    AddRow("位数", Safe(mo, "AddressWidth") + " 位");
                    AddRow("状态", Safe(mo, "Status") == "OK" ? "正常" : Safe(mo, "Status"));
                }
            }

            AddSection("系统负载");
            AddRow("开机时长", UpTimeText());
            AddRow("进程数", Process.GetProcesses().Length + " 个");
        }

        private static string HumanCache(string kb)
        {
            long v;
            if (!long.TryParse(kb, out v) || v == 0) return "—";
            if (v >= 1024) return string.Format("{0:F0} MB", v / 1024.0);
            return v + " KB";
        }

        private static string VendorName(string raw)
        {
            string r = raw.ToLowerInvariant();
            if (r.Contains("intel")) return "Intel";
            if (r.Contains("amd") || r.Contains("advanced micro")) return "AMD";
            return raw.Length == 0 ? "—" : raw;
        }

        private static string ArchName(string raw)
        {
            int v;
            if (!int.TryParse(raw, out v)) return raw;
            switch (v)
            {
                case 0: return "x86";
                case 5: return "x64（ARM64 与 x64 共容器）";
                case 9: return "x64";
                case 12: return "ARM64";
                default: return raw;
            }
        }

        private static string UpTimeText()
        {
            var ts = TimeSpan.FromMilliseconds(Environment.TickCount);
            return string.Format("{0} 天 {1} 小时 {2} 分", ts.Days, ts.Hours, ts.Minutes);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (usageTimer != null) usageTimer.Dispose();
                if (cpuUsage != null) cpuUsage.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>显卡信息：型号、驱动、显存、输出分辨率与刷新率。</summary>
    public class GpuInfoControl : InfoPageBase
    {
        public GpuInfoControl() : base("显卡信息")
        {
            LoadData();
        }

        protected override void LoadData()
        {
            base.LoadData();
            var mos = Query("SELECT * FROM Win32_VideoController");
            if (mos == null) { AddRow("读取失败", "WMI 不可用"); return; }

            var regRam = GpuRamFromRegistry();
            int idx = 0;
            foreach (ManagementObject mo in mos)
            {
                using (mo)
                {
                    string name = Safe(mo, "Name");
                    idx++;
                    AddSection("显卡 " + idx + (name.Length > 0 ? "：" + name : ""));

                    AddRow("驱动版本", Safe(mo, "DriverVersion"));
                    AddRow("驱动日期", Safe(mo, "DriverDate").Length > 16
                        ? Safe(mo, "DriverDate").Substring(0, 8) : Safe(mo, "DriverDate"));
                    AddRow("处理器内核", Safe(mo, "VideoProcessor"));

                    ulong vram;
                    if (regRam.TryGetValue(name, out vram) && vram > 0)
                        AddRow("显存", HumanBytes(vram));
                    else
                    {
                        double kb = ToDouble(mo, "AdapterRAM", 0);
                        if (kb > 0 && kb < 4000000000.0) AddRow("显存", HumanBytes(kb));
                        else AddRow("显存", "≥4GB（WMI 读不出，注册表无记录）");
                    }

                    AddRow("当前模式", Safe(mo, "VideoModeDescription"));
                    AddRow("刷新率", Safe(mo, "CurrentRefreshRate") + " Hz");
                    AddRow("水平分辨率", Safe(mo, "CurrentHorizontalResolution"));
                    AddRow("垂直分辨率", Safe(mo, "CurrentVerticalResolution"));
                    AddRow("颜色位深", Safe(mo, "CurrentBitsPerPixel") + " bit");
                    AddRow("状态", Safe(mo, "Status") == "OK" ? "正常" : Safe(mo, "Status"));
                }
            }
        }

        /// <summary>注册表 QWORD 读显存（WMI uint32 超过 4GB 溢出）。</summary>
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
    }
}