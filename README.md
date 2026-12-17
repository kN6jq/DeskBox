# DeskBox — Windows 桌面格子整理工具

一个轻量的常驻托盘工具：**一键整理桌面**——把桌面上的文件按类型收进桌面下的分类目录（文档 / 图片 / 视频 / 音频 / 压缩包 / 程序 / 文件夹 / 其他），并在桌面层生成对应的**文件列表格子**（类似腾讯桌面整理的格子窗口）。文件仍然属于桌面（跟随 OneDrive 桌面重定向），快捷方式始终保留在桌面；支持 Dry-Run 预览、一键还原、操作清单审计。

- 技术栈：C# / WPF / .NET 9（`net9.0-windows`）、MVVM（CommunityToolkit.Mvvm）、托盘（Hardcodet.NotifyIcon.Wpf）
- 安全模型：**只移动不删除**；任何删除都进回收站；整理前 Dry-Run 预览；每次整理生成 manifest，支持一键还原
- 格子特性：贴在桌面层（应用窗口自然盖住格子、不压应用）、不占任务栏、不进 Alt+Tab / Win+Tab、可拖动/缩放/折叠、列表视图、拖入归档、拖出导出、原生右键菜单

---

## 目录结构

```
DeskBox.sln
README.md
src/DeskBox/                     # 主程序（WinExe / WPF）
  App.xaml(.cs)                  # 单实例、托盘菜单、服务装配、主题应用
  app.manifest                   # Per-Monitor V2 高 DPI
  GlobalUsings.cs
  Assets/DeskBox.ico
  Models/
    AppSettings.cs               # 全局设置（含收纳根目录）
    DesktopEntry.cs              # 桌面条目 / 整理计划 / 分类枚举
    ManifestRecord.cs            # 操作清单（RootDirectory + 旧格式兼容）
    WidgetLayout.cs              # 格子布局（分类 / 排序 / 位置 / 折叠 / 隐藏项）
    FileEntry.cs                 # 格子列表条目
  Services/
    ConfigService.cs             # settings.json / widgets.json 原子读写
    DesktopGridLayout.cs         # 收纳根目录与分类目录布局、默认根目录隐藏
    DesktopLocations.cs          # 桌面真实路径 + DesktopClassifier 分类规则
    FileOperationService.cs      # 冲突改名、移动、跨盘回退、递归复制
    DesktopOrganizerService.cs   # 扫描 → 分类计划 → 执行 → 还原
    ManifestService.cs           # history\manifest-*.json 读写与列举
    RecycleBinService.cs         # 仅回收站删除
    AutostartService.cs          # HKCU Run 键开机自启
    ShellIconService.cs          # SHGetFileInfo 取系统 Shell 图标（带缓存）
    ShellService.cs              # 默认程序打开 / 打开目录 / 剪贴板 / 桌面图标重排
    WidgetStoreService.cs        # 格子仓储与目录创建
    DesktopContextMenuService.cs # 桌面右键菜单注册（HKCU）
    DesktopAutoOrganizeService.cs# 桌面新文件自动归类监听
    GridSnapRules.cs             # 格子拖动吸附与重叠避让规则
    ThemeService.cs              # 浅色/深色/跟随系统
    WidgetWindowManager.cs       # 格子窗口生命周期、桌面层 z 序、布局保存
    DialogService.cs / IDialogService.cs
  ViewModels/
    MainViewModel.cs             # 整理/还原/历史/格子管理/设置/退出
    OrganizePreviewViewModel.cs  # Dry-Run 预览
    WidgetPanelViewModel.cs      # 格子：文件列表、排序、拖入、刷新、持久化
    WidgetFileItemViewModel.cs   # 文件条目（选中/打开/复制路径/从格子隐藏）
    SettingsViewModel.cs         # 设置编辑（含收纳根目录选择）
    NewWidgetViewModel.cs        # 新建自定义格子
    ResultViewModel.cs           # 结果摘要与明细
  Views/
    MainWindow.xaml              # 管理主窗（关闭=隐藏到托盘）
    WidgetPanelWindow.xaml       # 桌面格子（文件列表、折叠、拖入/拖出、缩放）
    OrganizePreviewWindow.xaml   # 预览：源 → 目标清单
    ResultWindow.xaml            # 结果明细
    SettingsWindow.xaml          # 设置
    NewWidgetWindow.xaml         # 新建自定义格子
    InputDialogWindow.xaml       # 单行输入（重命名）
  Themes/                        # Light.xaml / Dark.xaml / Controls.xaml
  Converters/Converters.cs
```

