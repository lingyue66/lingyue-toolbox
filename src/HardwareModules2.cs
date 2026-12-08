using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>显示器检测：分辨率、刷新率、DPI，并解析 EDID 读出厂商/型号/尺寸。</summary>
    public class DisplayInfoControl : InfoPageBase
    {
        public DisplayInfoControl() : base("显示器检测")
        {
            LoadData();
        }

        protected override void LoadData()
        {
            base.LoadData();
            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var s = screens[i];
                AddSection("显示器 " + (i + 1) + (s.Primary ? "（主屏）" : ""));
                AddRow("设备名", s.DeviceName);
                AddRow("当前分辨率", s.Bounds.Width + " × " + s.Bounds.Height);
                AddRow("工作区", s.WorkingArea.Width + " × " + s.WorkingArea.Height);
            }

            using (var g = CreateGraphics())
            {
                AddSection("缩放与 DPI");
                AddRow("系统 DPI", ((int)g.DpiX) + " × " + ((int)g.DpiY));
                int pct = (int)Math.Round(g.DpiX / 96.0 * 100);
                AddRow("缩放比例", pct + "%");
            }

            // EDID：注册表里 DeviceName 值常为空，改为直接枚举含 EDID 的键
            var list = EdidList();
            if (list.Count == 0)
            {
                AddSection("EDID 硬件信息");
                AddRow("结果", "未读取到（虚拟显示器或权限不足）");
                return;
            }
            foreach (var e in list)
            {
                AddSection("EDID：" + e.DisplayId);
                AddRow("厂商代码", e.Vendor);
                AddRow("产品代号", e.Product);
                AddRow("对角尺寸", e.SizeText);
                AddRow("生产年周", e.WeekText);
                AddRow("型号名", e.ModelName);
                AddRow("序列号", e.Serial);
            }
        }

        private class EdidInfo
        {
            public string DisplayId = "—";
            public string Vendor = "—";
            public string Product = "—";
            public string SizeText = "—";
            public string WeekText = "—";
            public string ModelName = "—";
            public string Serial = "—";
        }

        /// <summary>枚举注册表里所有含 EDID 的显示器键（同一型号只取首个）。</summary>
        private static System.Collections.Generic.List<EdidInfo> EdidList()
        {
            var result = new System.Collections.Generic.List<EdidInfo>();
            var seen = new System.Collections.Generic.HashSet<string>();
            try
            {
                using (var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY"))
                {
                    if (root == null) return result;
                    foreach (var vendorKey in root.GetSubKeyNames())
                    {
                        using (var vk = root.OpenSubKey(vendorKey))
                        {
                            if (vk == null) continue;
                            foreach (var productKey in vk.GetSubKeyNames())
                            {
                                string id = vendorKey + "\\" + productKey;
                                if (seen.Contains(id)) continue;
                                using (var pk = vk.OpenSubKey(productKey))
                                {
                                    if (pk == null) continue;
                                    using (var dp = pk.OpenSubKey("Device Parameters"))
                                    {
                                        if (dp == null) continue;
                                        var edid = dp.GetValue("EDID") as byte[];
                                        if (edid == null || edid.Length < 128) continue;
                                        seen.Add(id);
                                        var info = ParseEdid(edid, vendorKey, productKey);
                                        result.Add(info);
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return result;
        }

        private static EdidInfo ParseEdid(byte[] e, string vendorKey, string productKey)
        {
            var info = new EdidInfo();
            info.DisplayId = vendorKey + "\\" + productKey;
            info.Vendor = DecodeVendor(e[8], e[9]);
            info.Product = ((e[10] | (e[11] << 8))).ToString();

            // 尺寸：byte21=水平 cm，byte22 低 4 位=垂直 cm（高 4 位是宽高比代码）
            int w = e[21], h = e[22] & 0x0F;
            if (w > 0 && h > 0 && w < 120 && h < 120)
            {
                double diag = Math.Sqrt(w * w + h * h) / 2.54;
                if (diag > 4 && diag < 120)
                    info.SizeText = string.Format("约 {0:F1} 英寸（{1}×{2} cm）", diag, w, h);
            }

            // 年周：byte16=周，byte17=年份偏移（1990+n）
            if (e[16] > 0 && e[16] < 55 && e[17] > 0 && e[17] < 200)
                info.WeekText = "第 " + e[16] + " 周 / " + (1990 + e[17]) + " 年";

            info.ModelName = ScanDescriptor(e, 0xFC);
            info.Serial = ScanDescriptor(e, 0xFF);
            return info;
        }

        private static string DecodeVendor(byte b8, byte b9)
        {
            // EDID 厂商 ID：2 字节含 3 个 5bit 字母序号，需 +0x40 变 ASCII
            int v = (b8 << 8) | b9;
            int n1 = (v >> 10) & 0x1F, n2 = (v >> 5) & 0x1F, n3 = v & 0x1F;
            if (n1 < 1 || n1 > 26 || n2 < 1 || n2 > 26 || n3 < 1 || n3 > 26) return "—";
            char c1 = (char)(n1 + 0x40), c2 = (char)(n2 + 0x40), c3 = (char)(n3 + 0x40);
            return "" + c1 + c2 + c3;
        }

        /// <summary>在 4 个描述符块里找指定类型（0xFC 型号 / 0xFF 序列号）。</summary>
        private static string ScanDescriptor(byte[] e, int wantType)
        {
            foreach (int offset in new[] { 0x36, 0x48, 0x5A, 0x6C })
            {
                try
                {
                    if (offset + 18 > e.Length) continue;
                    if (e[offset] == 0 && e[offset + 1] == 0 && e[offset + 2] == 0 && e[offset + 3] == wantType)
                    {
                        var cs = new List<char>();
                        for (int i = offset + 5; i < offset + 18 && e[i] != 0x0A; i++)
                            cs.Add((char)e[i]);
                        string s = new string(cs.ToArray()).Trim();
                        if (s.Length > 0) return s;
                    }
                }
                catch { }
            }
            return "—";
        }
    }

    /// <summary>磁盘与固态检测：型号、容量、接口、SSD/HDD、健康、分区。</summary>
    public class DiskInfoControl : InfoPageBase
    {
        public DiskInfoControl() : base("磁盘检测")
        {
            LoadData();
        }

        protected override void LoadData()
        {
            base.LoadData();

            var phys = Query("SELECT * FROM Win32_DiskDrive");
            if (phys != null)
            {
                foreach (ManagementObject mo in phys)
                {
                    using (mo)
                    {
                        string model = Safe(mo, "Model");
                        AddSection(model.Length > 0 ? model : "磁盘");

                        double size = ToDouble(mo, "Size", 0);
                        string iface = InterfaceText(Safe(mo, "InterfaceType"), Safe(mo, "PNPDeviceID"));
                        AddRow("容量", size > 0 ? HumanBytes(size) : "—");
                        AddRow("接口类型", iface);
                        AddRow("介质", MediaText(model, iface, size));
                        AddRow("分区数", Safe(mo, "Partitions"));
                        AddRow("序列号", Safe(mo, "SerialNumber"));
                        AddRow("固件版本", Safe(mo, "FirmwareRevision"));
                        AddRow("状态", Safe(mo, "Status") == "OK" ? "正常（Pred Fail 未报警）" : Safe(mo, "Status"));
                    }
                }
            }

            // 物理扇区 / 对齐
            var part = Query("SELECT * FROM Win32_DiskPartition");
            if (part != null)
            {
                AddSection("分区与对齐");
                foreach (ManagementObject mo in part)
                {
                    using (mo)
                    {
                        double start = ToDouble(mo, "StartingOffset", 0);
                        bool aligned = start % 1048576 == 0;   // 1MB 对齐
                        AddRow(Safe(mo, "Name"),
                            string.Format("{0}  起点 {1:F0} MB{2}",
                                Safe(mo, "Type"), start / 1048576.0,
                                aligned ? "（已 4K/1MB 对齐）" : "（未对齐！）"));
                    }
                }
            }

            // SMART（在 root\WMI，失败就降级）
            var smart = QueryIn("root\\WMI", "SELECT * FROM MSStorageDriver_FailurePredictStatus");
            if (smart != null)
            {
                AddSection("SMART 状态");
                bool any = false;
                foreach (ManagementObject mo in smart)
                {
                    using (mo)
                    {
                        any = true;
                        AddRow("预测失败", Safe(mo, "PredictFailure") == "0" ? "无风险" : Safe(mo, "PredictFailure"));
                    }
                }
                if (!any) AddRow("提示", "未读取到 SMART（部分 SSD 仅支持私有协议）");
            }

            // 卷信息
            AddSection("卷与剩余空间");
            foreach (System.IO.DriveInfo d in System.IO.DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    double total = d.TotalSize;
                    double free = d.AvailableFreeSpace;
                    if (total < 1024 * 1024 * 1024) continue;
                    AddRow(d.Name.TrimEnd('\\') + " 盘",
                        string.Format("{0} / {1}（剩 {2:F0}%）", HumanBytes(free), HumanBytes(total), free / total * 100));
                }
                catch { }
            }
        }

        private static string InterfaceText(string wmiType, string pnpId)
        {
            string p = pnpId == null ? "" : pnpId.ToUpperInvariant();
            if (p.Contains("NVME")) return "NVMe";
            if (p.Contains("SCSI") && p.Contains("DISK")) return "SCSI/NVMe 通道";
            if (wmiType == "SCSI") return "SATA（SCSI 通道呈现）";
            return wmiType.Length == 0 ? "—" : wmiType;
        }

        private static string MediaText(string model, string iface, double size)
        {
            string m = model.ToUpperInvariant();
            if (m.Contains("SSD") || m.Contains("NVME"))
                return "固态硬盘（SSD）";
            // NVMe 接口当前无机械盘，接口层面即可判定
            if (iface.Contains("NVMe"))
                return "固态硬盘（SSD，NVMe 通道）";
            if (m.StartsWith("WD") || m.StartsWith("ST") || m.Contains("HDD"))
                return "机械硬盘（HDD）";
            return "未识别（型号不含 SSD/HDD 标识）";
        }
    }

    /// <summary>电池信息：设计容量、满充容量、损耗率、循环次数、当前状态。</summary>
    public class BatteryInfoControl : InfoPageBase
    {
        public BatteryInfoControl() : base("电池信息")
        {
            LoadData();
        }

        protected override void LoadData()
        {
            base.LoadData();
            var mos = Query("SELECT * FROM Win32_Battery");
            bool found = false;
            if (mos != null)
            {
                foreach (ManagementObject mo in mos)
                {
                    using (mo) { found = true; FillBattery(mo); }
                }
            }
            if (!found)
            {
                AddRow("电池", "未检测到（台式机或未接电池）");
                AddRow("提示", "笔记本拔掉外接电源后刷新，可读出放电状态");
                return;
            }
        }

        private void FillBattery(ManagementObject mo)
        {
            AddSection("电池");
            AddRow("当前电量", Safe(mo, "EstimatedChargeRemaining") + "%");
            AddRow("状态", BatteryStatusText(Safe(mo, "BatteryStatus")));
            AddRow("化学体系", ChemistryText(Safe(mo, "Chemistry")));

            // 设计容量 / 满充容量（root\WMI）
            double design = 0, full = 0;
            try
            {
                var s1 = QueryIn("root\\WMI", "SELECT DesignedCapacity FROM BatteryStaticData");
                if (s1 != null)
                    foreach (ManagementObject m in s1) { using (m) { design = ToDouble(m, "DesignedCapacity", 0); break; } }
                var s2 = QueryIn("root\\WMI", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
                if (s2 != null)
                    foreach (ManagementObject m in s2) { using (m) { full = ToDouble(m, "FullChargedCapacity", 0); break; } }
            }
            catch { }

            if (design > 0 && full > 0)
            {
                AddRow("设计容量", design + " mWh");
                AddRow("当前满充", full + " mWh");
                AddRow("健康度", string.Format("{0:F1}%（损耗 {1:F1}%）", full / design * 100, (1 - full / design) * 100));
            }
            else
            {
                AddRow("容量详情", "WMI 未提供（部分厂商需要 OEM 驱动，可用 powercfg /batteryreport 查看）");
            }

            try
            {
                var cyc = QueryIn("root\\WMI", "SELECT CycleCount FROM BatteryCycleCount");
                if (cyc != null)
                    foreach (ManagementObject m in cyc)
                    {
                        using (m) { AddRow("循环次数", Safe(m, "CycleCount") + " 次"); break; }
                    }
            }
            catch { }
        }

        private static string BatteryStatusText(string raw)
        {
            int v;
            if (!int.TryParse(raw, out v)) return raw.Length == 0 ? "—" : raw;
            switch (v)
            {
                case 1: return "放电中（使用电池）";
                case 2: return "交流电源（充电/已充满）";
                case 3: return "已充满";
                case 4: return "电量低";
                case 5: return "临界电量";
                default: return raw;
            }
        }

        private static string ChemistryText(string raw)
        {
            int v;
            if (!int.TryParse(raw, out v)) return raw.Length == 0 ? "—" : raw;
            switch (v)
            {
                case 1: return "锂（其他）";
                case 2: return "镍镉";
                case 3: return "镍氢";
                case 4: return "锂离子";
                case 5: return "锌空气";
                case 6: return "锂聚合物";
                default: return raw;
            }
        }
    }
}