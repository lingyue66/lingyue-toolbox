using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

namespace DnsKeeper
{
    /// <summary>
    /// 网卡与系统 DNS 操作层。界面只调它，不直接碰 WMI / netsh。
    /// 读：WMI Win32_NetworkAdapterConfiguration
    /// 写：WMI SetDNSServerSearchOrder（IPv4）；IPv6 / DoH 用 netsh 尽力而为
    /// </summary>
    public static class AdapterService
    {
        public static bool IsAdmin()
        {
            try
            {
                var id = WindowsIdentity.GetCurrent();
                var p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static string LastError = "";

        /// <summary>列出已启用、有 IP 的适配器。</summary>
        public static List<AdapterInfo> List()
        {
            var list = new List<AdapterInfo>();
            try
            {
                // 友好名称（WLAN / 以太网）在 Win32_NetworkAdapter 上，需按 InterfaceIndex 关联
                var names = GetFriendlyNames();

                using (var searcher = new ManagementObjectSearcher(
                    "SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE"))
                using (var col = searcher.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        object idx = Safe(mo, "InterfaceIndex");
                        if (idx == null) continue;

                        var a = new AdapterInfo();
                        a.Index = Convert.ToUInt32(idx);
                        object wmiIdx = Safe(mo, "Index");
                        a.WmiIndex = wmiIdx == null ? a.Index : Convert.ToUInt32(wmiIdx);
                        a.Description = FirstString(Safe(mo, "Description"));

                        string alias;
                        if (names.TryGetValue(a.Index, out alias) && !string.IsNullOrEmpty(alias))
                            a.Alias = alias;
                        else if (!string.IsNullOrEmpty(a.Description))
                            a.Alias = a.Description;
                        else
                            a.Alias = "适配器 " + a.Index;

                        var servers = Safe(mo, "DNSServerSearchOrder") as string[];
                        a.Servers = servers == null ? new string[0] : servers;
                        a.DnsText = string.Join(", ", a.Servers);

                        object dhcp = Safe(mo, "DHCPEnabled");
                        a.Dhcp = dhcp is bool && (bool)dhcp;

                        var gw = Safe(mo, "DefaultIPGateway") as string[];
                        a.Gateway = (gw != null && gw.Length > 0) ? gw[0] : "";

                        var ips = Safe(mo, "IPAddress") as string[];
                        if (ips != null)
                        {
                            var v4 = ips.FirstOrDefault(x => x != null && x.Contains("."));
                            a.Ipv4 = v4 == null ? "" : v4;
                        }

                        list.Add(a);
                    }
                }
            }
            catch (Exception ex) { LastError = ex.ToString(); }
            return list;
        }

        /// <summary>InterfaceIndex → NetConnectionID（如“WLAN”）。</summary>
        private static Dictionary<uint, string> GetFriendlyNames()
        {
            var map = new Dictionary<uint, string>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT InterfaceIndex,NetConnectionID FROM Win32_NetworkAdapter WHERE NetConnectionID IS NOT NULL"))
                using (var col = searcher.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        object idx = Safe(mo, "InterfaceIndex");
                        var name = Safe(mo, "NetConnectionID") as string;
                        if (idx == null || string.IsNullOrEmpty(name)) continue;
                        map[Convert.ToUInt32(idx)] = name;
                    }
                }
            }
            catch { }
            return map;
        }

        /// <summary>安全读取 WMI 属性：属性不存在时返回 null，而不是抛异常。</summary>
        private static object Safe(ManagementBaseObject o, string name)
        {
            try
            {
                if (o.Properties[name] == null) return null;
                return o[name];
            }
            catch { return null; }
        }

        private static string FirstString(object o)
        {
            var s = o as string;
            return s == null ? "" : s;
        }