---

## 收纳目录与格子模型

```
桌面\DeskBox\                    ← 收纳根目录（默认隐藏 + 系统属性，不占桌面图标）
  文档\  图片\  视频\  音频\  压缩包\  程序\  文件夹\  其他\
```

- 整理时：文件夹 → `文件夹\`；普通文件按扩展名 → 对应分类目录；快捷方式（`.lnk` / `.url` / `.pif` / `.appref-ms`）、`desktop.ini`、隐藏/系统项、白名单项、收纳根目录自身 **永远不动**。
- 每个收到文件的分类会自动创建/复用对应格子（标题 = 分类名，绑定目录 = `桌面\DeskBox\<分类>`）；格子首次创建按网格排开。
- 收纳根目录可在设置中修改；留空使用默认 `桌面\DeskBox`。
- 旧版本（≤1.2.x）创建的窗格/自定义目录会原样保留并作为自定义格子显示，不会动旧文件；旧 manifest 仍可还原。

---

## 编译与运行

前置：.NET 9 SDK（或更高）+ Windows 10/11。

```powershell
dotnet restore DeskBox.sln
dotnet build DeskBox.sln -c Debug
dotnet run --project src\DeskBox\DeskBox.csproj
```

## 发布单 exe（自包含）

```powershell
dotnet publish src\DeskBox\DeskBox.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

产物：`src\DeskBox\bin\Release\net9.0-windows\win-x64\publish\DeskBox.exe`。ARM64 把 `-r win-x64` 换成 `-r win-arm64`。

## 发版（打 tag 自动发布）

推送 `v*` 标签触发 `.github/workflows/release.yml`：打包 win-x64 自包含单文件 → `gh` 创建 Release 并上传 exe 与 `SHA256SUMS.txt`。

---

## 使用说明

启动后只常驻托盘并恢复已保存的格子（不抢焦点、不弹主界面）；点托盘图标/双击托盘/再次运行 exe 唤起管理窗口，关闭管理窗口是隐藏到托盘。

### 整理桌面

1. 点「整理桌面」→ 先弹出**预览**（源 → 目标清单 + 跳过项统计），确认后才移动。
2. 文件按类型移入 `桌面\DeskBox\<分类>`，桌面根目录不再保留散落文件；快捷方式保留。
3. 自动为有内容的分类创建/复用格子并显示在桌面。
4. 同名自动追加 `(1)(2)…`，绝不覆盖；被占用/无权限归入「跳过」并记录原因；跨盘回退「复制 + 源进回收站」。
5. 整理后重排桌面图标，填补文件被移走留下的空位。

### 还原 / 审计

- 每次整理写入 `%APPDATA%\DeskBox\history\manifest-YYYYMMDD-HHmmss-fff.json`。
- 「还原整理」按清单逆序移回桌面原位，并合并多次整理的同范围清单；清单外残留在格子目录中的项目会询问后一并移回桌面；原位置同名改名 `xxx (1)` 不覆盖；目标已被手动移动/删除的条目跳过并说明。
- 「选择清单还原…」可指定任意历史清单；「整理历史」打开 history 目录。

### 桌面格子

- 列表视图：小图标 + 名称 + 大小/文件夹 + 修改时间；单击选中、双击打开；右键 = 资源管理器原生菜单（打开/打开方式/发送到/重命名/删除/属性等）+「复制路径」「从格子移除（仅隐藏，不删文件）」。
- 拖入格子 = 按设置移动/复制到绑定目录（同名改名，防自我嵌套）；从格子拖出 = 标准文件拖放。
- 标题栏拖动、双击折叠/展开、`▾/▸` 折叠、`✕` 隐藏到托盘；折叠统一 220×50 窄条，悬停临时展开（不改变持久化的折叠意图）；拖右/下/右下角缩放并记住尺寸。
- 标题栏右键：打开绑定目录 / 刷新 / 按名称·修改时间·大小排序 / 隐藏到托盘。
- 格子始终处于**桌面层**：插在所有可见应用窗口之后、桌面之上，应用窗口自然盖住格子，未被遮挡的桌面区域仍可见；只有 Win+D / 显示桌面（无可见应用窗口）时才临时置顶保持可见。前台是格子自身时保持现状。
- 格子带 `WS_EX_TOOLWINDOW` 扩展样式且不占任务栏，不出现在 Alt+Tab / Win+Tab。
- 主窗「新建」可创建自定义格子（绑定任意目录）；删除格子时会询问是否把目录一起移入回收站（选「否」只移除格子）。

