# 巨应壁纸 Ⅲ（本地改造版 live-wallpaper-offline）

> **非官方衍生版本**：本项目基于 [GiantappMan/livewallpaper](https://github.com/GiantappMan/livewallpaper) v3.1.5-alpha.3（GPL-2.0 / LGPL-2.1）修改，与原作者 GiantappMan / 巨应君 无关联，也不代表其认可或背书。
>
> 本仓库地址：<https://gitee.com/xifeng-mujie/live-wallpaper-offline>（分支 `offline`）

## 修改声明

依据 GPL-2.0 第 2(a) 条声明：本仓库是上述原项目的修改版，**修改日期 2026-12-27**，主要修改如下（完整声明见 [NOTICE.md](./NOTICE.md)）：

1. **移除在线社区与下载管理模块**：删除 WebView2 界面宿主、社区页面 iframe/导航窗口、`ApiObject`/`ShellApiObject` 桥接层、旧 Next.js 前端与 WebView2 依赖。
2. **改写为原生 C# WPF 界面**：Win11 原生窗口（系统标题栏、原生右上角控件、DWM 圆角），直接调用原有 `WallpaperCore` 与本地服务（`Client/Apps/NativeApi.cs`），不再内嵌浏览器。
3. **左侧改为分类 tab**：去掉社区/下载入口，改为「全部 / 列表 / 图片 / 视频 / 动图 / 网页」分类（带数量角标），每类只显示对应类型。
4. **播放列表可直接新建壁纸**：在「选择壁纸」弹窗内新增「新建壁纸」按钮，导入新文件创建壁纸后自动勾选加入列表。
5. 保留原 23 种界面语言、12 套主题色与明暗模式、软件更新检测、托盘等功能。

构建与架构说明见 [AGENTS.md](./AGENTS.md) 与 [docs/1.开发.md](./docs/1.开发.md)。

## 许可证

- 本衍生作品整体按 **GNU General Public License v2.0（GPL-2.0-only）** 发布，全文见 [`LICENSE.GPL`](./LICENSE.GPL)。
- 原仓库附带的 [`LICENSE.LGPL`](./LICENSE.LGPL)（LGPL-2.1）原样保留；原仓库未逐文件标明许可范围，本项目按最严格的 GPL-2.0 整体分发。
- 原项目代码与资源的版权归原作者及贡献者所有；修改与归属声明见 [NOTICE.md](./NOTICE.md)。
- 第三方组件许可证（HandyControl、NLog、mpv、Vulkan Runtime 等）见 [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md)。

## 对应源码与二进制分发

- 本仓库即本衍生作品的完整对应源码。
- 如对外提供二进制（绿色版 zip、Release 安装包等），请同时提供**同版本号（`src/giantapp-wallpaper-client/Client/Client.csproj` 的 `<Version>`）对应提交/tag 的源码**（本仓库链接或源码包），并随附 `LICENSE.GPL`、`LICENSE.LGPL`、`NOTICE.md`、`THIRD-PARTY-NOTICES.md`。
- 绿色版打包：仓库内 `Assets/Players/Mpv/` 需包含 `mpv.exe` 与 `vulkan-1.dll`（由 `src/build/download-mpv.ps1` 获取），`dotnet publish -c Release -p:PublishProfile=FolderProfile` 后将输出目录整体压缩即可（详见 `使用说明.txt`）。

## 原项目信息（摘自上游 README）

Github：<https://github.com/GiantappMan/livewallpaper/releases>  
应用商店：<https://www.microsoft.com/store/apps/9MWTG433JV6B>  
阿里云盘：<https://www.aliyundrive.com/s/J3qUQHd984u/folder/65918ded633035b5c68047649de77de03a7c09d5>

---

如需访问巨应2，请查看分支 2.x。  
巨应Ⅲ已进入维护期，巨应Ⅳ开发中

---

- 新版客户端开发中
- 新版社区开发中，托管在 serverless 平台 [sealos](https://cloud.sealos.run/?uid=GADZKECTJA)

### 原项目截图

![image](https://github.com/GiantappMan/livewallpaper/assets/80653/671d275a-372a-496f-892d-8e0053edff4c)

![image](https://github.com/GiantappMan/livewallpaper/assets/80653/ff184b2b-ea4f-4215-aef9-bb3eb7a70de1)

### 原项目文档与地址

- [愿景](./docs/0.愿景.md)
- [开发](./docs/1.开发.md)
- <https://github.com/GiantappMan/livewallpaper.git>
- <https://gitcode.com/GiantappMan/livewallpaper>
- <https://gitee.com/GiantappMan/liveWallpaper.git>