        /// <summary>优先返回带默认网关的适配器。</summary>
        public static AdapterInfo Primary(List<AdapterInfo> adapters)
        {
            if (adapters == null || adapters.Count == 0) return null;
            var withGw = adapters.FirstOrDefault(a => !string.IsNullOrEmpty(a.Gateway));
            return withGw ?? adapters[0];
        }

        /// <summary>只读检查：WMI 写入方法是否存在且可取出参数（不下发任何修改）。</summary>
        public static string CheckWriteMethod()
        {
            try
            {
                var adapters = List();
                if (adapters.Count == 0) return "no-adapter";
                var a = adapters[0];
                var scope = new ManagementScope("\\\\localhost\\root\\cimv2");
                scope.Connect();
                var path = new ManagementPath("Win32_NetworkAdapterConfiguration.Index=" + a.WmiIndex);
                using (var mo = new ManagementObject(scope, path, null))
                {
                    mo.Get();
                    var inP = mo.GetMethodParameters("SetDNSServerSearchOrder");
                    if (inP == null) return "no-method";
                    return string.Format("ok(idx={0},params={1})", a.Index, inP.Properties.Count);
                }
            }
            catch (Exception ex) { return "err:" + ex.Message; }
        }

        /// <summary>备份当前 DNS 配置，返回文件路径。</summary>
        public static string SaveBackup(AdapterInfo a)
        {
            var obj = new Dictionary<string, object>();
            obj["index"] = a.Index;
            obj["alias"] = a.Alias;
            obj["servers"] = a.Servers;
            obj["dhcp"] = a.Dhcp;
            obj["time"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            var ser = new JavaScriptSerializer();
            var file = Path.Combine(AppPaths.BackupDir,
                string.Format("dns-{0}-{1}.json", a.Index, DateTime.Now.ToString("yyyyMMdd-HHmmss")));
            File.WriteAllText(file, ser.Serialize(obj), Encoding.UTF8);
            return file;
        }

        public class BackupInfo
        {
            public uint Index;
            public string Alias = "";
            public string[] Servers = new string[0];
            public bool Dhcp;
            public string Time = "";
            public string File = "";
        }

        /// <summary>取该适配器最近一次备份。</summary>
        public static BackupInfo LatestBackup(uint index)
        {
            try
            {
                var dir = new DirectoryInfo(AppPaths.BackupDir);
                var files = dir.GetFiles(string.Format("dns-{0}-*.json", index))
                               .OrderByDescending(f => f.LastWriteTime)
                               .ToList();
                if (files.Count == 0) return null;
                var ser = new JavaScriptSerializer();
                var raw = ser.Deserialize<Dictionary<string, object>>(
                    File.ReadAllText(files[0].FullName, Encoding.UTF8));
                if (raw == null) return null;

                var b = new BackupInfo();
                b.File = files[0].FullName;
                b.Index = index;
                if (raw.ContainsKey("alias") && raw["alias"] != null) b.Alias = raw["alias"].ToString();
                if (raw.ContainsKey("time") && raw["time"] != null) b.Time = raw["time"].ToString();
                if (raw.ContainsKey("dhcp") && raw["dhcp"] is bool) b.Dhcp = (bool)raw["dhcp"];
                if (raw.ContainsKey("servers") && raw["servers"] is object[])
                {
                    var arr = (object[])raw["servers"];
                    var s = new List<string>();
                    foreach (var x in arr) { if (x != null) s.Add(x.ToString()); }
                    b.Servers = s.ToArray();
                }
                return b;
            }
            catch { return null; }
        }

        /// <summary>
        /// 应用 DNS。v4 走 WMI（返回码明确），v6 与 DoH 走 netsh。
        /// 返回给用户看的提示文本。
        /// </summary>
        public static string Apply(AdapterInfo a, string[] addresses, bool enableDoh, string dohTemplate)
        {
            var v4 = addresses.Where(x => x != null && x.Contains(".")).ToArray();
            var v6 = addresses.Where(x => x != null && x.Contains(":")).ToArray();

            if (v4.Length > 0) SetIpv4(a.WmiIndex, v4);

            string v6Msg = "";
            if (v6.Length > 0)
            {
                v6Msg = SetIpv6(a.Alias, v6) ? "" : "（IPv6 DNS 设置未生效）";
            }

            string dohMsg = "";
            if (enableDoh)
            {
                if (string.IsNullOrEmpty(dohTemplate))
                {
                    dohMsg = "（所选 DNS 无 DoH 模板，仍为明文 DNS）";
                }
                else
                {
                    int ok = 0, fail = 0;
                    foreach (var ip in addresses)
                    {
                        int rc = Run("netsh",
                            string.Format("dns add encryption server={0} dohtemplate={1} autoupgrade=yes udpfallback=no",
                                ip, dohTemplate), 8000);
                        if (rc == 0) ok++; else fail++;
                    }
                    if (ok > 0) dohMsg += "，已启用 DoH 加密";
                    if (fail > 0) dohMsg += "（部分地址 DoH 未生效：系统低于 Win11 22H2 或模板无效）";
                }
            }

            FlushDns();
            return string.Format("已切换为 {0}{1}{2}", string.Join(" , ", addresses), dohMsg, v6Msg);
        }

        /// <summary>还原到最近一次备份。DHCP 获取的会还原成自动获取。</summary>
        public static string Restore(AdapterInfo a)
        {
            var b = LatestBackup(a.Index);
            if (b == null) throw new Exception("没有找到该网卡的备份记录");

            if (b.Dhcp)
            {
                SetIpv4(a.WmiIndex, null);
                FlushDns();
                return "已恢复为自动获取（DHCP），备份时间 " + b.Time;
            }

            var v4 = b.Servers.Where(x => x != null && x.Contains(".")).ToArray();
            if (v4.Length == 0)
            {
                SetIpv4(a.WmiIndex, null);
                FlushDns();
                return "已清空自定义 DNS，备份时间 " + b.Time;
            }

            SetIpv4(a.WmiIndex, v4);
            FlushDns();
            return string.Format("已恢复为 {0}，备份时间 {1}", string.Join(" , ", v4), b.Time);
        }

        private static void SetIpv4(uint wmiIndex, string[] servers)
        {
            var scope = new ManagementScope("\\\\localhost\\root\\cimv2");
            scope.Connect();
            var path = new ManagementPath("Win32_NetworkAdapterConfiguration.Index=" + wmiIndex);
            using (var mo = new ManagementObject(scope, path, null))
            {
                mo.Get();
                var inParams = mo.GetMethodParameters("SetDNSServerSearchOrder");
                inParams["DNSServerSearchOrder"] = servers;
                var outParams = mo.InvokeMethod("SetDNSServerSearchOrder", inParams, null);
                uint rc = 0;
                if (outParams != null && outParams["ReturnValue"] != null)
                    rc = Convert.ToUInt32(outParams["ReturnValue"]);
                if (rc != 0 && rc != 1)
                    throw new Exception("WMI 设置 DNS 失败，返回码 " + rc);
            }
        }

        private static bool SetIpv6(string alias, string[] servers)
        {
            if (string.IsNullOrEmpty(alias)) return false;
            int rc = Run("netsh",
                string.Format("interface ipv6 set dns name=\"{0}\" source=static address={1} register=primary",
                    alias, servers[0]), 8000);
            for (int i = 1; i < servers.Length; i++)
            {
                Run("netsh",
                    string.Format("interface ipv6 add dns name=\"{0}\" address={1} index={2}",
                        alias, servers[i], i + 1), 8000);
            }
            return rc == 0;
        }

        public static bool FlushDns()
        {
            return Run("ipconfig", "/flushdns", 5000) == 0;
        }

        /// <summary>启动外部命令并等待，不弹窗、不重定向（避免缓冲区死锁）。</summary>
        public static int Run(string file, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (var p = Process.Start(psi))
                {
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return -1;
                    }
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }
    }
}