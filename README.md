# DeskBox — Windows 桌面整理 + 自定义小窗

一个轻量的常驻托盘工具：**一键整理桌面**（桌面文件夹移入「文件夹窗格」、普通文件移入「文件窗格」，桌面不再保留；快捷方式留在桌面；可预览、可还原、可审计）+ **多个自定义小窗**（绑定目录、可折叠、支持拖入归档）。

- 技术栈：C# / WPF / .NET 9（`net9.0-windows`）、MVVM（CommunityToolkit.Mvvm）、托盘（Hardcodet.NotifyIcon.Wpf）
- 安全模型：**只移动不删除**；任何删除都进回收站；整理前 Dry-Run 预览；每次整理生成 manifest，支持一键还原

---

## 目录结构

```
DeskBox.sln
.gitignore                       # 忽略 bin/obj/.vs 等构建与本地状态
README.md
src/DeskBox/                     # 主程序（WinExe / WPF）
  App.xaml(.cs)                  # 单实例、托盘菜单、服务装配、主题应用
  app.manifest                   # Per-Monitor V2 高 DPI
  GlobalUsings.cs                # WPF 隐式 using 缺 System.IO，统一补充
  Assets/DeskBox.ico             # 应用图标
  Models/
    AppSettings.cs               # 全局设置模型
    DesktopEntry.cs              # 桌面条目 / 整理计划 / 分类枚举
    ManifestRecord.cs            # 操作清单、整理/还原结果
    WidgetLayout.cs              # 小窗布局与绑定数据
    FileEntry.cs                 # 小窗列表条目、时间分桶枚举
  Services/
    ConfigService.cs             # settings.json / widgets.json 原子读写
    DesktopLocations.cs          # 桌面真实路径 + DesktopClassifier 分类规则
    FileOperationService.cs      # 冲突改名、移动、跨盘回退、递归复制
    DesktopOrganizerService.cs   # 扫描 → 计划 → 执行 → 还原
    ManifestService.cs           # history\manifest-*.json 读写与列举
    RecycleBinService.cs         # 仅回收站删除（Microsoft.VisualBasic.FileIO）
    AutostartService.cs          # HKCU Run 键开机自启
    ShellIconService.cs          # SHGetFileInfo 取系统 Shell 小图标（带缓存）
    ShellService.cs              # 默认程序打开 / 资源管理器定位 / 剪贴板 / 桌面图标重排
    WidgetStoreService.cs        # 小窗仓储与目录创建
    RecentFilesService.cs        # 可选「系统最近」数据源（默认关闭）
    ThemeService.cs              # 浅色/深色/跟随系统
    WidgetWindowManager.cs       # 小窗窗口生命周期与布局保存
    DialogService.cs             # 基于窗口的对话框实现
    IDialogService.cs            # 对话框抽象（ViewModel 不依赖具体窗口）
  ViewModels/
    MainViewModel.cs             # 整理/还原/历史/小窗/设置/退出命令
    OrganizePreviewViewModel.cs  # Dry-Run 预览
    WidgetPanelViewModel.cs      # 小窗：分桶列表、拖入、刷新、持久化
    WidgetFileItemViewModel.cs   # 文件条目命令（打开/定位/复制路径/隐藏/回收站）
    SettingsViewModel.cs         # 设置编辑
    NewWidgetViewModel.cs        # 新建小窗
    ResultViewModel.cs           # 结果摘要与明细
  Views/
    MainWindow.xaml              # 管理主窗（自绘标题栏，关闭=隐藏到托盘）
    WidgetPanelWindow.xaml       # 小窗（无边框、折叠动画、拖入/拖出）
    OrganizePreviewWindow.xaml   # 预览：源 → 目标清单
    ResultWindow.xaml            # 结果：成功/跳过/失败 + 可展开明细
    SettingsWindow.xaml          # 设置
    NewWidgetWindow.xaml         # 新建小窗
    InputDialogWindow.xaml       # 单行输入（重命名）
  Themes/
    Light.xaml / Dark.xaml       # 主题色板（DynamicResource）
    Controls.xaml                # 按钮/输入控件样式
  Converters/Converters.cs       # 可见性等转换器
tests/DeskBox.Tests/             # xunit 单元测试（48 个用例）
```

