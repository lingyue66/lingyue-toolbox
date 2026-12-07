using System;
using System.IO;

namespace DnsKeeper
{
    /// <summary>
    /// 数据落盘位置。统一放在 %LOCALAPPDATA%\DNSSwitcher，
    /// 这样 exe 放在任何位置（含 Program Files）都能写。
    /// </summary>
    public static class AppPaths
    {
        public static readonly string Root;
        public static readonly string DataDir;
        public static readonly string BackupDir;

        static AppPaths()
        {
            Root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DNSSwitcher");
            DataDir = Path.Combine(Root, "data");
            BackupDir = Path.Combine(Root, "backup");
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(BackupDir);
        }

        public static string CustomPoolFile
        {
            get { return Path.Combine(DataDir, "custom-dns.json"); }
        }
    }
}