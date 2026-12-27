using Client.Apps;
using Client.Libs;
using Client.UI;
using Client.UI.Views;
using Microsoft.Win32;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WallpaperCore;

namespace GiantappWallpaper;

public class ShellConfig
{
    public double Width { get; set; }
    public double Height { get; set; }
    public WindowState WindowState { get; set; } = WindowState.Normal;
}

public enum Mode
{
    Light,
    Dark,
    System
}

/// <summary>
/// 原生 WPF 主窗口：标题栏 + 左侧分类导航 + 页面宿主 + 底部播放控制条。
/// 已移除原 WebView2 壳与在线社区/下载页面。
/// </summary>
public partial class ShellWindow : Window
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();
    private readonly ShellConfig? _cacheShellConfig;

    private LocalWallpapersView? _localView;
    private SettingsView? _settingsView;
    private AboutView? _aboutView;
    private string _currentRoute = "local";
    private WallpaperType? _currentCategory;
    private bool _suppressNav;
    private readonly Dictionary<string, (RadioButton Button, TextBlock Label, TextBlock Count)> _categoryButtons = new();

    private static readonly (string Key, string Glyph, WallpaperType? Type, string LabelKey)[] Categories =
    {
        ("all", "\uE8A9", null, "local.filter_all"),
        ("playlist", "\uE8FD", WallpaperType.Playlist, "local.wallpaper_type_playlist"),
        ("img", "\uE91B", WallpaperType.Img, "local.wallpaper_type_img"),
        ("video", "\uE714", WallpaperType.Video, "local.wallpaper_type_video"),
        ("animated", "\uE768", WallpaperType.AnimatedImg, "local.wallpaper_type_animated_img"),
        ("web", "\uE774", WallpaperType.Web, "local.wallpaper_type_web"),
    };

    #region properties
    public static ShellWindow? Instance { get; private set; }
    public static bool IsDarkMode { get; private set; } = true;
    public static Mode Mode { get; private set; } = Mode.Dark;
    public static string Theme { get; private set; } = "zinc";
    #endregion

    public ShellWindow()
    {
        InitializeComponent();
        Instance = this;

        _cacheShellConfig = Configer.Get<ShellConfig>();
        const double defaultWidth = 1200;
        const double defaultHeight = 780;
        if (_cacheShellConfig != null && _cacheShellConfig.Width > MinWidth && _cacheShellConfig.Height > MinHeight)
        {
            Width = _cacheShellConfig.Width;
            Height = _cacheShellConfig.Height;
            WindowState = _cacheShellConfig.WindowState;
        }
        else
        {
            Width = defaultWidth;
            Height = defaultHeight;
        }

        SourceInitialized += (_, _) => DwmHelper.Apply(this, IsDarkMode);
        PlayerBar.StatusUpdated += PlayerBar_StatusUpdated;
        Loaded += ShellWindow_Loaded;
        Closed += ShellWindow_Closed;

        ApplyTexts();
        BuildSidebar();
    }

    private void ShellWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (PageHost.Content == null)
            NavigateLocal(_currentCategory, force: true);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
        }), DispatcherPriority.ApplicationIdle);
    }

    private void ShellWindow_Closed(object? sender, EventArgs e)
    {
        try
        {
            var config = new ShellConfig
            {
                Width = Width,
                Height = Height,
                WindowState = WindowState
            };
            Configer.Set(config, out _, true);
        }
        catch (Exception ex)
        {
            _logger.Warn(ex, "Save ShellConfig failed");
        }
        if (Instance == this)
            Instance = null;
    }

    #region static public API

    public static bool ShouldAppsUseDarkMode()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key != null)
            {
                object? value = key.GetValue("AppsUseLightTheme", -1);
                if (value is int appsUseLightTheme)
                {
                    if (appsUseLightTheme == 0)
                        return true;
                    if (appsUseLightTheme == 1)
                        return false;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Info(ex);
        }
        return true;
    }

    public static void SetTheme(string theme, Mode mode)
    {
        Mode = mode;
        Theme = theme;

        SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
        Mode resolved = mode;
        if (mode == Mode.System)
        {
            resolved = ShouldAppsUseDarkMode() ? Mode.Dark : Mode.Light;
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
        }

        IsDarkMode = resolved == Mode.Dark;
        ThemePalette.Apply(theme, IsDarkMode);
        // 同步原生标题栏明暗（Win11 深色标题栏）
        Instance?.Dispatcher.BeginInvoke(new Action(() => DwmHelper.Apply(Instance, IsDarkMode)));
    }

    private static void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Mode == Mode.System)
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() => SetTheme(Theme, Mode)));
        }
    }

    /// <summary>显示主窗口并导航到指定路由（null=本地壁纸，settings=设置，about=关于）。</summary>
    public static void ShowShell(string? route = null)
    {
        void Run()
        {
            Instance ??= new ShellWindow();
            var w = Instance;
            if (w.WindowState == WindowState.Minimized)
                w.WindowState = WindowState.Normal;
            w.Show();
            w.Activate();
            w.ShowRoute(route);
        }

        var app = Application.Current;
        if (app == null)
            return;
        if (app.Dispatcher.CheckAccess())
            Run();
        else
            app.Dispatcher.BeginInvoke(new Action(Run));
    }

    public static void NotifyLibraryChanged()
    {
        Instance?.Dispatcher.BeginInvoke(new Action(() =>
        {
            Instance?._localView?.RefreshAsync();
        }));
    }

    public static void NotifyDisplayChanged()
    {
        Instance?.Dispatcher.BeginInvoke(new Action(() =>
        {
            Instance?._localView?.RefreshAsync();
            Instance?.PlayerBar.RefreshNowAsync();
        }));
    }

    #endregion

    #region navigation

    private void ShowRoute(string? route)
    {
        if (string.Equals(route, "settings", StringComparison.OrdinalIgnoreCase))
            NavigateSettings(0);
        else if (string.Equals(route, "about", StringComparison.OrdinalIgnoreCase))
            NavigateAbout();
        else
            NavigateLocal(null);
    }

    private void NavigateLocal(WallpaperType? category, bool force = false)
    {
        if (!force && _currentRoute == "local" && _currentCategory == category && _localView != null)
        {
            CheckCategoryButton(category);
            return;
        }

        _currentRoute = "local";
        _currentCategory = category;
        CheckCategoryButton(category);

        if (_localView == null)
        {
            _localView = new LocalWallpapersView();
            _localView.LibraryChanged += (_, _) => UpdateCategoryCounts();
            _localView.OpenWallpaperSettingsRequested += (_, _) => NavigateSettings(1);
            _localView.PlaybackChanged += (_, _) => _ = PlayerBar.RefreshNowAsync();
        }

        if (PageHost.Content != _localView)
            PageHost.Content = _localView;
        _localView.SetCategory(category);
        UpdatePlayerBarVisibility();
    }

    private void NavigateSettings(int tab = 0)
    {
        _currentRoute = "settings";
        SetSidebarChecked(settings: true, about: false);
        ClearCategoryChecks();

        _settingsView ??= new SettingsView();
        if (PageHost.Content != _settingsView)
            PageHost.Content = _settingsView;
        _settingsView.SelectTab(tab);
        UpdatePlayerBarVisibility();
    }

    private void NavigateAbout()
    {
        _currentRoute = "about";
        SetSidebarChecked(settings: false, about: true);
        ClearCategoryChecks();

        _aboutView ??= new AboutView();
        if (PageHost.Content != _aboutView)
            PageHost.Content = _aboutView;
        _aboutView.Activate();
        UpdatePlayerBarVisibility();
    }

    private void NavSettings_Checked(object sender, RoutedEventArgs e)
    {
        if (!_suppressNav)
            NavigateSettings(0);
    }

    private void NavAbout_Checked(object sender, RoutedEventArgs e)
    {
        if (!_suppressNav)
            NavigateAbout();
    }

    private void SetSidebarChecked(bool settings, bool about)
    {
        _suppressNav = true;
        NavSettings.IsChecked = settings;
        NavAbout.IsChecked = about;
        _suppressNav = false;
    }

    private void ClearCategoryChecks()
    {
        _suppressNav = true;
        foreach (var item in _categoryButtons.Values)
            item.Button.IsChecked = false;
        _suppressNav = false;
    }

    private void CheckCategoryButton(WallpaperType? category)
    {
        string key = GetCategoryKey(category);
        if (!_categoryButtons.TryGetValue(key, out var item))
            return;
        _suppressNav = true;
        NavSettings.IsChecked = false;
        NavAbout.IsChecked = false;
        item.Button.IsChecked = true;
        _suppressNav = false;
    }

    private static string GetCategoryKey(WallpaperType? category)
    {
        return category switch
        {
            WallpaperType.Playlist => "playlist",
            WallpaperType.Img => "img",
            WallpaperType.Video => "video",
            WallpaperType.AnimatedImg => "animated",
            WallpaperType.Web => "web",
            _ => "all",
        };
    }

    /// <summary>语言切换后刷新界面文字（设置页切换语言时调用）。</summary>
    public void OnLanguageChanged()
    {
        ApplyTexts();
        RefreshSidebarTexts();

        string route = _currentRoute;
        WallpaperType? category = _currentCategory;
        int tab = _settingsView?.CurrentTab ?? 0;

        _localView = null;
        _settingsView = null;
        _aboutView = null;
        PageHost.Content = null;

        if (route == "settings")
            NavigateSettings(tab);
        else if (route == "about")
            NavigateAbout();
        else
            NavigateLocal(category, force: true);
    }

    #endregion

    #region sidebar

    private void ApplyTexts()
    {
        Title = Loc.Get("common.app_name");
        tbNavSettings.Text = Loc.Get("common.settings");
        tbNavAbout.Text = Loc.Get("common.about");
        tbLoading.Text = Loc.Get("common.app_name");
        System.Windows.Automation.AutomationProperties.SetName(NavSettings, Loc.Get("common.settings"));
        System.Windows.Automation.AutomationProperties.SetName(NavAbout, Loc.Get("common.about"));
        PlayerBar?.RefreshTexts();
    }

    private void BuildSidebar()
    {
        CategoryPanel.Children.Clear();
        _categoryButtons.Clear();
        foreach (var cat in Categories)
        {
            var button = new RadioButton
            {
                GroupName = "SideNav",
                Style = (Style)FindResource("SidebarRadio"),
                Tag = cat.Type,
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new TextBlock
            {
                Text = cat.Glyph,
                FontFamily = (FontFamily)FindResource("IconFont"),
                FontSize = 15,
                Width = 22,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var label = new TextBlock
            {
                Text = Loc.Get(cat.LabelKey),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, Loc.Get(cat.LabelKey));
            var count = new TextBlock
            {
                Text = string.Empty,
                FontSize = 11,
                Opacity = 0.75,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(label, 1);
            Grid.SetColumn(count, 2);
            grid.Children.Add(icon);
            grid.Children.Add(label);
            grid.Children.Add(count);
            button.Content = grid;

            WallpaperType? captured = cat.Type;
            button.Checked += (s, e) =>
            {
                if (!_suppressNav)
                    NavigateLocal(captured);
            };

            CategoryPanel.Children.Add(button);
            _categoryButtons[cat.Key] = (button, label, count);
        }
    }

    private void RefreshSidebarTexts()
    {
        foreach (var cat in Categories)
        {
            if (_categoryButtons.TryGetValue(cat.Key, out var item))
                item.Label.Text = Loc.Get(cat.LabelKey);
        }
    }

    private void UpdateCategoryCounts()
    {
        if (_localView == null)
            return;
        var total = _localView.TotalCount;
        var counts = _localView.TypeCounts;
        foreach (var cat in Categories)
        {
            if (!_categoryButtons.TryGetValue(cat.Key, out var item))
                continue;
            int n = cat.Type == null ? total : (counts.TryGetValue(cat.Type.Value, out int c) ? c : 0);
            item.Count.Text = n > 0 ? n.ToString() : string.Empty;
        }
    }

    #endregion

    #region player bar

    private void PlayerBar_StatusUpdated(object? sender, PlayingStatus status)
    {
        _localView?.UpdatePlaying(status);
        UpdatePlayerBarVisibility(status);
    }

    private void UpdatePlayerBarVisibility(PlayingStatus? status = null)
    {
        status ??= PlayerBar.LastStatus;
        bool anyPlaying = status != null && status.Wallpapers.Count > 0;
        PlayerBarHost.Visibility = anyPlaying && _currentRoute == "local" ? Visibility.Visible : Visibility.Collapsed;
    }

    #endregion

}
