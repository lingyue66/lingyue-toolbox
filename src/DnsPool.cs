using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DnsKeeper
{
    /// <summary>
    /// DNS 候选池。内置清单 + 用户自定义清单，后者落盘为 JSON。
    /// 新增服务商只需在 Builtin() 里加一行。
    /// </summary>
    public static class DnsPool
    {
        public static List<DnsEntry> Builtin()
        {
            var list = new List<DnsEntry>();
            Action<string, string, string, string, string, bool> add =
                delegate(string name, string addr, string group, string note, string doh, bool enabled)
                {
                    var e = new DnsEntry();
                    e.Name = name; e.Address = addr; e.Group = group;
                    e.Note = note; e.Doh = doh; e.Enabled = enabled;
                    list.Add(e);
                };

            add("阿里 AliDNS", "223.5.5.5", "国内", "国内首选，支持 DoH", "https://dns.alidns.com/dns-query", true);
            add("腾讯 DNSPod", "119.29.29.29", "国内", "国内首选，支持 DoH", "https://doh.pub/dns-query", true);
            add("114DNS", "114.114.114.114", "国内", "老牌公共 DNS，部分地区有劫持", "", true);
            add("百度 DNS", "180.76.76.76", "国内", "百度公共 DNS", "", true);
            add("CNNIC sDNS", "1.2.4.8", "国内", "国家域名中心", "", true);
            add("火山引擎", "180.184.1.1", "国内", "字节跳动公共 DNS", "", true);
            add("Cloudflare", "1.1.1.1", "国外", "隐私好，国内延迟高", "https://cloudflare-dns.com/dns-query", true);
            add("Google", "8.8.8.8", "国外", "国内延迟高、易被污染", "https://dns.google/dns-query", true);
            add("Quad9", "9.9.9.9", "国外", "拦截恶意域名", "https://dns.quad9.net/dns-query", true);
            add("OpenDNS", "208.67.222.222", "国外", "Cisco 运营", "https://doh.opendns.com/dns-query", true);
            add("AdGuard DNS", "94.140.14.14", "国外", "广告与跟踪拦截", "https://dns.adguard-dns.com/dns-query", true);
            add("阿里 IPv6", "2400:3200::1", "IPv6", "需要本机有 IPv6", "https://dns.alidns.com/dns-query", false);
            add("Cloudflare IPv6", "2606:4700:4700::1111", "IPv6", "需要本机有 IPv6", "https://cloudflare-dns.com/dns-query", false);

            return list;
        }

        /// <summary>读取用户自定义清单；文件损坏时静默返回空表。</summary>
        public static List<DnsEntry> LoadCustom()
        {
            var list = new List<DnsEntry>();
            try
            {
                if (!File.Exists(AppPaths.CustomPoolFile)) return list;
                var json = File.ReadAllText(AppPaths.CustomPoolFile, Encoding.UTF8);
                var ser = new JavaScriptSerializer();
                var arr = ser.Deserialize<List<CustomItem>>(json);
                if (arr == null) return list;
                foreach (var item in arr)
                {
                    if (item == null || string.IsNullOrEmpty(item.Address)) continue;
                    var e = new DnsEntry();
                    e.Name = string.IsNullOrEmpty(item.Name) ? "自定义" : item.Name;
                    e.Address = item.Address;
                    e.Group = "自定义";
                    e.Note = item.Note == null ? "" : item.Note;
                    e.Doh = "";
                    e.Enabled = true;
                    list.Add(e);
                }
            }
            catch { }
            return list;
        }

        public static void SaveCustom(IEnumerable<DnsEntry> customs)
        {
            var arr = new List<CustomItem>();
            foreach (var e in customs)
            {
                var it = new CustomItem();
                it.Name = e.Name; it.Address = e.Address; it.Note = e.Note;
                arr.Add(it);
            }
            var ser = new JavaScriptSerializer();
            File.WriteAllText(AppPaths.CustomPoolFile, ser.Serialize(arr), Encoding.UTF8);
        }

        /// <summary>内置 + 自定义的完整清单。</summary>
        public static List<DnsEntry> All()
        {
            var list = Builtin();
            list.AddRange(LoadCustom());
            return list;
        }

        private class CustomItem
        {
            public string Name { get; set; }
            public string Address { get; set; }
            public string Note { get; set; }
        }
    }
}