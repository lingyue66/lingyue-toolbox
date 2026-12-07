using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace DnsKeeper
{
    /// <summary>
    /// 测速引擎。只做"发查询—量延迟—算分"，与界面、网卡操作解耦。
    /// 想加 HTTPS/SVCB 探测，在 Query 之上再加一层即可。
    /// </summary>
    public static class DnsProbe
    {
        private static readonly Random Rnd = new Random();
        private static readonly object RndLock = new object();

        /// <summary>对单个服务器查一次指定域名。</summary>
        public static QueryResult Query(string server, string name, int timeoutMs)
        {
            var res = new QueryResult();
            IPAddress addr;
            if (!IPAddress.TryParse(server, out addr)) return res;

            int id;
            lock (RndLock) { id = Rnd.Next(1, 65534); }

            var packet = DnsPacket.Build(name, id);
            try
            {
                using (var udp = new UdpClient(addr.AddressFamily))
                {
                    udp.Client.ReceiveTimeout = timeoutMs;
                    var ep = new IPEndPoint(addr, 53);
                    var sw = Stopwatch.StartNew();
                    udp.Send(packet, packet.Length, ep);
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    var data = udp.Receive(ref remote);
                    sw.Stop();

                    res.Ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
                    int rc;
                    List<string> ips;
                    res.Ok = DnsPacket.TryParse(data, id, out rc, out ips);
                    res.Rcode = rc;
                    res.Ips = ips;
                }
            }
            catch
            {
                res.Ok = false;
                res.Ms = timeoutMs;
            }
            return res;
        }

        /// <summary>
        /// 完整评测一个服务器：3 个真实域名 + 1 次不存在域名（劫持探测）。
        /// 第一个包不通即判死，避免离线服务器拖长总耗时。
        /// </summary>
        public static DnsResult Measure(DnsEntry entry, int timeoutMs)
        {
            var r = new DnsResult();
            r.Server = entry.Address;
            r.Name = entry.Name;

            var first = Query(entry.Address, "www.baidu.com", timeoutMs);
            if (!first.Ok)
            {
                r.Status = "不可用";
                return r;
            }

            var times = new List<double>();
            times.Add(first.Ms);
            int ok = 1;

            foreach (var host in new[] { "www.qq.com", "www.163.com" })
            {
                var q = Query(entry.Address, host, timeoutMs);
                if (q.Ok) { times.Add(q.Ms); ok++; }
            }

            r.Success = Math.Round(ok / 3.0, 2);
            r.Avg = Math.Round(times.Average(), 1);
            r.Min = Math.Round(times.Min(), 1);
            r.Max = Math.Round(times.Max(), 1);
            r.Jitter = Math.Round(r.Max - r.Min, 1);

            // 劫持探测：.invalid 保留域名必然不存在，正常应回 NXDOMAIN(3)
            string probeName;
            lock (RndLock) { probeName = "nx" + Rnd.Next(100000, 999999) + ".invalid-dns-probe.test"; }
            var probe = Query(entry.Address, probeName, timeoutMs);
            if (probe.Rcode == 3) r.Hijack = "正常";
            else if (probe.Rcode == 0 && probe.Ips.Count > 0) r.Hijack = "疑似劫持";
            else r.Hijack = "未知";

            // 扣分制：延迟最多扣 60，抖动最多扣 20，失败按比例扣 40，劫持再扣 20
            double penLat = Math.Min(60, r.Avg * 0.6);
            double penJit = Math.Min(20, r.Jitter * 0.5);
            double penFail = (1 - r.Success) * 40;
            double score = 100 - penLat - penJit - penFail;
            if (r.Hijack == "疑似劫持") score -= 20;

            r.Score = (int)Math.Round(Math.Max(0, score));
            r.Status = r.Success >= 0.99 ? "可用" : "不稳定";
            return r;
        }
    }
}