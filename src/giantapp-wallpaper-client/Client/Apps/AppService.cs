#define DEBUG_LOCAL
using Client.Apps.Configs;
using Client.Libs;
using Client.UI;
using GiantappWallpaper;
using MultiLanguageForXAML.DB;
using MultiLanguageForXAML;
using NLog;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using WallpaperCore;
using ConfigWallpaper = Client.Apps.Configs.Wallpaper;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Threading.Tasks;
using System.Globalization;
using WallpaperCore.Libs;
using WallpaperCore.WallpaperRenders;
using Windows.Storage;

namespace Client.Apps;

/// <summary>
/// 每一个程序的特定业务逻辑，不通用代码
/// </summary>
internal class AppService
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private static readonly AutoStart _autoStart;
    private static readonly AppNotifyIcon _notifyIcon = new();

    //是否存关闭老进程
    private static bool _killOldProcess = false;

    static AppService()
    {
        string exePath = Assembly.GetEntryAssembly()!.Location.Replace(".dll", ".exe");
        _autoStart = new(ProductName, exePath);

        //ScreenChanged
        SystemEvents.DisplaySettingsChanged += (s, e) =>
        {
            Debouncer.Shared.Delay(async () =>
            {
                try
                {
                    //拔插显示器，分辨率修改：优先原地校准窗口，避免无故重启播放器导致全屏切回桌面闪屏
                    await WallpaperApi.RefreshDisplayAsync();
                    SaveSnapshot();
                    ShellWindow.NotifyDisplayChanged();
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "DisplaySettingsChanged");
                }
            }, 300);
        };

        //用户锁屏
        SystemEvents.SessionSwitch += (s, e) =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
            {
                //锁屏关闭壁纸
                SaveSnapshot();
                WallpaperApi.PauseWallpaper();
            }
            else if (e.Reason == SessionSwitchReason.SessionUnlock)
            {
                WallpaperApi.ResumeWallpaper();
            }
        };
    }

    #region properties

    public static readonly string ProductName = "LiveWallpaper3";

    #endregion

    #region public
    internal static async Task Init(string? initialShellPath = null)
    {
        //UWP 通过Package.appxmanifest注册启动协议
        if (!UWPHelper.IsRunningAsUwp())
            //注册启动协议
            RegisterUriScheme();

#if !(DEBUG_LOCAL && DEBUG)
        //检查单实例
        bool ok = CheckMutex();
        if (!ok)
        {
            _killOldProcess = KillOldProcess();
        }
#endif

        //配置初始化
        Configer.Init(ProductName);

        var generalConfig = Configer.Get<General>() ?? new();//常规设置
        var wallpaperConfig = Configer.Get<ConfigWallpaper>() ?? new();//壁纸设置
        WallpaperApi.DefaultVideoPlayer = wallpaperConfig.DefaultVideoPlayer;
        PlaylistRender.PlaylistChanged += PlaylistRender_PlaylistChanged;
        //从快照恢复壁纸
        var snapshot = Configer.Get<WallpaperApiSnapshot>();
        if (snapshot != null)
        {
            await WallpaperApi.RestoreFromSnapshot(snapshot);
            //重新获取快照，有可能pid重新生成了
            SaveSnapshot();
        }

        //遮挡检测忽略列表以壁纸设置为准（快照可能滞后）
        WallpaperApi.Settings.CoveredIgnoreStrings = wallpaperConfig.CoveredIgnoreStrings ?? new string[0];

        //多语言初始化
        string path = "Client.Assets.Languages";
        generalConfig.CheckLan();
        LanService.Init(new EmbeddedJsonDB(path), true, generalConfig.CurrentLan, "en");

        //托盘初始化
        _notifyIcon.Init();

        bool tmp = await _autoStart.Check();
        if (tmp != generalConfig.AutoStart)
        {
            generalConfig.AutoStart = tmp;
            Configer.Set(generalConfig, out _);
        }
        await _autoStart.Set(generalConfig.AutoStart);

        //外观配置
        var appearance = Configer.Get<Appearance>() ?? new();
        ApplyTheme(appearance);

        //启动单实例命名管道监听，接收来自浏览器协议拉起或重复启动的跳转请求
        SingleInstanceIpc.StartServer(path =>
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => ShowShell(path)));
        });

        if (!string.IsNullOrEmpty(initialShellPath))
            ShowShell(initialShellPath);
        else if (_killOldProcess || generalConfig != null && !generalConfig.HideWindow)
            ShowShell();

        //启动后延迟检查应用更新
        UpdateService.StartupCheck();
    }

    //保存快照，下次启动可恢复
    internal static void SaveSnapshot()
    {
        var status = WallpaperApi.GetSnapshot();
        //保存到配置文件
        Configer.Set(status, out _, true);
    }

    internal static void ApplyTheme(Appearance? config)
    {
        if (config == null)
            return;

        string modeStr = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(config.Mode);
        Enum.TryParse<Mode>(modeStr, out var mode);
        ShellWindow.SetTheme(config.Theme, mode);
    }

    /// <summary>显示主窗口并导航到指定路由（null/local/settings/about）。</summary>
    internal static void ShowShell(string? path = null)
    {
        var config = Configer.Get<General>() ?? new();
        config.CheckLan();

        string? route = null;
        if (!string.IsNullOrEmpty(path))
        {
            path = path!.TrimStart('/');
            if (path.StartsWith("settings", StringComparison.OrdinalIgnoreCase))
                route = "settings";
            else if (path.StartsWith("about", StringComparison.OrdinalIgnoreCase))
                route = "about";
            else
                _logger.Info($"忽略无法在本地版打开的路由: {path}");
        }
        ShellWindow.ShowShell(route);
    }

    internal static async void Exit()
    {
        var config = Configer.Get<ConfigWallpaper>() ?? new();
        if (!config.KeepWallpaper)
        {
            await WallpaperApi.Dispose();
            Configer.Set<WallpaperApiSnapshot?>(null, out _, true);
        }
        //退出
        System.Windows.Application.Current.Shutdown();
        DeskTopHelper.Refresh();
    }

    #region 配置保存（原生设置页调用，等价于原前端 api.setConfig 后的侧效应）

    internal static void SaveGeneralConfig(General config)
    {
        config.CheckLan();
        Configer.Set(config, out _, true);
        _ = _autoStart.Set(config.AutoStart);
        _notifyIcon.UpdateNotifyIconText(config.CurrentLan);
    }

    internal static void SaveWallpaperConfig(ConfigWallpaper config)
    {
        var old = Configer.Get<ConfigWallpaper>();
        bool oldKeepWallpaper = old?.KeepWallpaper ?? config.KeepWallpaper;

        config.Directories = (config.Directories ?? Array.Empty<string>())
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Select(m => m.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        config.CoveredIgnoreStrings = (config.CoveredIgnoreStrings ?? Array.Empty<string>())
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Select(m => m.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Configer.Set(config, out _, true);

        if (WallpaperApi.Settings.CoveredBehavior != config.CoveredBehavior)
        {
            WallpaperApi.Settings.CoveredBehavior = config.CoveredBehavior;
            SaveSnapshot();
        }
        if (!WallpaperApi.Settings.CoveredIgnoreStrings.SequenceEqual(config.CoveredIgnoreStrings))
        {
            WallpaperApi.Settings.CoveredIgnoreStrings = config.CoveredIgnoreStrings;
            SaveSnapshot();
        }
        WallpaperApi.DefaultVideoPlayer = config.DefaultVideoPlayer;

        //保存目录发生变化 → 主界面刷新壁纸列表
        if (old?.Directories == null || !config.Directories.SequenceEqual(old.Directories))
            ShellWindow.NotifyLibraryChanged();
    }

    internal static void SaveAppearanceConfig(Appearance config)
    {
        Configer.Set(config, out _, true);
        ApplyTheme(config);
    }

    internal static void SaveUpdateConfig(Update config)
    {
        config.Check();
        Configer.Set(config, out _, true);
    }

    #endregion

    //打开文件夹
    public static void OpenFolder(string path)
    {
        try
        {
            string? targetPath = path;

            if (UWPHelper.IsRunningAsUwp())
                targetPath = GetUwpRealPath(path);

            //uwp映射路径不存在，真实路径却存在
            if (!File.Exists(targetPath) && !Directory.Exists(targetPath) &&
                (File.Exists(path) || Directory.Exists(path)))
                targetPath = path;

            Process.Start("Explorer.exe", $" /select, {targetPath}");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "OpenFolder");
        }
    }

    public static void OpenLogFolder()
    {
        if (NLogHelper.Folder != null)
            OpenFolder(NLogHelper.Folder);
    }

    #endregion

    #region private

    private static Mutex? _mutex;
    private static bool CheckMutex()
    {
        try
        {
            //兼容腾讯桌面，曲线救国...
            _mutex = new Mutex(true, "cxWallpaperEngineGlobalMutex", out bool ret);
            if (!ret)
            {
                return false;
            }
            _mutex.ReleaseMutex();
            return true;
        }
        catch (Exception ex)
        {
            _logger.Info(ex);
            return false;
        }
    }

    private static bool KillOldProcess()
    {
        var res = false;
        string[] AppNames = new string[] { ProductName };
        //杀掉其他实例
        foreach (var AppName in AppNames)
        {
            try
            {
                var ps = Process.GetProcessesByName(AppName);
                var cp = Process.GetCurrentProcess();
                foreach (var p in ps)
                {
                    if (p.Id == cp.Id)
                        continue;
                    p.Kill();
                    res = true || res;
                }
            }
            catch (Exception ex)
            {
                _logger.Info(ex);
            }
        }
        return res;
    }

    private static void RegisterUriScheme()
    {
        //启动exe
        string applicationPath = Assembly.GetExecutingAssembly().Location;

        RegistryKey key = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Classes", true);
        RegistryKey subkey = key.CreateSubKey(ProductName);
        subkey.SetValue("", "URL:livewallpaper3");
        subkey.SetValue("URL Protocol", "");

        RegistryKey command = subkey.CreateSubKey(@"shell\open\command");
        command.SetValue("", "\"" + applicationPath + "\" \"%1\"");
    }

    private static string? GetUwpRealPath(string? path)
    {
        try
        {
            if (path == null)
                return null;
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            //uwp 真实存储路径不一样
            if (path.Contains(appData))
            {
                string realAppData = Path.Combine(ApplicationData.Current.LocalCacheFolder.Path, "Local");
                path = path.Replace(appData, realAppData);
            }

            return path;
        }
        catch (Exception)
        {
            return path;
        }
    }
    #endregion

    #region callback

    private static void PlaylistRender_PlaylistChanged(object sender, EventArgs e)
    {
        SaveSnapshot();
    }

    #endregion
}
