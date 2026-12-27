# AGENTS.md

面向在本仓库工作的 AI 编码代理与协作者的项目约定。巨应壁纸3 **本地版**（基于开源 v3.1.5 改造）：C# WPF（net462，x64 专用）**原生界面**，已移除 WebView2 前端、在线社区与下载管理模块。

## 架构

- `Client/UI/ShellWindow.xaml(.cs)`：Win11 原生窗口主壳（系统标题栏 + 原生右上角控件 + DWM 圆角；`DwmHelper`）。左侧为**分类 tab**（全部 / 列表 / 图片 / 视频 / 动图 / 网页）与设置/关于入口，右侧为页面宿主 + 底部播放条。
- `Client/UI/Views/`
  - `LocalWallpapersView`：本地壁纸分类网格（搜索、播放/多屏应用、设置、编辑、打开目录、删除、拖拽导入、新建）
  - `SettingsView`：常规（语言/开机启动/启动隐藏）、壁纸（保存目录/遮挡行为/遮挡忽略/默认播放器）、外观（明暗 + 12 套主题色）
  - `AboutView`：版本、源码/日志入口、软件更新（正式/预览通道，检测/下载/安装/取消；商店版跳转商店）
- `Client/UI/Dialogs/`
  - `WallpaperEditDialog`：创建/编辑壁纸与播放列表（本地文件选择/拖拽 → 自动识别类型 → 生成封面）
  - `SelectWallpaperDialog`：播放列表选壁纸，**支持弹窗内「新建壁纸」**（导入新文件创建并自动勾选加入列表）
  - `WallpaperSettingDialog`：按壁纸类型显示参数（时长/播放模式/硬解/拉伸/契合度/保留壁纸等）
- `Client/UI/Controls/PlayerBar.xaml(.cs)`：底部播放控制条（当前播放、进度、暂停/继续、停止、列表上下切换、音量/音源）
- `Client/UI/ThemePalette.cs` + `UI/Styles/Palette.xaml` + `UI/Styles/Native.xaml`：调色板（12 套主题色 × 明暗）与控件样式；`UI/Styles/Palette.xaml` 为默认深色 Zinc，运行时会整体替换
- `Client/UI/CoverHelper.cs`：封面加载（WPF 无法解码的 webp/avif 返回 null 由界面显示占位块）、视频封面（mpv 首帧截图）、播放列表 2×2 拼图封面、WPF 绘制占位封面
- `Client/Apps/NativeApi.cs`：原生 UI 直接调用的业务门面（复用 `WallpaperApi` / `Configer` / `UpdateService` / `DownloadService`，不再经 JSON/URL/Base64 桥接）
- `Client/Assets/Languages/*.json`：23 种语言。已合并原前端 `dictionaries/*.json`（键形如 `local.create_wallpaper`），新增键需同步到全部语言（缺失回退英文）
- `WallpaperCore/`、`Player.*/`、`Client/Apps/{Configs,UpdateService,DownloadService}.cs`、`Client/Libs/` 等核心层保持原样

## 构建与运行

- 调试：`dotnet build src/giantapp-wallpaper-client/Client/Client.csproj -c Debug -p:Platform=x64`，运行 `Client/bin/x64/Debug/net462/LiveWallpaper3.exe`
- 打包：**唯一入口是 `powershell -File src/build/compile.ps1`**（mpv → dotnet publish → Inno Setup），脚本内每步校验退出码与产物完整性，失败即非零退出。`-SkipFrontend` 仅为兼容旧命令保留，无作用
- 商店包（MSIX）：`src/build/compile-store.ps1`，经 `Client.App/Client.App.wapproj` 构建 `.msixupload`；规则见 `docs/1.开发.md`
- 临时/验证产物一律放系统 Temp，**绝不放 `src/build/publish`**（Inno 递归打包该目录）

## 版本与发布

- 版本号：`Client/Client.csproj` 的 `<Version>`（语义版本，source of truth）+ `Client/App/Package.appxmanifest` 的 `Identity Version`（数值四段）
- 应用内更新检测：`Client/Apps/UpdateService.cs`，启动 10 秒后自动检查 + 关于页手动检查；商店版检查更新 = 打开商店详情页
- 远端：`github`、`gitee`、`gitcode` 三端；未获用户指示时不要擅自 push/发布

## 提交纪律

- **慎用 `git add -A`**：会把未提交的无关改动一并扫进提交；逐个文件 add 或提交前 `git diff --cached` 确认
- 构建/打包产物不入库：`Assets/Players/Mpv`、`bin`、`src/build/dist`、`src/build/publish` 均已 ignore

## 已知坑

- 仅支持 64 位：所有 csproj 已强制 `PlatformTarget=x64`，不要移除
- mpv 依赖随包 `vulkan-1.dll`（`download-mpv.ps1` 自动补齐，打包校验不可移除）；不要用管道 `| Select-Object -First 1` 校验 PowerShell 中 mpv 退出码
- 单实例命名管道：Debug 构建因 `App.xaml.cs` / `AppService.cs` 的 `#define DEBUG_LOCAL` 允许无参启动新实例；正式包会转发给已运行实例
- 社区登录等原 WebView 相关逻辑已随社区模块整体移除（`ApiObject`、`ShellApiObject`、`CommunityNavWindow`、WebView2 包引用均已删除）
- WPF 主题：`ThemePalette.Apply` 通过替换 `MergedDictionaries` 中带 `NativeThemePaletteMarker` 的字典生效，样式里颜色必须用 `DynamicResource`