---

## 服务接口一览

| 接口 | 关键成员 | 职责 |
| --- | --- | --- |
| `IConfigService` | `Settings` `HistoryDirectory` `SaveSettings()` `LoadWidgets()` `SaveWidgets()` | 配置与布局持久化（原子写） |
| `IDesktopLocations` | `GetDesktopDirectories()` | 用户桌面 + 公共桌面真实路径（兼容 OneDrive 重定向） |
| `IDesktopOrganizerService` | `Scan(targets)` `BuildPlan(entries, targets)` `Execute()` `Restore()` `RestoreLeftovers()` | 整理（移入文件夹窗格 / 文件窗格）与还原核心 |
| `IFileOperationService` | `ResolveUniquePath()` `Move()` `CopyInto()` | 同名不覆盖、跨盘复制+回收 |
| `IManifestService` | `Save()` `ListHistory()` `LoadLatest()` `Load()` | 操作清单审计 |
| `IRecycleBinService` | `DeleteFile()` `DeleteDirectory()` | 只进回收站 |
| `IShellIconService` | `GetSmallIcon()` | 系统 Shell 小图标 |
| `IShellService` | `OpenPath()` `RevealInExplorer()` `CopyToClipboard()` `ArrangeDesktopIcons()` | 与资源管理器交互、桌面图标重排 |
| `IAutostartService` | `IsEnabled` `SetEnabled()` | 开机自启 |
| `IWidgetStoreService` | `Widgets` `Create()` `Remove()` `Save()` `CleanupEmptyDirectories()` | 小窗仓储与空目录清理 |
| `IRecentFilesService` | `GetRecentTargets()` | 可选「系统最近」（默认关闭） |
| `IThemeService` | `Apply(ThemeMode)` | 主题切换 |
| `IDialogService` | 预览/结果/设置/新建/确认/输入/选清单 | 隔离 ViewModel 与窗口 |

---

## 编译与运行

前置：.NET 9 SDK（或更高，能编译 `net9.0-windows`）+ Windows 10/11。

```powershell
dotnet restore DeskBox.sln
dotnet build DeskBox.sln -c Debug
dotnet run --project src\DeskBox\DeskBox.csproj
```

也可以在 Visual Studio 中直接打开 `DeskBox.sln`，把 `DeskBox` 设为启动项目后 F5。

## 单元测试

```powershell
dotnet test DeskBox.sln
```

覆盖：分类规则（快捷方式 / 文件类型 / 白名单通配符）、时间分桶阈值、冲突改名、移动/复制、被占用文件归入跳过、跨盘符回退（复制 + 回收，需系统存在第二个盘符，否则自动跳过）、Dry-Run 计划、执行 + manifest、还原（目标缺失跳过、原位置同名不覆盖）、小窗拖入复制/移动、列表隐藏、小窗布局持久化、开机自启注册表读写。

## 发布单 exe（自包含）

```powershell
dotnet publish src\DeskBox\DeskBox.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

产物：`src\DeskBox\bin\Release\net9.0-windows\win-x64\publish\DeskBox.exe`（单文件、开箱即用，目标机无需安装 .NET）。

- 框架依赖（体积小，需目标机装 .NET 9 Desktop Runtime）：
  `dotnet publish src\DeskBox\DeskBox.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true`
- ARM64 把 `-r win-x64` 换成 `-r win-arm64`。

## 发版（打 tag 自动发布）

推送 `v*` 形式的标签即触发 [.github/workflows/release.yml](.github/workflows/release.yml)：跑单元测试 → 打包 win-x64 自包含单文件 → 用 `gh` 创建 Release 并上传 `DeskBox-v<版本>-win-x64.exe` 与 `SHA256SUMS.txt`。

```powershell
git tag v1.0.1
git push origin v1.0.1
```

## 开机自启

设置窗口勾选「开机自启动」即可写入：

```
HKCU\Software\Microsoft\Windows\CurrentVersion\Run
  值名：DeskBox
  值：  "C:\path\to\DeskBox.exe"
