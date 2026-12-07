using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DnsKeeper
{
    /// <summary>
    /// DNS 报文层。只负责构造查询包与解析应答，不涉及网络与评分。
    /// 新增记录类型（AAAA / CNAME）时只改这里。
    /// </summary>
    public static class DnsPacket
    {
        /// <summary>写入 16 位大端整数。</summary>
        private static void U16(Stream s, int v)
        {
            s.WriteByte((byte)((v >> 8) & 0xFF));
            s.WriteByte((byte)(v & 0xFF));
        }

        /// <summary>构造一个标准递归查询包（QTYPE=A, QCLASS=IN）。</summary>
        public static byte[] Build(string name, int id)
        {
            var ms = new MemoryStream();
            U16(ms, id);        // ID
            U16(ms, 0x0100);    // Flags: RD=1
            U16(ms, 1);         // QDCOUNT
            U16(ms, 0);         // ANCOUNT
            U16(ms, 0);         // NSCOUNT
            U16(ms, 0);         // ARCOUNT

            foreach (var part in name.Split('.'))
            {
                if (part.Length == 0) continue;
                var bytes = Encoding.ASCII.GetBytes(part);
                ms.WriteByte((byte)bytes.Length);
                ms.Write(bytes, 0, bytes.Length);
            }
            ms.WriteByte(0);    // 名称结束
            U16(ms, 1);         // QTYPE = A
            U16(ms, 1);         // QCLASS = IN
            return ms.ToArray();
        }

        /// <summary>
        /// 解析应答。成功条件：ID 匹配、RCODE=0、至少一条 A 记录。
        /// RCODE 单独输出，用于劫持判定（3 = NXDOMAIN）。
        /// </summary>
        public static bool TryParse(byte[] d, int expectId, out int rcode, out List<string> ips)
        {
            rcode = -1;
            ips = new List<string>();
            if (d == null || d.Length < 12) return false;

            int id = (d[0] << 8) + d[1];
            if (id != expectId) return false;

            int flags = (d[2] << 8) + d[3];
            rcode = flags & 0x0F;
            int qd = (d[4] << 8) + d[5];
            int an = (d[6] << 8) + d[7];

            int pos = 12;
            for (int i = 0; i < qd; i++)
            {
                while (pos < d.Length && d[pos] != 0)
                {
                    int len = d[pos];
                    if ((len & 0xC0) == 0xC0) { pos += 2; break; }
                    pos += len + 1;
                }
                if (pos < d.Length && d[pos] == 0) pos++;
                pos += 4;
            }

            for (int i = 0; i < an; i++)
            {
                if (pos >= d.Length) break;
                if ((d[pos] & 0xC0) == 0xC0) pos += 2;
                else
                {
                    while (pos < d.Length && d[pos] != 0) pos += d[pos] + 1;
                    pos++;
                }
                if (pos + 10 > d.Length) break;

                int type = (d[pos] << 8) + d[pos + 1];
                int rdlen = (d[pos + 8] << 8) + d[pos + 9];
                int rd = pos + 10;
                if (type == 1 && rdlen == 4 && rd + 4 <= d.Length)
                {
                    ips.Add(d[rd] + "." + d[rd + 1] + "." + d[rd + 2] + "." + d[rd + 3]);
                }
                pos = rd + rdlen;
            }
            return rcode == 0 && ips.Count > 0;
        }
    }
}