### 桌面右键菜单入口

启动时在 `HKCU\Software\Classes\DesktopBackground\Shell\DeskBox` 注册「DeskBox 桌面整理」级联菜单（设置里可关闭）：

- **一键整理桌面** → `DeskBox.exe --organize`
- **还原整理** → `DeskBox.exe --restore`
- **打开管理窗口** → `DeskBox.exe --show`

再次运行 exe 带参数时通过命名事件把命令转交给已运行的单实例，不会重复启动。

### 新文件自动归类

设置里开启「新文件自动归类到对应格子（快捷方式除外）」（默认关闭）：监听桌面根目录的新建/重命名事件，延迟约 0.8 秒（避免文件还在写入）后按同一套规则移入分类目录，并确保对应分类格子存在（新建时显示，已隐藏的格子不会被强行弹出）。快捷方式、`desktop.ini`、隐藏/系统项、白名单、收纳根目录自身不处理；被占用时稍后重试一次。

### 格子多选与批量操作

- 单击选中；`Ctrl+单击` 切换选中；`Shift+单击` 连续范围选择；在空白处按住左键拖动可**框选**（按住 `Ctrl` 框选为追加）；点空白处取消选择。
- `Ctrl+A` 全选、`Esc` 取消选择、`Delete` 批量删除到回收站（会先确认一次）。
- 拖动任一选中项可把整个多选集合一起拖出到桌面/资源管理器。
- 多选状态下右键弹出批量菜单：打开选中项 / 复制路径（每行一个）/ 从格子移除（不删文件）/ 删除到回收站；单选时仍是资源管理器原生右键菜单。

### 格子吸附避让

拖动格子标题栏结束后自动应用：靠近屏幕边缘 12px 内吸附；靠近其它格子边缘 12px 内对齐/贴边；若仍与其它格子重叠，则沿移动距离最小的方向推开并留 8px 间距，结果收敛在当前虚拟屏幕内。

### 失败项一键重试

整理结果窗口在存在「已跳过 / 失败」条目时显示「重试失败项 (N)」按钮：点击后对这批条目重新执行移动（例如解锁被占用的文件后），生成新的操作清单并再次展示结果，可反复重试直到成功或用户关闭。

### 设置项

开机自启、桌面右键菜单入口、收纳根目录（默认 `桌面\DeskBox`）、包含公共桌面、跳过隐藏/系统项、新文件自动归类、拖入行为（默认移动，可改复制）、主题、格子不透明度、永不移动白名单（支持 `*` `?`）。

---

## 兼容性与健壮性

- **多显示器 / 高 DPI**：manifest 声明 PerMonitorV2；分辨率/缩放/显示器变化后把格子收回当前虚拟屏幕内（事件合并防抖）。
- **全局异常兜底**：UI 线程异常写日志并提示（5 秒内连续出错则退出）；后台线程与未观察任务异常记录日志。
- **日志**：`%APPDATA%\DeskBox\logs\deskbox-yyyyMMdd.log`，保留最近 14 天。
- **Win+D 最小化竞态**：格子被最小化后立即还原并定时重试，避免个别格子被系统批量最小化留在最小化态。
- **删除**：统一走回收站，不做永久删除。

## 数据文件

| 路径 | 内容 |
| --- | --- |
| `%APPDATA%\DeskBox\settings.json` | 全局设置（含 `OrganizeRootDirectory`） |
| `%APPDATA%\DeskBox\widgets.json` | 每个格子的位置/尺寸/折叠/绑定目录/分类/排序/隐藏项 |
| `%APPDATA%\DeskBox\history\manifest-*.json` | 整理操作清单（新格式记录 `RootDirectory`，兼容旧格式） |
| `%APPDATA%\DeskBox\logs\deskbox-*.log` | 运行日志 |

## 已知边界 / 后续可做

- 只整理文件系统条目；系统命名空间图标（此电脑、回收站等）不在枚举范围内，天然不动。
- OneDrive 桌面通过 `SpecialFolder.DesktopDirectory` 自动适配；默认收纳根目录 `桌面\DeskBox` 设置隐藏 + 系统属性。
- 旧数据迁移由用户自行处理：旧 `Documents\DeskBox` 数据不会被自动移动或删除，需要时手动把旧格子目录/文件迁到新目录即可。