```

取消勾选会删除该值。说明：以 `dotnet DeskBox.dll` 方式运行时，写入的是 `dotnet.exe DeskBox.dll` 形式；使用发布后的单 exe 则直接写 exe 路径。

---

## 使用说明

启动后只常驻托盘并恢复已保存的窗格，**不弹出主界面**；需要管理时点托盘图标（或双击托盘/再次运行 exe 唤起）打开管理窗口，关掉管理窗口是隐藏到托盘。

### 整理桌面（移入窗格）

1. 直接点「整理桌面」。程序会自动创建（或复用同名）的「桌面文件夹」「桌面文件」两个窗格，无需选择目标。
2. 点「整理桌面」先弹出 **预览**：列出「将移动 N 项（源 → 目标）」与被跳过项统计，确认后才真正移动。
3. 桌面上的**文件夹移动进文件夹窗格**，**普通文件移动进文件窗格**；移动后**桌面上不再保留**（是移动，不是复制）。
4. 快捷方式（`.lnk` / `.url` / `.pif` / `.appref-ms`）、系统命名空间图标、白名单项、隐藏/系统项、目标窗格目录自身 **永远不动**。

```
桌面\                    桌面文件（窗格，绑定目录）
  a.docx        ──移动──▶  a.docx
  项目A\        ──移动──▶  ...（进「桌面文件夹」窗格的绑定目录）
  微信.lnk      （留在桌面）
