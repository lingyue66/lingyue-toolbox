using System;
using System.Collections.Generic;

namespace DnsKeeper
{
    /// <summary>一条 DNS 候选项。</summary>
    public class DnsEntry
    {
        public string Name = "";
        public string Address = "";
        public string Group = "";
        public string Note = "";
        public string Doh = "";
        public bool Enabled = true;
    }

    /// <summary>单个服务器的完整评测结果。</summary>
    public class DnsResult
    {
        public string Server = "";
        public string Name = "";
        public double Avg = 9999;
        public double Min = 0;
        public double Max = 0;
        public double Jitter = 0;
        public double Success = 0;
        public string Hijack = "未知";
        public int Score = 0;
        public string Status = "不可用";
    }

    /// <summary>单次查询的原始结果。</summary>
    public class QueryResult
    {
        public bool Ok = false;
        public double Ms = 0;
        public int Rcode = -1;
        public List<string> Ips = new List<string>();
    }

    /// <summary>一块网络适配器及其当前 DNS 配置。</summary>
    public class AdapterInfo
    {
        public uint Index = 0;
        public uint WmiIndex = 0;
        public string Alias = "";
        public string Description = "";
        public string Ipv4 = "";
        public string Gateway = "";
        public string DnsText = "";
        public bool Dhcp = false;
        public string[] Servers = new string[0];

        public string Display
        {
            get { return string.Format("{0}  (#{1})", Alias, Index); }
        }
    }
}