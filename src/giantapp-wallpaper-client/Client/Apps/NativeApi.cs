using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Client.Libs;
using WallpaperCore;
using WallpaperCore.Libs;
using ConfigWallpaper = Client.Apps.Configs.Wallpaper;

namespace Client.Apps;

public class PlayingStatus
{
    public Screen[] Screens { get; set; } = new Screen[0];
    public int AudioScreenIndex { get; set; }
    public uint Volume { get; set; }
    public List<Wallpaper> Wallpapers { get; set; } = new();
}

/// <summary>
/// 原生界面直接调用的业务门面（原 ApiObject 的 WebView host object 桥接已移除，逻辑原样保留）。
/// 全部走本地路径，不再做 URL/Base64 转换。
/// </summary>
internal static class NativeApi
{
    public static string GetVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var attribute = assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false).FirstOrDefault();
        if (attribute is AssemblyInformationalVersionAttribute info)
        {
            var version = info.InformationalVersion;
            int index = version.IndexOf('+');
            if (index > 0)
                version = version[..index];
            return version;
        }
        return assembly.GetName().Version?.ToString() ?? string.Empty;
    }

    public static bool IsStoreVersion() => UpdateService.IsStoreVersion();

    public static Task<Wallpaper[]> GetWallpapersAsync()
    {
        return Task.Run(() =>
        {
            var config = Configer.Get<ConfigWallpaper>() ?? new();
            return WallpaperApi.GetWallpapers(config.EnsureDirectories());
        });
    }

    public static PlayingStatus GetPlayingStatus()
    {
        var res = new PlayingStatus();
        foreach (var manager in WallpaperApi.RunningWallpapers.Values)
        {
            if (manager.Wallpaper == null)
                continue;
            manager.Wallpaper.Meta.EnsureId();
            res.Wallpapers.Add(manager.Wallpaper);
        }
        res.Screens = WallpaperApi.GetScreens();
        res.Volume = WallpaperApi.Settings.Volume;
        res.AudioScreenIndex = WallpaperApi.Settings.AudioSourceIndex;
        return res;
    }

    /// <summary>播放壁纸；screenIndex 为 null 或负数时应用到全部屏幕。</summary>
    public static async Task<bool> ShowWallpaperAsync(Wallpaper wallpaper, int? screenIndex = null)
    {
        var screens = WallpaperApi.GetScreens();
        if (screens.Length == 0)
            return false;

        wallpaper.RunningInfo.IsPaused = false;
        if (screenIndex.HasValue && screenIndex.Value >= 0 && screenIndex.Value < screens.Length)
            wallpaper.RunningInfo.ScreenIndexes = new[] { (uint)screenIndex.Value };
        else
            wallpaper.RunningInfo.ScreenIndexes = Enumerable.Range(0, screens.Length).Select(i => (uint)i).ToArray();

        var config = Configer.Get<ConfigWallpaper>() ?? new();
        if (wallpaper.Setting.VideoPlayer == VideoPlayer.Default_Player)
            wallpaper.Setting.VideoPlayer = config.DefaultVideoPlayer;

        bool res = await WallpaperApi.ShowWallpaper(wallpaper);
        AppService.SaveSnapshot();
        return res;
    }

    public static void PauseWallpaper(int screenIndex = -1)
    {
        if (screenIndex >= 0)
            WallpaperApi.PauseWallpaper(screenIndex);
        else
            WallpaperApi.PauseWallpaper();
    }

    public static void ResumeWallpaper(int screenIndex = -1)
    {
        if (screenIndex >= 0)
            WallpaperApi.ResumeWallpaper(screenIndex);
        else
            WallpaperApi.ResumeWallpaper();
    }

    public static void StopWallpaper(int screenIndex = -1)
    {
        if (screenIndex >= 0)
            WallpaperApi.StopWallpaper(screenIndex);
        else
            WallpaperApi.StopWallpaper();
        AppService.SaveSnapshot();
    }

    public static void SetVolume(uint volume, int audioScreenIndex)
    {
        WallpaperApi.Settings.AudioSourceIndex = Math.Max(0, audioScreenIndex);
        WallpaperApi.Settings.Volume = Math.Min(100, volume);
        WallpaperApi.ApplySetting();
        AppService.SaveSnapshot();
    }

    /// <summary>获取指定屏当前播放进度（秒），失败返回 null。</summary>
    public static (double Position, double Duration)? GetWallpaperTime(int screenIndex)
    {
        if (screenIndex < 0)
            return null;
        try
        {
            double duration = WallpaperApi.GetDuration((uint)screenIndex);
            double position = WallpaperApi.GetTimePos((uint)screenIndex);
            return (position, duration);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>progress 为 0~100 百分比。</summary>
    public static void SetProgress(double progressPercent, int screenIndex)
    {
        if (screenIndex < 0)
            return;
        try
        {
            WallpaperApi.SetProgress((int)Math.Round(progressPercent), (uint)screenIndex);
        }
        catch
        {
            // ignore
        }
    }

    public static async Task PlayNextInPlaylistAsync(Wallpaper wallpaper)
    {
        if (wallpaper.RunningInfo.ScreenIndexes.Length == 0)
            return;
        await WallpaperApi.PlayNextInPlaylist(wallpaper);
        AppService.SaveSnapshot();
    }

    public static async Task PlayPrevInPlaylistAsync(Wallpaper wallpaper)
    {
        if (wallpaper.RunningInfo.ScreenIndexes.Length == 0)
            return;
        await WallpaperApi.PlayPrevInPlaylist(wallpaper);
        AppService.SaveSnapshot();
    }

    public static bool CreateWallpaper(Wallpaper wallpaper)
    {
        var config = Configer.Get<ConfigWallpaper>() ?? new();
        bool res = WallpaperApi.CreateWallpaper(wallpaper, config.EnsureDirectories()[0]);
        if (res)
            AppService.SaveSnapshot();
        return res;
    }

    public static bool UpdateWallpaper(Wallpaper newWallpaper, Wallpaper oldWallpaper)
    {
        bool res = WallpaperApi.UpdateWallpaper(newWallpaper, oldWallpaper);
        if (res)
            AppService.SaveSnapshot();
        return res;
    }

    public static bool DeleteWallpaper(Wallpaper wallpaper) => WallpaperApi.DeleteWallpaper(wallpaper);

    public static bool SetWallpaperSetting(WallpaperSetting setting, Wallpaper wallpaper)
    {
        if (setting.VideoPlayer == VideoPlayer.System_Player)
            setting.VideoPlayer = VideoPlayer.Default_Player;

        if (setting.VideoPlayer == VideoPlayer.Default_Player)
        {
            var config = Configer.Get<ConfigWallpaper>() ?? new();
            WallpaperApi.DefaultVideoPlayer = config.DefaultVideoPlayer;
        }
        bool res = WallpaperApi.SetWallpaperSetting(setting, wallpaper);
        if (res)
            AppService.SaveSnapshot();
        return res;
    }

    public static List<CoveringWindowInfo> GetCoveringWindows() => WallpaperApi.GetCoveringWindows();
}
