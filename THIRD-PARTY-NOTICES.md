# 第三方组件许可说明（Third-Party Notices）

本文件列出 `live-wallpaper-offline` 使用的第三方组件及其许可证。分发源码或二进制（如绿色版 zip）时请保留本文件及 `NOTICE.md`、`LICENSE.GPL`、`LICENSE.LGPL`。

## 随程序分发的第三方库（.NET）

| 组件 | 版本 | 许可证 | 项目地址 |
|---|---|---|---|
| HandyControl | 3.5.1 | MIT | <https://github.com/HandyOrg/HandyControl> |
| NLog | 5.3.4 | BSD-3-Clause | <https://github.com/NLog/NLog> |
| Newtonsoft.Json（NLog / 多语言库依赖） | 13.0.3 | MIT | <https://github.com/JamesNK/Newtonsoft.Json> |
| Ookii.Dialogs.Wpf | 5.0.1 | BSD-3-Clause | <https://github.com/ookii-dialogs/ookii-dialogs-wpf> |
| Microsoft.Xaml.Behaviors.Wpf | 1.1.135 | MIT | <https://github.com/Microsoft/XamlBehaviorsWpf> |
| IndexRange | 1.0.3 | MIT | <https://github.com/bgrainger/IndexRange> |
| System.Text.Json 及依赖（Microsoft.Bcl.AsyncInterfaces、System.Buffers、System.Memory 等） | 8.0.5 | MIT | <https://github.com/dotnet/runtime> |
| System.Runtime.CompilerServices.Unsafe | 6.0.0 | MIT | <https://github.com/dotnet/runtime> |
| System.ValueTuple | 4.5.0 | MIT | <https://github.com/dotnet/runtime> |
| Microsoft.Windows.SDK.Contracts | 10.0.26100.1742 | Microsoft Windows SDK 许可协议 | <https://aka.ms/WinSDKProjectURL> |
| MultiLanguageForXAML | 2.3.0.2 | 作者 DaZiYuan（与前项目作者相同）；NuGet 包与仓库 <https://github.com/DaZiYuan/MultiLanguageForXAML> 未声明许可证 | 见左侧 |

> 说明：`MultiLanguageForXAML` 是原项目已有的直接依赖（作者 DaZiYuan 即原项目提交作者），原仓库同样未附带其独立许可声明；本衍生作品沿用原状并在此声明。如需对外分发，请向原作者确认其许可或替换为其他多语言方案。

## 随绿色版分发的原生组件

| 组件 | 版本 / 来源 | 许可证 | 说明 |
|---|---|---|---|
| mpv（`Assets/Players/Mpv/mpv.exe`） | mpv-x86_64-20261210-git-afd386480c（shinchiro/mpv-winbuild-cmake 构建） | GPL-2.0-or-later（mpv 默认构建；内含 FFmpeg、libass 等第三方库） | 独立可执行文件随包分发；源码见 <https://github.com/mpv-player/mpv> 与构建仓库 <https://github.com/shinchiro/mpv-winbuild-cmake> |
| Vulkan Runtime Loader（`Assets/Players/Mpv/vulkan-1.dll`） | LunarG Vulkan Runtime Components 1.4.370.0（x64） | Apache-2.0（Khronos Vulkan-Loader，见上游） | 供 mpv 动态加载 Vulkan 使用；源码见 <https://github.com/KhronosGroup/Vulkan-Loader> |
| d3dcompiler_43.dll | 随 mpv 官方构建包附带（Microsoft DirectX 可再发行组件） | Microsoft 可再发行组件许可 | 来自 shinchiro mpv 构建包 |

## 仅开发/构建期使用（不随程序分发）

| 组件 | 版本 | 许可证 |
|---|---|---|
| Microsoft.Windows.CsWin32 | 0.3.106 | MIT |
| Microsoft.NETFramework.ReferenceAssemblies(.net462) | 1.0.3 | MIT |
| Inno Setup（仅打包脚本使用） | 6.x | Inno Setup License |

## 原项目资源

- 原项目代码、图标（`Client/Assets/Img/logo.*`）、语言文件（合并自原前端字典）等来自 GiantappMan/livewallpaper，按 GPL-2.0 / LGPL-2.1 使用，详见 `NOTICE.md`。
