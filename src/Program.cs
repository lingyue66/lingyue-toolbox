using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DnsKeeper
{
    internal static class Program
    {
        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int mode);

        [DllImport("uxtheme.dll", EntryPoint = "#136")]
        private static extern void FlushMenuThemes();

        /// <summary>
        /// Win10 1809+ / Win11 的未公开接口：把标准控件（滚动条、勾选框、下拉列表）
        /// 切成深色渲染。失败时静默忽略，不影响功能。
        /// </summary>
        private static void TryEnableDarkControls()
        {
            try { SetPreferredAppMode(2); FlushMenuThemes(); }   // 2 = ForceDark
            catch { }
        }
        [STAThread]
        private static void Main(string[] args)
        {
            // 无头自检：直接 灵岳工具箱.exe --selftest
            if (args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                SelfTest();
                return;
            }

            // --navdump：打印导航结构（分组+模块）后退出，用于发布前自动化验证
            if (args.Length > 0 && string.Equals(args[0], "--navdump", StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder();
                string last = null;
                foreach (var m in ModuleRegistry.All())
                {
                    if (!string.IsNullOrEmpty(m.Group) && m.Group != last)
                    {
                        sb.AppendLine("## " + m.Group);
                        last = m.Group;
                    }
                    sb.AppendLine("   " + m.Title);
                }
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "navdump.txt"),
                    sb.ToString(), new UTF8Encoding(true));
                return;
            }

            // 让系统控件（滚动条、勾选框、下拉框）跟随深色模式
            TryEnableDarkControls();

            // 非管理员时自动提权重启（清单为 asInvoker，不会出现 ERROR_ELEVATION_REQUIRED）
            // --no-elevate 用于自动化测试/无交互场景：跳过提权直接以普通权限运行
            bool noElevate = Array.Exists(args, delegate(string a)
            {
                return string.Equals(a, "--no-elevate", StringComparison.OrdinalIgnoreCase);
            });
            if (!noElevate && !AdapterService.IsAdmin() && TryRelaunchElevated(args)) return;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 滚轮悬停即滚：不必先点击表格获得焦点
            Application.AddMessageFilter(new WheelRouter());

            // 可选：--module 模块名  直达某个模块（例如 --module 关于）
            string module = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--module", StringComparison.OrdinalIgnoreCase))
                {
                    module = args[i + 1];
                    break;
                }
            }

            try
            {
                var form = new ToolboxForm();
                if (!string.IsNullOrEmpty(module)) form.SelectModule(module);
                Application.Run(form);
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(
                        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"),
                        DateTime.Now.ToString("s") + "\r\n" + ex.ToString(),
                        new UTF8Encoding(true));
                }
                catch { }
                throw;
            }
        }

        /// <summary>
        /// 用 UAC 重新启动自己。成功则返回 true（调用方应退出当前实例）；
        /// 用户拒绝 UAC 时返回 false，继续以普通权限运行（可测速，不能切换）。
        /// </summary>
        private static bool TryRelaunchElevated(string[] args)
        {
            try
            {
                var psi = new ProcessStartInfo();
                psi.FileName = Application.ExecutablePath;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;

                if (args != null && args.Length > 0)
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (i > 0) sb.Append(' ');
                        sb.Append('"').Append(args[i]).Append('"');
                    }
                    psi.Arguments = sb.ToString();
                }

                Process.Start(psi);
                return true;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // 用户在 UAC 弹窗点了“否”
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static void SelfTest()
        {
            var sb = new StringBuilder();
            sb.AppendLine("admin=" + AdapterService.IsAdmin());

            foreach (var a in AdapterService.List())
            {
                sb.AppendLine(string.Format("adapter idx={0} alias={1} ipv4={2} gw={3} dns={4} dhcp={5}",
                    a.Index, a.Alias, a.Ipv4, a.Gateway, a.DnsText, a.Dhcp));
            }
            if (!string.IsNullOrEmpty(AdapterService.LastError))
                sb.AppendLine("listError=" + AdapterService.LastError);

            // 只读检查：确认 WMI 写入方法可用（不真正下发）
            sb.AppendLine("wmiMethod=" + AdapterService.CheckWriteMethod());

            int n = 0;
            foreach (var e in DnsPool.All())
            {
                if (!e.Enabled) continue;
                var r = DnsProbe.Measure(e, 800);
                sb.AppendLine(string.Format("{0,-18} {1,-18} avg={2,7} min={3,6} jitter={4,6} succ={5,5} hijack={6,8} score={7,3}",
                    e.Name, e.Address, r.Avg, r.Min, r.Jitter, r.Success, r.Hijack, r.Score));
                n++;
            }

            sb.AppendLine("tested=" + n);
            string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest.txt");
            try
            {
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
            }
            catch
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "dns-selftest.txt"), sb.ToString(), new UTF8Encoding(true));
            }
        }
    }
}