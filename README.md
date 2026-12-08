# 灵岳工具箱 · LingYue Toolbox

一个 Windows 桌面小工具箱：单个 exe，深色界面，模块化外壳 + 插件式功能页。目前内置 14 个模块：DNS 管理、网络诊断、网速测试、网络监控（含任务栏网速条）、处理器/显卡/显示器/磁盘/电池/本机配置、内存清理、软件清理、万年历。

![platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-lightgrey)
![dotnet](https://img.shields.io/badge/.NET%20Framework-4.8-blue)
![license](https://img.shields.io/badge/license-MIT-green)
![release](https://img.shields.io/github/v/release/lingyue66/lingyue-toolbox?style=flat-square)

## 下载

| 版本 | 文件 | 说明 |
|---|---|---|
| **安装包** | `LingYue-Toolbox-Setup-2.3.6.exe` | 向导安装，含开始菜单、桌面快捷方式（默认勾选）、可选开机自启、标准卸载 |
| **绿色版** | `LingYue-Toolbox-2.3.6-portable.exe` | 单文件约 90 KB，双击即用，不写入安装记录 |

到 [Releases](https://github.com/lingyue66/lingyue-toolbox/releases/latest) 下载；校验值见同页 `SHA256SUMS.txt`。

> 程序未做代码签名，首次运行可能出现 SmartScreen 提示，选「仍要运行」即可。

## 它解决什么

日常修电脑、调网络，常要来回开好几个小工具。这里把它们收进一个窗口：

**网络**

- **DNS 管家** —— 实测每个公开 DNS 的真实解析延迟、抖动、成功率与劫持情况，一键切换系统主备 DNS，切换前自动备份、可随时恢复
- **网络诊断** —— 网关/公网延迟与丢包、DNS 解析耗时、链路体检结论
- **网速测试** —— 延迟 + 单线程 8MB 下载测速，多镜像自动降级
- **网络监控** —— 实时速率（每秒采样）、60 秒滚动曲线、按日流量统计；任务栏网速条可选屏幕左下角/托盘左侧、逐像素透明背景

**硬件信息**

- **处理器信息** —— 型号、核心线程、频率、L2/L3 缓存、实时占用率
- **显卡信息** —— 驱动版本日期、显存（注册表 QWORD 读取）、当前输出模式
- **显示器检测** —— 分辨率、DPI 缩放、EDID 厂商/型号/对角尺寸/生产年周/序列号
- **磁盘检测** —— 型号容量接口介质、NVMe 判固态、4K 对齐、SMART、卷剩余空间
- **电池信息** —— 设计容量与满充容量（损耗率）、循环次数、充放电状态
- **本机配置** —— CPU、内存、显卡、磁盘、开机时长、网卡参数一览

**清理维护**

- **内存清理** —— 释放进程工作集，一键 / 深度两档
- **软件清理** —— 已装软件列表、调用官方卸载器、孤儿注册表条目与残留扫描（文件夹进回收站、注册表先导出备份再删）

**日历**

- **万年历** —— 农历、干支生肖、公历农历节日，月视图；数据覆盖 1900–3000 年，经春节锚点校验

## 技术选型

| 项目 | 选择 |
|---|---|
| 语言 | C# 5（.NET Framework 4.8，Windows 自带，无需装运行时） |
| 界面 | WinForms 自绘深色主题 |
| 构建 | 系统自带 `csc.exe`，无 NuGet、无 MSBuild |
| 安装包 | Inno Setup 6 |
| 体积 | 主程序约 90 KB，安装包约 2 MB |

选这套的原因：目标机器上什么都不用装，双击就能跑；源码全部可见，改一行就能重出包。

## 构建

```powershell
# 只编译出 exe / 安装包
powershell -ExecutionPolicy Bypass -File src\build.ps1

# 一键发布：同步版本号 → 编译 → 校验 → 提交推送 → 建 Release 传资产
powershell -ExecutionPolicy Bypass -File src\release.ps1 -Version 2.4.1 -Notes "更新说明"
```

产物在 `dist\`：

- `LingYue-Toolbox-2.3.6-portable.exe` —— 绿色单文件
- `灵岳工具箱-Setup-x.y.z.exe` —— 安装包（需本机装有 Inno Setup 6 并配置 `src\build.ps1` 里的 `ISCC.exe` 路径；未装则只出 exe）

## 目录结构

```
src/
├─ Program.cs            入口：自检 / 自提权 / 消息过滤器注册
├─ ToolboxForm.cs        工具箱外壳：导航 + 内容区，只认识模块注册表
├─ Modules.cs            模块注册表（新增一行即多一个功能页）+ 关于页
├─ Theme.cs              统一色板与字体
├─ DarkScrollBar.cs      自绘深色滚动条（箭头 / 滑块 / 轨道）
├─ WheelRouter.cs        悬停即滚的滚轮路由
├─ DnsModuleControl.cs   DNS 管家模块
├─ DnsPool.cs            DNS 候选池
├─ DnsPacket.cs          DNS 报文构造与解析
├─ DnsProbe.cs           测速与评分
├─ AdapterService.cs     网卡读取、DNS 写入、备份恢复
├─ NetDiagControl.cs     网络诊断模块
├─ SysInfoControl.cs     本机配置模块
├─ MemoryCleanControl.cs 内存清理模块
├─ UninstallControl.cs   软件清理模块
├─ AppPaths.cs           数据目录（%LOCALAPPDATA%\DNSSwitcher）
├─ app.manifest          asInvoker + DPI 感知
├─ installer.iss         Inno Setup 安装脚本
└─ build.ps1             一键编译
```

## 加一个新模块

1. 新建 `XxxControl.cs`，继承 `UserControl` 并实现 `IToolboxModule.Relayout()`
2. 在 `Modules.cs` 的 `ModuleRegistry.All()` 里加一行：

```csharp
new ModuleDef("网络诊断", "延迟丢包与解析实测", delegate { return new NetDiagControl(); }),
```

3. 运行 `src\build.ps1`

左侧导航、选中样式、页面切换、滚动条全部自动生效，主窗口代码不用改。

## 命令行

```
灵岳工具箱.exe --module 网络诊断      # 直达某个模块
灵岳工具箱.exe --selftest             # 无头自检，输出 selftest.txt
灵岳工具箱.exe --no-elevate           # 跳过自提权（调试用）
```

## 说明与边界

- 程序以 `asInvoker` 启动，检测到非管理员会用 `runas` 重启自己；拒绝 UAC 时以普通权限运行（可测速，不能改 DNS）
- 数据全部本地：备份与自定义 DNS 池在 `%LOCALAPPDATA%\DNSSwitcher`，不联网上报
- 注册表清理只做「孤儿卸载条目」（卸载程序与安装目录都不存在），不做全盘注册表瘦身；删除前逐项导出 `.reg` 备份
- 目录删除一律进回收站
- exe 未做代码签名，首次运行可能出现 SmartScreen 提示

## 许可

MIT，见 [LICENSE](LICENSE)。

第三方说明：安装包使用 Inno Setup 编译；界面字体为系统自带的 Microsoft YaHei UI。