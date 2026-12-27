using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Client.Apps;
using WallpaperCore;

namespace Client.UI.Controls;

/// <summary>
/// 底部播放控制条：展示当前播放壁纸、进度（视频/播放列表）、暂停/继续、停止、列表上下切换、音量与音源。
/// 替代原前端 tool-bar + playback-progress + audio-* 组件。
/// </summary>
public partial class PlayerBar : UserControl
{
    private readonly DispatcherTimer _timer;
    private PlayingStatus? _status;
    private Wallpaper? _current;
    private int _screenIndex = -1;
    private bool _loading;
    private bool _dragging;
    private DateTime _lastProgressSet = DateTime.MinValue;
    private uint _lastNonZeroVolume = 50;
    private double _duration;

    public PlayingStatus? LastStatus => _status;
    public event EventHandler<PlayingStatus>? StatusUpdated;

    public PlayerBar()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await TickAsync();
        Loaded += (_, _) =>
        {
            _timer.Start();
            _ = RefreshNowAsync();
        };
        Unloaded += (_, _) => _timer.Stop();

        SliderProgress.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _dragging = true));
        SliderProgress.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            _dragging = false;
            CommitProgress();
        }));
        RefreshTexts();
    }

    public void RefreshTexts()
    {
        BtnStop.ToolTip = Loc.Get("local.stop");
        BtnPrev.ToolTip = Loc.Get("local.previous_wallpaper");
        BtnNext.ToolTip = Loc.Get("local.next_wallpaper");
        BtnPlayPause.ToolTip = Loc.Get("local.pause");
        BtnMute.ToolTip = Loc.Get("local.mute");
        CbAudioSource.ToolTip = Loc.Get("local.audio_source");
        System.Windows.Automation.AutomationProperties.SetName(BtnStop, Loc.Get("local.stop"));
        System.Windows.Automation.AutomationProperties.SetName(BtnPrev, Loc.Get("local.previous_wallpaper"));
        System.Windows.Automation.AutomationProperties.SetName(BtnNext, Loc.Get("local.next_wallpaper"));
        System.Windows.Automation.AutomationProperties.SetName(BtnPlayPause, Loc.Get("local.pause"));
        System.Windows.Automation.AutomationProperties.SetName(BtnMute, Loc.Get("local.mute"));
        System.Windows.Automation.AutomationProperties.SetName(CbAudioSource, Loc.Get("local.audio_source"));
    }

    private async Task TickAsync()
    {
        try
        {
            var status = NativeApi.GetPlayingStatus();
            ApplyStatus(status);
            await UpdateProgressAsync();
        }
        catch
        {
            // 播放器状态读取失败时保持界面稳定，下次 tick 重试
        }
    }

    public async Task RefreshNowAsync()
    {
        try
        {
            var status = NativeApi.GetPlayingStatus();
            ApplyStatus(status);
            await UpdateProgressAsync();
        }
        catch
        {
            // ignore
        }
    }

    private void ApplyStatus(PlayingStatus status)
    {
        _status = status;
        _loading = true;
        try
        {
            var playing = status.Wallpapers;
            if (playing.Count == 0)
            {
                _current = null;
                _screenIndex = -1;
                TbTitle.Text = string.Empty;
                TbSub.Text = string.Empty;
                ImgCover.Source = null;
                TbCoverGlyph.Visibility = Visibility.Visible;
                ProgressPanel.Visibility = Visibility.Collapsed;
                CbPlaying.Visibility = Visibility.Collapsed;
                BtnPrev.Visibility = Visibility.Collapsed;
                BtnNext.Visibility = Visibility.Collapsed;
                CbAudioSource.Visibility = Visibility.Collapsed;
                SetControlsEnabled(false);
                StatusUpdated?.Invoke(this, status);
                return;
            }

            // 保持之前选中的屏幕（如果仍在播放）
            Wallpaper? current = null;
            if (_current != null)
            {
                current = playing.FirstOrDefault(m => m.FilePath == _current.FilePath
                    && m.RunningInfo.ScreenIndexes.Length > 0
                    && (int)m.RunningInfo.ScreenIndexes[0] == _screenIndex);
            }
            if (current == null)
            {
                current = playing[0];
                _screenIndex = current.RunningInfo.ScreenIndexes.Length > 0
                    ? (int)current.RunningInfo.ScreenIndexes[0]
                    : -1;
            }
            _current = current;

            int screenNumber = _screenIndex >= 0 ? _screenIndex + 1 : 1;
            TbTitle.Text = current.Meta.Title ?? string.Empty;

            string sub;
            if (current.Meta.Type == WallpaperType.Playlist)
            {
                var inner = current.Meta.RealPlaylist.Count > 0
                    ? current.Meta.RealPlaylist.ElementAtOrDefault((int)current.Meta.PlayIndex)
                    : current.Meta.Wallpapers.ElementAtOrDefault((int)current.Meta.PlayIndex);
                sub = $"{CoverHelper.TypeLabel(WallpaperType.Playlist)} · {(inner?.Meta.Title ?? string.Empty)}";
            }
            else
            {
                sub = $"{CoverHelper.TypeLabel(current.Meta.Type)} · {Loc.Format("local.screen", screenNumber)}";
            }
            TbSub.Text = sub;

            var coverPath = GetDisplayCoverPath(current);
            var img = CoverHelper.LoadImage(coverPath, 160);
            ImgCover.Source = img;
            TbCoverGlyph.Visibility = img == null ? Visibility.Visible : Visibility.Collapsed;

            // 多屏播放时可在左下角切屏
            if (playing.Count > 1)
            {
                CbPlaying.Items.Clear();
                int selected = 0;
                for (int i = 0; i < playing.Count; i++)
                {
                    var w = playing[i];
                    int si = w.RunningInfo.ScreenIndexes.Length > 0 ? (int)w.RunningInfo.ScreenIndexes[0] : i;
                    CbPlaying.Items.Add(Loc.Format("local.screen", si + 1));
                    if (ReferenceEquals(w, current))
                        selected = i;
                }
                CbPlaying.SelectedIndex = selected;
                CbPlaying.Visibility = Visibility.Visible;
            }
            else
            {
                CbPlaying.Visibility = Visibility.Collapsed;
            }

            bool isPlaylist = current.Meta.Type == WallpaperType.Playlist;
            bool showProgress = current.Meta.Type == WallpaperType.Video || isPlaylist;
            ProgressPanel.Visibility = showProgress ? Visibility.Visible : Visibility.Collapsed;
            BtnPrev.Visibility = isPlaylist ? Visibility.Visible : Visibility.Collapsed;
            BtnNext.Visibility = isPlaylist ? Visibility.Visible : Visibility.Collapsed;

            bool canPause = current.Meta.Type == WallpaperType.Video || isPlaylist || current.Meta.Type == WallpaperType.NotSupported;
            bool paused = current.RunningInfo.IsPaused;
            BtnPlayPause.Visibility = canPause ? Visibility.Visible : Visibility.Collapsed;
            BtnPlayPause.Content = paused ? "\uE768" : "\uE769";
            BtnPlayPause.ToolTip = paused ? Loc.Get("local.play") : Loc.Get("local.pause");

            SetControlsEnabled(true);

            // 音量与音源
            SliderVolume.Value = Math.Min(100, status.Volume);
            UpdateVolumeGlyph(status.Volume == 0);
            if (status.Volume > 0)
                _lastNonZeroVolume = status.Volume;

            if (status.Screens.Length > 1)
            {
                CbAudioSource.Items.Clear();
                for (int i = 0; i < status.Screens.Length; i++)
                    CbAudioSource.Items.Add(Loc.Format("local.screen", i + 1));
                CbAudioSource.SelectedIndex = Math.Max(0, Math.Min(status.Screens.Length - 1, status.AudioScreenIndex));
                CbAudioSource.Visibility = Visibility.Visible;
            }
            else
            {
                CbAudioSource.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            _loading = false;
        }

        StatusUpdated?.Invoke(this, status);
    }

    private static string? GetDisplayCoverPath(Wallpaper w)
    {
        if (!string.IsNullOrEmpty(w.CoverPath))
            return w.CoverPath;
        if (w.Meta.Type == WallpaperType.Img || w.Meta.Type == WallpaperType.AnimatedImg)
            return w.FilePath;
        if (w.Meta.Type == WallpaperType.Playlist)
        {
            var inner = w.Meta.Wallpapers.FirstOrDefault();
            return inner?.CoverPath ?? inner?.FilePath;
        }
        return null;
    }

    private void SetControlsEnabled(bool enabled)
    {
        BtnStop.IsEnabled = enabled;
        BtnPlayPause.IsEnabled = enabled;
        BtnPrev.IsEnabled = enabled;
        BtnNext.IsEnabled = enabled;
        BtnMute.IsEnabled = enabled;
        SliderVolume.IsEnabled = enabled;
    }

    private void UpdateVolumeGlyph(bool muted)
    {
        BtnMute.Content = muted ? "\uE74F" : "\uE767";
    }

    private async Task UpdateProgressAsync()
    {
        if (ProgressPanel.Visibility != Visibility.Visible || _current == null || _screenIndex < 0)
            return;
        if (_current.RunningInfo.IsPaused || _dragging)
            return;
        if ((DateTime.UtcNow - _lastProgressSet).TotalSeconds < 2)
            return;

        int screenIndex = _screenIndex;
        var time = await Task.Run(() => NativeApi.GetWallpaperTime(screenIndex));
        if (time == null || _current == null || _screenIndex != screenIndex)
            return;

        double position = time.Value.Position;
        double duration = time.Value.Duration;
        if (duration <= 0 || position < 0)
            return;

        _duration = duration;
        _loading = true;
        try
        {
            TbPos.Text = FormatTime(position);
            TbDur.Text = FormatTime(duration);
            SliderProgress.Value = Math.Min(100, Math.Max(0, position / duration * 100));
        }
        finally
        {
            _loading = false;
        }
    }

    private void SliderProgress_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || !_dragging || _duration <= 0)
            return;
        TbPos.Text = FormatTime(_duration * e.NewValue / 100.0);
    }

    private void CommitProgress()
    {
        if (_current == null || _screenIndex < 0)
            return;
        _lastProgressSet = DateTime.UtcNow;
        NativeApi.SetProgress(SliderProgress.Value, _screenIndex);
        TbPos.Text = FormatTime(_duration * SliderProgress.Value / 100.0);
    }

    private static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
            return "00:00";
        long total = (long)Math.Floor(seconds);
        long days = total / 86400;
        long rem = total % 86400;
        long hours = rem / 3600;
        long minutes = rem % 3600 / 60;
        long sec = rem % 60;
        string dayStr = days > 0 ? $"{days}d " : string.Empty;
        string hourStr = days > 0 || hours > 0 ? (hours < 10 ? "0" + hours : hours.ToString()) + ":" : string.Empty;
        string minStr = minutes < 10 ? "0" + minutes : minutes.ToString();
        string secStr = sec < 10 ? "0" + sec : sec.ToString();
        return $"{dayStr}{hourStr}{minStr}:{secStr}";
    }

    #region event handlers

    private async void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        NativeApi.StopWallpaper(_screenIndex >= 0 ? _screenIndex : -1);
        await RefreshNowAsync();
    }

    private async void BtnPlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null)
            return;
        if (_current.RunningInfo.IsPaused)
            NativeApi.ResumeWallpaper(_screenIndex);
        else
            NativeApi.PauseWallpaper(_screenIndex);
        await Task.Delay(120);
        await RefreshNowAsync();
    }

    private async void BtnPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null || _current.Meta.Type != WallpaperType.Playlist)
            return;
        await NativeApi.PlayPrevInPlaylistAsync(_current);
        await RefreshNowAsync();
    }

    private async void BtnNext_Click(object sender, RoutedEventArgs e)
    {
        if (_current == null || _current.Meta.Type != WallpaperType.Playlist)
            return;
        await NativeApi.PlayNextInPlaylistAsync(_current);
        await RefreshNowAsync();
    }

    private void BtnMute_Click(object sender, RoutedEventArgs e)
    {
        uint volume = (uint)Math.Round(SliderVolume.Value);
        int audioIndex = _status?.AudioScreenIndex ?? 0;
        if (volume == 0)
        {
            uint restore = _lastNonZeroVolume > 0 ? _lastNonZeroVolume : 50;
            NativeApi.SetVolume(restore, audioIndex);
            _loading = true;
            SliderVolume.Value = restore;
            _loading = false;
            UpdateVolumeGlyph(false);
        }
        else
        {
            _lastNonZeroVolume = volume;
            NativeApi.SetVolume(0, audioIndex);
            _loading = true;
            SliderVolume.Value = 0;
            _loading = false;
            UpdateVolumeGlyph(true);
        }
        _ = RefreshNowAsync();
    }

    private void SliderVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading)
            return;
        uint volume = (uint)Math.Round(e.NewValue);
        int audioIndex = _status?.AudioScreenIndex ?? 0;
        NativeApi.SetVolume(volume, audioIndex);
        if (volume > 0)
            _lastNonZeroVolume = volume;
        UpdateVolumeGlyph(volume == 0);
    }

    private void CbAudioSource_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _status == null || CbAudioSource.SelectedIndex < 0)
            return;
        uint volume = (uint)Math.Round(SliderVolume.Value);
        NativeApi.SetVolume(volume, CbAudioSource.SelectedIndex);
        _ = RefreshNowAsync();
    }

    private void CbPlaying_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _status == null || CbPlaying.SelectedIndex < 0)
            return;
        var playing = _status.Wallpapers;
        if (CbPlaying.SelectedIndex >= playing.Count)
            return;
        var target = playing[CbPlaying.SelectedIndex];
        if (target.RunningInfo.ScreenIndexes.Length == 0 || ReferenceEquals(target, _current))
            return;
        _current = target;
        _screenIndex = (int)target.RunningInfo.ScreenIndexes[0];
        ApplyStatus(_status);
        _ = RefreshNowAsync();
    }

    #endregion
}