```

- 文件窗格默认平铺；可在设置中开启「文件在窗格内再按类型分组」，会生成 `文档/图片/视频…` 子文件夹。
- 同名自动追加 `(1)(2)…`，**绝不覆盖**。
- 被占用 / 无权限的条目按**可恢复错误**归入「跳过」并记录原因（下次整理可重试）；其他异常计入「失败」。
- 跨盘符（窗格目录在另一个盘）移动会回退为「复制 + 源进回收站」，桌面同样不再保留，并在清单中标记。

### 还原 / 审计

- 每次整理写入 `%APPDATA%\DeskBox\history\manifest-YYYYMMDD-HHmmss-fff.json`（每条 source→target 绝对路径 + 状态）。
- 整理与还原结束后会按当前排序方式重排桌面图标、逐列填充空位；即使系统关闭了「自动排列图标」也生效。
- 「还原整理」按清单**逆序**移回原位，并把多次整理残留在窗格中的项目一起还原；没有清单记录的残留项会询问后一并移回桌面；原位置已有同名项时改名为 `xxx (1)`，不会覆盖；目标已被手动移动/删除的条目逐条跳过并说明。
- 「选择清单还原…」可指定任意历史清单；「打开整理历史」直接打开 history 目录。

### 窗格（自定义小窗）

- 主窗「新建」：命名 + 选择/输入绑定目录（不存在会创建）。
- 面板：标题栏拖动，双击折叠/展开，`▾/▸` 按钮折叠，`✕` 仅隐藏到托盘；折叠后所有窗格统一为 220×50 的窄条（悬停自动展开、移出收回，展开时恢复各自拖出来的宽高）。新窗格默认 300×380，展开时拖**右边缘**改宽度、拖**下边缘**改高度、拖**右下角**同时改两者（最小 220×140，最大不超过当前屏幕），尺寸自动记住；缩放手柄只在展开时显示。
- 点任务栏「显示桌面」或按 `Win+D` 时，窗格不会被最小化；系统这时会隐藏普通窗口，所以检测到前台是桌面时窗格会临时置顶保持可见，切回其它程序后自动恢复普通层级（平时不会压住浏览器等窗口）。
- 列表按修改时间分桶 `今天 / 本周 / 更早`，阈值在设置里可调；显示系统图标、名称、大小、时间。
- 单击条目 = 默认程序打开；右键 = **资源管理器原生右键菜单**（和桌面右键一致：打开 / 打开方式 / 发送到 / 重命名 / 删除 / 属性 / 第三方扩展等），菜单底部额外追加「复制路径」「从列表移除（仅隐藏，不删文件）」。
- 标题栏右键 = 打开绑定目录 / 刷新列表 / **附加「系统最近」文件**（每个面板独立开关，默认关闭）/ 隐藏到托盘。
- 把文件或文件夹**拖入**面板 = 按设置复制或移动到绑定目录（同名改名，不会自我嵌套）。
- 从面板**拖出**到桌面/资源管理器 = 标准 `DoDragDrop` 文件拖放。
- 主窗删除窗格时会再问一次「是否把窗格目录一起移入回收站」：选「否」只移除窗格、目录与文件原样保留；选「是」连目录（含其中文件）一起进回收站，可还原。启动时会自动清理 `Documents\DeskBox` 下已无窗格使用且为空的残留目录，有内容的目录一律不动。
- 「从列表移除」记录在小窗布局里，重启后依然隐藏（文件仍在磁盘）。

### 设置项

开机自启、文件窗格内按类型分组、包含公共桌面、跳过隐藏/系统项、分桶阈值、拖入行为（默认移动，可改为复制）、主题（浅色/深色/跟随系统）、面板透明度、永不移动白名单（支持 `*` `?`）。整理目标窗格由程序自动创建/复用，无需手动指定。

---

## 兼容性与健壮性

- **多显示器 / 高 DPI**：manifest 声明 PerMonitorV2，窗格尺寸与位置按 DIP 计算。分辨率切换、缩放调整、显示器拔插后会重新适配，把窗格收回当前虚拟屏幕内（显示设置事件合并处理，避免抖动）。
- **跨机器恢复布局**：`widgets.json` 中记录的宽高会先收敛到当前屏幕范围再套用，避免从大屏换到小屏后窗格跑到屏幕外。
- **全局异常兜底**：UI 线程未处理异常会写日志并弹提示（程序继续运行；5 秒内连续出错则提示后退出）；后台线程与未观察的任务异常同样记录，不会静默消失。
- **日志**：`%APPDATA%\DeskBox\logs\deskbox-yyyyMMdd.log`，自动保留最近 14 天。
- **桌面图标重排**：先检测桌面「自动排列图标」状态——开启时交给资源管理器，不强行写坐标；关闭时按现有顺序紧凑填充，写入后抽查坐标，未生效会记录到日志。
- **删除**：统一走回收站，不做永久删除。

## 数据文件

| 路径 | 内容 |
| --- | --- |
| `%APPDATA%\DeskBox\settings.json` | 全局设置（首次运行自动生成默认值） |
| `%APPDATA%\DeskBox\widgets.json` | 每个小窗的位置/尺寸/折叠状态/绑定目录/隐藏项 |
| `%APPDATA%\DeskBox\history\manifest-*.json` | 整理操作清单（审计 + 还原） |
| `%APPDATA%\DeskBox\logs\deskbox-*.log` | 运行日志（全局异常、桌面重排结果等，保留 14 天） |

---

## 里程碑实现顺序（均已实现，可独立验证）

1. **骨架**：单实例（Mutex + named event 唤起）、托盘菜单、主窗、`settings.json`、Per-Monitor V2 DPI。
2. **模块 A**：扫描分类 → 选择目标窗格 → Dry-Run 预览 → 执行移动（移入文件夹窗格 / 文件窗格） → manifest → 一键还原（单元测试覆盖）。
3. **模块 B**：可折叠小窗 + 绑定目录 + 时间分桶 + 单击打开 + FileSystemWatcher 自动刷新。
4. **面板增强**：拖入归档 / 拖出导出、右键菜单、多面板与布局持久化。
5. **收尾**：设置窗 + 开机自启 + 主题/透明度 + 单文件发布。

## 已知边界

- 只整理文件系统条目；桌面上的「系统命名空间图标」（此电脑、回收站等）本身不在 `FileSystemInfo` 枚举范围内，因此天然不会被移动。
- OneDrive 桌面通过 `SpecialFolder.DesktopDirectory` 自动适配。
- 「系统最近」数据源通过 `WScript.Shell` 解析 `%APPDATA%\Microsoft\Windows\Recent` 下的 `.lnk` 目标，默认关闭。
