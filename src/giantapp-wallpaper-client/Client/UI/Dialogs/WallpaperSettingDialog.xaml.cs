using System;
using System.Collections.Generic;
using System.Windows;
using Client.Apps;
using WallpaperCore;
using WallpaperCore.Libs;

namespace Client.UI.Dialogs;

/// <summary>壁纸参数设置弹窗（按壁纸类型显示对应选项）。</summary>
public partial class WallpaperSettingDialog : Window
{
    private sealed class Option
    {
        public string Text { get; set; } = string.Empty;
        public object Value { get; set; } = string.Empty;
        public override string ToString() => Text;
    }

    private readonly Wallpaper _wallpaper;
    private readonly WallpaperSetting _setting;

    public WallpaperSettingDialog(Wallpaper wallpaper)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DwmHelper.Apply(this, ThemePalette.IsDark);
        _wallpaper = wallpaper;
        _setting = (WallpaperSetting)wallpaper.Setting.Clone();

        Title = Loc.Get("local.setting");
        TbSub.Text = Loc.Get("local.setting_parameters");
        BtnCancel.Content = Loc.Get("local.cancel");
        BtnSave.Content = Loc.Get("local.save");

        LocalizeControls();
        PopulateValues();
        ApplyTypeVisibility(wallpaper.Meta.Type);
    }

    private void LocalizeControls()
    {
        LbDuration.Text = Loc.Get("local.duration");
        TbDurationHint.Text = Loc.Get("local.duration_description");
        LbPlayMode.Text = Loc.Get("local.play_mode");
        TbPlayModeHint.Text = Loc.Get("local.play_mode_description");
        ChkMouseEvent.Content = Loc.Get("local.mouse_event");
        ChkMouseEvent.ToolTip = Loc.Get("local.mouse_events_description");
        LbVideoPlayer.Text = Loc.Get("local.video_player");
        TbVideoPlayerHint.Text = Loc.Get("local.video_player_description");
        ChkHardware.Content = Loc.Get("local.enable_hardware_decoding");
        ChkHardware.ToolTip = Loc.Get("local.disable_cpu_consumption");
        ChkPanScan.Content = Loc.Get("local.stretch_image");
        ChkPanScan.ToolTip = Loc.Get("local.stretch_image_description");
        LbFit.Text = Loc.Get("local.fit_mode");
        TbFitHint.Text = Loc.Get("local.fit_description");
        ChkKeepWallpaper.Content = Loc.Get("local.keep_wallpaper");
        ChkKeepWallpaper.ToolTip = Loc.Get("local.keep_wallpaper_description");
    }

    private void PopulateValues()
    {
        TxtDuration.Text = _setting.Duration ?? string.Empty;

        CbPlayMode.ItemsSource = new List<Option>
        {
            new() { Text = Loc.Get("local.play_mode_order"), Value = PlayMode.Order },
            new() { Text = Loc.Get("local.play_mode_random"), Value = PlayMode.Random },
        };
        CbPlayMode.SelectedValue = _setting.PlayMode;

        CbVideoPlayer.ItemsSource = new List<Option>
        {
            new() { Text = Loc.Get("local.default_player"), Value = VideoPlayer.Default_Player },
            new() { Text = Loc.Get("local.mpv_player"), Value = VideoPlayer.MPV_Player },
        };
        CbVideoPlayer.SelectedValue = _setting.VideoPlayer == VideoPlayer.System_Player
            ? VideoPlayer.Default_Player
            : _setting.VideoPlayer;

        CbFit.ItemsSource = new List<Option>
        {
            new() { Text = Loc.Get("local.center"), Value = DesktopWallpaperPosition.DWPOS_CENTER },
            new() { Text = Loc.Get("local.tile"), Value = DesktopWallpaperPosition.DWPOS_TILE },
            new() { Text = Loc.Get("local.stretch"), Value = DesktopWallpaperPosition.DWPOS_STRETCH },
            new() { Text = Loc.Get("local.fit"), Value = DesktopWallpaperPosition.DWPOS_FIT },
            new() { Text = Loc.Get("local.fill"), Value = DesktopWallpaperPosition.DWPOS_FILL },
            new() { Text = Loc.Get("local.span"), Value = DesktopWallpaperPosition.DWPOS_SPAN },
        };
        CbFit.SelectedValue = _setting.Fit;

        ChkMouseEvent.IsChecked = _setting.EnableMouseEvent;
        ChkHardware.IsChecked = _setting.HardwareDecoding;
        ChkPanScan.IsChecked = _setting.IsPanScan;
        ChkKeepWallpaper.IsChecked = _setting.KeepWallpaper;
    }

    private void ApplyTypeVisibility(WallpaperType type)
    {
        PanelDuration.Visibility = type != WallpaperType.Playlist ? Visibility.Visible : Visibility.Collapsed;
        PanelPlayMode.Visibility = type == WallpaperType.Playlist ? Visibility.Visible : Visibility.Collapsed;
        ChkMouseEvent.Visibility = type == WallpaperType.Exe ? Visibility.Visible : Visibility.Collapsed;
        bool isVideo = type == WallpaperType.Video;
        PanelVideoPlayer.Visibility = isVideo ? Visibility.Visible : Visibility.Collapsed;
        ChkHardware.Visibility = isVideo ? Visibility.Visible : Visibility.Collapsed;
        ChkPanScan.Visibility = isVideo ? Visibility.Visible : Visibility.Collapsed;
        bool isImg = type == WallpaperType.Img;
        PanelFit.Visibility = isImg ? Visibility.Visible : Visibility.Collapsed;
        ChkKeepWallpaper.Visibility = isImg ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        _setting.Duration = string.IsNullOrWhiteSpace(TxtDuration.Text) ? null : TxtDuration.Text.Trim();
        _setting.PlayMode = CbPlayMode.SelectedValue is PlayMode pm ? pm : PlayMode.Order;
        _setting.EnableMouseEvent = ChkMouseEvent.IsChecked == true;
        _setting.VideoPlayer = CbVideoPlayer.SelectedValue is VideoPlayer vp ? vp : VideoPlayer.Default_Player;
        _setting.HardwareDecoding = ChkHardware.IsChecked == true;
        _setting.IsPanScan = ChkPanScan.IsChecked == true;
        _setting.Fit = CbFit.SelectedValue is DesktopWallpaperPosition fit ? fit : DesktopWallpaperPosition.DWPOS_FILL;
        _setting.KeepWallpaper = ChkKeepWallpaper.IsChecked == true;

        try
        {
            bool ok = NativeApi.SetWallpaperSetting(_setting, _wallpaper);
            if (!ok)
            {
                MessageBox.Show(this, Loc.Get("local.set_failed"), Loc.Get("common.app_name"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _wallpaper.Setting = _setting;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Loc.Get("common.app_name"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
