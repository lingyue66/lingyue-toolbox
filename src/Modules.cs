using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace DnsKeeper
{
    /// <summary>
    /// 模块统一接口：外壳在窗口尺寸变化后主动调用 Relayout()，
    /// 保证模块内部布局跟着铺满，而不是依赖各自 OnResize 的时序。
    /// </summary>
    public interface IToolboxModule
    {
        void Relayout();
    }

    /// <summary>一个模块的声明：分组、标题、副标题、构造函数。</summary>
    public class ModuleDef
    {
        public string Group;
        public string Title;
        public string Subtitle;
        public Func<Control> Create;

        public ModuleDef(string group, string title, string subtitle, Func<Control> create)
        {
            Group = group;
            Title = title;
            Subtitle = subtitle;
            Create = create;
        }

        public override string ToString()
        {
            return Title;
        }
    }

    /// <summary>
    /// 模块注册表。新增功能只需两步：
    /// 1) 新建一个 UserControl；2) 在 All() 里加一行（带上分组名）。
    /// 分组顺序以出现先后为准，同组相邻的会自动归到同一分组标题下。
    /// </summary>
    public static class ModuleRegistry
    {
        public static List<ModuleDef> All()
        {
            return new List<ModuleDef>
            {
                new ModuleDef("网络", "DNS 管家", "测速与一键切换",
                    delegate { return new DnsModuleControl(); }),
                new ModuleDef("网络", "网络诊断", "延迟丢包与解析实测",
                    delegate { return new NetDiagControl(); }),
                new ModuleDef("网络", "网速测试", "下载速率与延迟",
                    delegate { return new SpeedTestControl(); }),
                new ModuleDef("网络", "网络监控", "实时速率与流量统计",
                    delegate { return new NetMonitorControl(); }),
                new ModuleDef("硬件信息", "处理器信息", "CPU 规格与占用",
                    delegate { return new CpuInfoControl(); }),
                new ModuleDef("硬件信息", "显卡信息", "GPU 驱动与显存",
                    delegate { return new GpuInfoControl(); }),
                new ModuleDef("硬件信息", "显示器检测", "分辨率 DPI 与 EDID",
                    delegate { return new DisplayInfoControl(); }),
                new ModuleDef("硬件信息", "磁盘检测", "固态与分区健康",
                    delegate { return new DiskInfoControl(); }),
                new ModuleDef("硬件信息", "电池信息", "容量损耗与循环",
                    delegate { return new BatteryInfoControl(); }),
                new ModuleDef("硬件信息", "本机配置", "CPU 内存磁盘一览",
                    delegate { return new SysInfoControl(); }),
                new ModuleDef("清理维护", "内存清理", "释放进程工作集",
                    delegate { return new MemoryCleanControl(); }),
                new ModuleDef("清理维护", "软件清理", "卸载与残留清理",
                    delegate { return new UninstallControl(); }),
                new ModuleDef("日历", "万年历", "农历节气与节日",
                    delegate { return new CalendarControl(); }),
                new ModuleDef("", "关于", "版本与数据目录",
                    delegate { return new AboutControl(); }),
            };
        }
    }

    /// <summary>关于页。</summary>
    public class AboutControl : UserControl
    {
        public AboutControl()
        {
            BackColor = Theme.Bg;
            Font = Theme.Body;

            var title = Theme.Label("灵岳工具箱", Theme.Title, Theme.Text, 28, 26);
            Controls.Add(title);

            var ver = Theme.Label("版本 2.7.2  ·  Windows 10/11  ·  .NET Framework 4.8", Theme.Small, Theme.Sub, 30, 64);
            Controls.Add(ver);

            var line = new Panel();
            line.BackColor = Theme.Line;
            line.SetBounds(28, 94, 520, 1);
            Controls.Add(line);

            var intro = new Label();
            intro.Text = "一个本地工具箱：所有模块都在本机运行，不联网上报任何数据。\n" +
                         "当前内置「DNS 管家」，后续模块会出现在左侧导航里。";
            intro.Font = Theme.Body;
            intro.ForeColor = Theme.Text;
            intro.AutoSize = true;
            intro.MaximumSize = new Size(560, 0);
            intro.Location = new Point(28, 112);
            Controls.Add(intro);

            var pathTitle = Theme.Label("数据目录", Theme.Bold, Theme.Sub, 28, 190);
            Controls.Add(pathTitle);

            var pathBox = new TextBox();
            pathBox.ReadOnly = true;
            pathBox.BorderStyle = BorderStyle.FixedSingle;
            pathBox.BackColor = Theme.Panel2;
            pathBox.ForeColor = Theme.Text;
            pathBox.Font = Theme.Mono;
            pathBox.Text = AppPaths.Root;
            pathBox.SetBounds(28, 214, 520, 24);
            Controls.Add(pathBox);

            var openData = Theme.Button("打开数据目录", 28, 252, 110, false, false);
            openData.Click += delegate { OpenDir(AppPaths.Root); };
            Controls.Add(openData);

            var openBackup = Theme.Button("打开备份目录", 146, 252, 110, false, false);
            openBackup.Click += delegate { OpenDir(AppPaths.BackupDir); };
            Controls.Add(openBackup);

            var extTitle = Theme.Label("扩展一个模块", Theme.Bold, Theme.Sub, 28, 320);
            Controls.Add(extTitle);

            var ext = new Label();
            ext.Text = "新建一个 UserControl，然后在 ModuleRegistry.All() 里加一行即可，\n" +
                       "左侧导航和界面切换会自动出现，不需要改主窗口代码。";
            ext.Font = Theme.Body;
            ext.ForeColor = Theme.Sub;
            ext.AutoSize = true;
            ext.MaximumSize = new Size(560, 0);
            ext.Location = new Point(28, 344);
            Controls.Add(ext);
        }

        private static void OpenDir(string dir)
        {
            try { Process.Start("explorer.exe", "\"" + dir + "\""); }
            catch (Exception ex)
            {
                MessageBox.Show("打开目录失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}