using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Client.Apps;
using Client.Apps.Configs;
using Client.Libs;
using Client.UI;

namespace Client.UI.Views;

/// <summary>
/// 关于页：版本信息、源码/日志入口、软件更新（正式/预览通道，检测/下载/安装/取消；商店版跳转商店）。
/// </summary>
public partial class AboutView : UserControl
{
    private sealed class Option
    {
        public string Text { get; set; } = string.Empty;
        public object Value { get; set; } = string.Empty;
        public override string ToString() => Text;
    }

    private const string SourceUrl = "https://github.com/GiantappMan/livewallpaper";

    private readonly DispatcherTimer _timer;
    private Update _updateConfig = new();
    private string _runtimeChannel = "stable";
    private bool _storeMode;
    private bool _loading;
    private bool _pendingCheck;
    private DateTime _storeResultAt = DateTime.MinValue;
    private int _lastPercent = -1;
    private string _lastState = string.Empty;

    public AboutView()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) =>
        {
            _timer.Start();
            Tick();
        };
        Unloaded += (_, _) => _timer.Stop();

        ApplyTexts();
        LoadConfig();
    }

    private void ApplyTexts()
    {
        TbProduct.Text = Loc.Format("about.product_name", NativeApi.GetVersion()).Trim();
        TbEdition.Text = Loc.Get("about.local_edition");
        TbAuthor.Text = Loc.Format("about.produced_by", Loc.Get("about.author"));
        BtnSource.Content = Loc.Get("about.source_code");
        BtnLogFolder.Content = Loc.Get("about.open_log_folder");
        TbLicense.Text = Loc.Get("about.license");

        TbUpdateTitle.Text = Loc.Get("settings.update");
        TbVersionLabel.Text = Loc.Get("settings.current_version");
        TbChannelLabel.Text = Loc.Get("settings.update_channel");
        BtnInstall.Content = Loc.Get("settings.update_install");
        BtnCancelDownload.Content = Loc.Get("settings.update_cancel");
        TbStoreHint.Text = Loc.Get("settings.update_store_hint");
        BtnStoreCheck.Content = Loc.Get("settings.check_update");
    }

    public void Activate()
    {
        LoadConfig();
        Tick();
    }

    private void LoadConfig()
    {
        _loading = true;
        try
        {
            _updateConfig = Configer.Get<Update>() ?? new();
            _updateConfig.Check();
            _runtimeChannel = !string.IsNullOrEmpty(_updateConfig.InstalledChannel)
                ? _updateConfig.InstalledChannel
                : _updateConfig.Channel;

            _storeMode = NativeApi.IsStoreVersion();
            PanelInstaller.Visibility = _storeMode ? Visibility.Collapsed : Visibility.Visible;
            PanelStore.Visibility = _storeMode ? Visibility.Visible : Visibility.Collapsed;

            TbVersion.Text = NativeApi.GetVersion();

            var options = new List<Option>
            {
                new() { Text = Loc.Get("settings.channel_stable"), Value = "stable" },
                new() { Text = Loc.Get("settings.channel_preview"), Value = "preview" },
            };
            CbChannel.ItemsSource = options;
            CbChannel.SelectedValue = _updateConfig.Channel == "preview" ? "preview" : "stable";
        }
        finally
        {
            _loading = false;
        }
        UpdateChannelUi();
    }

    private bool ChannelSwitched => !string.Equals(_runtimeChannel, _updateConfig.Channel, StringComparison.OrdinalIgnoreCase);

    private void UpdateChannelUi()
    {
        TbChannelHint.Visibility = ChannelSwitched ? Visibility.Visible : Visibility.Collapsed;
        TbChannelHint.Text = Loc.Get("settings.update_channel_switch_hint");
        if (ChannelSwitched)
        {
            string name = Loc.Get(_updateConfig.Channel == "preview" ? "settings.channel_preview" : "settings.channel_stable");
            BtnCheck.Content = Loc.Format("settings.switch_to_channel", name);
        }
        else
        {
            BtnCheck.Content = Loc.Get("settings.check_update");
        }
    }

    private void CbChannel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || CbChannel.SelectedValue is not string channel)
            return;
        if (_updateConfig.Channel == channel)
            return;
        _updateConfig.Channel = channel;
        AppService.SaveUpdateConfig(_updateConfig);
        UpdateChannelUi();
        Tick();
    }

    private void BtnCheck_Click(object sender, RoutedEventArgs e)
    {
        _pendingCheck = true;
        UpdateStateUi("idle", string.Empty, string.Empty, 0, true);
        UpdateService.CheckUpdate(reinstall: ChannelSwitched);
    }

    private void BtnInstall_Click(object sender, RoutedEventArgs e)
    {
        UpdateService.InstallUpdate();
    }

    private void BtnCancelDownload_Click(object sender, RoutedEventArgs e)
    {
        UpdateService.CancelDownload();
        _pendingCheck = false;
        Tick();
    }

    private async void BtnStoreCheck_Click(object sender, RoutedEventArgs e)
    {
        BtnStoreCheck.IsEnabled = false;
        try
        {
            bool ok = await UpdateService.CheckStoreUpdateAsync();
            TbStoreResult.Text = Loc.Get(ok ? "settings.update_store_opened" : "settings.update_store_open_failed");
            _storeResultAt = DateTime.UtcNow;
        }
        catch
        {
            TbStoreResult.Text = Loc.Get("settings.update_store_open_failed");
            _storeResultAt = DateTime.UtcNow;
        }
        finally
        {
            BtnStoreCheck.IsEnabled = true;
        }
    }

    private void Tick()
    {
        if (!IsLoaded)
            return;
        if (_storeMode)
        {
            if (_storeResultAt != DateTime.MinValue && (DateTime.UtcNow - _storeResultAt).TotalSeconds > 8)
            {
                TbStoreResult.Text = string.Empty;
                _storeResultAt = DateTime.MinValue;
            }
            return;
        }

        string state = "idle";
        string error = string.Empty;
        string version = string.Empty;
        int percent = 0;
        try
        {
            using var doc = JsonDocument.Parse(UpdateService.State);
            var root = doc.RootElement;
            if (root.TryGetProperty("state", out var s)) state = s.GetString() ?? "idle";
            if (root.TryGetProperty("error", out var er)) error = er.GetString() ?? string.Empty;
            if (root.TryGetProperty("version", out var v)) version = v.GetString() ?? string.Empty;
            if (root.TryGetProperty("percent", out var p) && p.ValueKind == JsonValueKind.Number) percent = p.GetInt32();
        }
        catch
        {
            state = "idle";
        }

        if (state != "idle")
            _pendingCheck = false;

        // 避免每 1.5s 重复重建文字（保留界面稳定）
        if (state == _lastState && percent == _lastPercent && state != "upToDate")
            return;
        _lastState = state;
        _lastPercent = percent;
        UpdateStateUi(state, error, version, percent, false);
    }

    private void UpdateStateUi(string state, string error, string version, int percent, bool force)
    {
        bool checking = _pendingCheck || state == "checking";
        bool downloading = state == "downloading";
        bool downloaded = state == "downloaded";

        BtnCheck.Visibility = Visibility.Visible;
        BtnCheck.IsEnabled = !checking && !downloading;
        BtnInstall.Visibility = downloaded ? Visibility.Visible : Visibility.Collapsed;
        BtnCancelDownload.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        PbDownload.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        PbDownload.Value = Math.Max(0, Math.Min(100, percent));

        if (checking)
        {
            TbUpdateState.Text = Loc.Get("settings.update_checking");
        }
        else if (downloading)
        {
            TbUpdateState.Text = Loc.Format("settings.update_downloading", version, percent);
        }
        else if (downloaded)
        {
            TbUpdateState.Text = Loc.Format("settings.update_downloaded", version);
        }
        else if (state == "error")
        {
            TbUpdateState.Text = string.IsNullOrEmpty(error) ? Loc.Get("settings.unknown_error") : error;
        }
        else if (state == "upToDate")
        {
            TbUpdateState.Text = Loc.Get("settings.update_up_to_date");
        }
        else
        {
            TbUpdateState.Text = ChannelSwitched ? Loc.Get("settings.update_channel_switch_hint") : string.Empty;
            if (force)
                TbUpdateState.Text = Loc.Get("settings.update_checking");
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            if (UrlGuard.IsSafeHttpUrl(url))
                Process.Start("explorer.exe", $"\"{url}\"");
        }
        catch
        {
            // ignore
        }
    }

    private void BtnSource_Click(object sender, RoutedEventArgs e) => OpenUrl(SourceUrl);

    private void BtnLogFolder_Click(object sender, RoutedEventArgs e) => AppService.OpenLogFolder();
}
