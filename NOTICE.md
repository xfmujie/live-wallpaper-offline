# NOTICE / 修改声明

本项目（**live-wallpaper-offline**，下称「本衍生作品」）是基于以下开源项目修改的衍生作品：

- 原项目：巨应壁纸 Ⅲ（Giantapp Wallpaper 3）
- 原作者：巨应君 | GiantappMan（<https://github.com/GiantappMan>，提交署名 DaZiYuan）
- 原仓库：<https://github.com/GiantappMan/livewallpaper>
- 基准版本：v3.1.5-alpha.3（提交 `7a430f7`，分支 `v3.x`）
- 原项目许可证：GPL-2.0（`LICENSE.GPL`）与 LGPL-2.1（`LICENSE.LGPL`）

## 修改声明（GPL-2.0 第 2(a) 条）

- 修改日期：2026-12-27
- 本衍生作品相对原项目的主要修改：

1. **移除在线社区与下载管理模块**：删除 WebView2 界面宿主（`ShellWindow` 中的 WebView2 逻辑、社区导航窗口、`ApiObject` / `ShellApiObject` 桥接层）、旧 Next.js 前端（原 `src/giantapp-wallpaper-ui-3_0`）及 bun 开发脚本；移除 Microsoft.Web.WebView2 与 WebView2 运行时安装包引用。
2. **新增原生 C# WPF 界面**：Win11 原生窗口（系统标题栏、原生右上角控件、DWM 圆角，见 `Client/UI/DwmHelper.cs`）；本地壁纸 / 设置 / 关于页面（`Client/UI/Views/`）；壁纸编辑、选择壁纸、壁纸参数弹窗（`Client/UI/Dialogs/`）；底部播放控制条（`Client/UI/Controls/PlayerBar`）；主题调色板（12 套主题色 × 明暗）与封面生成工具（`ThemePalette.cs`、`CoverHelper.cs`）；业务门面 `Client/Apps/NativeApi.cs` 直接调用原 `WallpaperCore` 与现有服务。
3. **侧栏改为分类 tab**：左侧导航不再显示社区 / 下载，改为「全部 / 列表 / 图片 / 视频 / 动图 / 网页」分类（带数量），每类只展示对应类型壁纸。
4. **播放列表支持弹窗内新建壁纸**：`SelectWallpaperDialog` 新增「新建壁纸」按钮，可在选择壁纸弹窗内直接导入新文件创建壁纸，创建后自动勾选加入播放列表。
5. **资源与构建调整**：原前端 23 种语言字典合并进 `Client/Assets/Languages/*.json`；`compile.ps1` / `compile-store.ps1` 移除前端构建步骤；新增绿色版打包说明与 `THIRD-PARTY-NOTICES.md`。

除上述修改外，原项目其余代码与资源的版权仍归原作者及贡献者所有。

## 许可证声明

- 依据 GPL-2.0 第 2 条，本衍生作品整体按 **GNU General Public License v2.0（GPL-2.0-only）** 发布，全文见 [`LICENSE.GPL`](./LICENSE.GPL)。
- 原仓库同时包含 `LICENSE.LGPL`（LGPL-2.1），但原仓库未逐文件标明各模块的许可范围。本衍生作品按最严格的 **GPL-2.0** 整体分发，并原样保留 [`LICENSE.LGPL`](./LICENSE.LGPL)。
- 本衍生作品不提供任何明示或默示担保（详见 GPL-2.0 第 11、12 条）。
- 第三方组件及其许可证见 [`THIRD-PARTY-NOTICES.md`](./THIRD-PARTY-NOTICES.md)。

## 非官方声明与商标

- 本衍生作品为**非官方修改版**，与原作者 GiantappMan / 巨应君 无关联，也不代表其认可或背书。
- “巨应壁纸”名称、图标（`Client/Assets/Img/logo.*`）及相关标识归原作者所有；GPL-2.0 不授予商标权。公开分发时请注明来源与修改事实，避免被误认为官方版本。

## 对应源码

- 本仓库即本衍生作品的完整对应源码。
- 任何对外分发的二进制（如绿色版 zip、Release 安装包）均对应本仓库同版本号（`Client/Client.csproj` 的 `<Version>`）的提交；分发时请随附该提交的标签或源码下载链接。
