using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Client.Apps;
using Client.Apps.Configs;
using Client.Libs;
using Client.UI;
using GiantappWallpaper;
using Ookii.Dialogs.Wpf;
using WallpaperCore;
using WallpaperCore.Libs;
using ConfigWallpaper = Client.Apps.Configs.Wallpaper;

namespace Client.UI.Views;

/// <summary>
/// 原生设置页：常规（语言/开机启动/启动隐藏）、壁纸（目录/遮挡行为/遮挡忽略/默认播放器）、
/// 外观（明暗模式 + 12 套主题色）。所有修改即时保存并应用。
/// </summary>
public partial class SettingsView : UserControl
{
    private sealed class Option
    {
        public string Text { get; set; } = string.Empty;
        public object Value { get; set; } = string.Empty;
        public override string ToString() => Text;
    }

    private static readonly (string Code, string Name)[] Languages =
    {
        ("zh", "简体中文"), ("zh-Hant", "繁體中文"), ("en", "English"), ("es", "Español"),
        ("ar", "العربية"), ("hi", "हिन्दी"), ("pt-BR", "Português (Brasil)"), ("fr", "Français"),
        ("ja", "日本語"), ("de", "Deutsch"), ("ru", "Русский"), ("tr", "Türkçe"),
        ("id", "Bahasa Indonesia"), ("vi", "Tiếng Việt"), ("th", "ไทย"), ("bn", "বাংলা"),
        ("km", "ភាសាខ្មែរ"), ("ko", "한국어"), ("it", "Italiano"), ("pl", "Polski"),
        ("my", "မြန်မာ"), ("nl", "Nederlands"), ("he", "עברית"),
    };

    private General _general = new();
    private ConfigWallpaper _wallpaper = new();
    private Appearance _appearance = new();
    private List<string> _directories = new();
    private List<string> _ignores = new();
    private bool _loading;
    private bool _coveringBusy;
    private readonly DispatcherTimer _coveringTimer;
    private int _currentTab;

    public int CurrentTab => _currentTab;

    public SettingsView()
    {
        InitializeComponent();
        _coveringTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _coveringTimer.Tick += async (_, _) => await RefreshCoveringWindowsAsync();
        Loaded += (_, _) =>
        {
            _coveringTimer.Start();
            _ = RefreshCoveringWindowsAsync();
        };
        Unloaded += (_, _) => _coveringTimer.Stop();

        ApplyTexts();
        LoadConfig();
        PopulateAll();
        SelectTab(_currentTab);
    }

    private void ApplyTexts()
    {
        TbHeader.Text = Loc.Get("common.settings");
        TabGeneral.Content = Loc.Get("settings.general");
        TabWallpaper.Content = Loc.Get("settings.wallpaper");
        TabAppearance.Content = Loc.Get("settings.appearance");

        LbLanguage.Text = Loc.Get("settings.language");
        ChkAutoStart.Content = Loc.Get("settings.startup");
        ChkHideWindow.Content = Loc.Get("settings.minimize_on_startup");

        LbSaveDir.Text = Loc.Get("settings.save_directory");
        BtnAddDir.Content = Loc.Get("settings.add_directory");
        LbOther.Text = Loc.Get("settings.other_parameters");
        LbCovered.Text = Loc.Get("settings.wallpaper_obscured");
        LbDefaultPlayer.Text = Loc.Get("settings.defaultVideoPlayer");
        LbOcclusion.Text = Loc.Get("settings.occlusion_detection");
        LbCovering.Text = Loc.Get("settings.covering_window_list");
        LbIgnored.Text = Loc.Get("settings.ignored_window_classes");
        BtnAddIgnore.Content = Loc.Get("settings.add_ignore");
        TxtIgnore.ToolTip = Loc.Get("settings.ignore_hint");

        LbMode.Text = Loc.Get("settings.theme_mode");
        LbAccent.Text = Loc.Get("settings.color_picker");
        ModeSystem.Content = Loc.Get("settings.system");
        ModeLight.Content = Loc.Get("settings.light_mode");
        ModeDark.Content = Loc.Get("settings.dark_mode");
    }

    private void LoadConfig()
    {
        _general = Configer.Get<General>() ?? new();
        _wallpaper = Configer.Get<ConfigWallpaper>() ?? new();
        _appearance = Configer.Get<Appearance>() ?? new();
        _directories = _wallpaper.EnsureDirectories().ToList();
        _ignores = (_wallpaper.CoveredIgnoreStrings ?? Array.Empty<string>()).ToList();
    }

    private void PopulateAll()
    {
        _loading = true;
        try
        {
            // 语言
            CbLanguage.ItemsSource = Languages.Select(l => new Option { Text = l.Name, Value = l.Code }).ToList();
            CbLanguage.SelectedValue = _general.CurrentLan;

            ChkAutoStart.IsChecked = _general.AutoStart;
            ChkHideWindow.IsChecked = _general.HideWindow;

            // 遮挡行为
            CbCovered.ItemsSource = new List<Option>
            {
                new() { Text = Loc.Get("settings.continue_playback"), Value = WallpaperCoveredBehavior.None },
                new() { Text = Loc.Get("settings.pause_playback"), Value = WallpaperCoveredBehavior.Pause },
                new() { Text = Loc.Get("settings.stop_playback"), Value = WallpaperCoveredBehavior.Stop },
            };
            CbCovered.SelectedValue = _wallpaper.CoveredBehavior;

            CbDefaultPlayer.ItemsSource = new List<Option>
            {
                new() { Text = Loc.Get("local.mpv_player"), Value = VideoPlayer.MPV_Player },
                new() { Text = Loc.Get("local.default_player"), Value = VideoPlayer.Default_Player },
            };
            CbDefaultPlayer.SelectedValue = _wallpaper.DefaultVideoPlayer == VideoPlayer.Default_Player
                ? VideoPlayer.MPV_Player
                : _wallpaper.DefaultVideoPlayer;

            // 外观
            ModeSystem.IsChecked = _appearance.Mode == "system";
            ModeLight.IsChecked = _appearance.Mode == "light";
            ModeDark.IsChecked = _appearance.Mode == "dark" || (string.IsNullOrEmpty(_appearance.Mode));
            RebuildAccentButtons();
        }
        finally
        {
            _loading = false;
        }

        RebuildDirUi();
        RebuildIgnoreUi();
    }

    public void SelectTab(int tab)
    {
        if (tab < 0 || tab > 2)
            tab = 0;
        _currentTab = tab;
        _loading = true;
        try
        {
            TabGeneral.IsChecked = tab == 0;
            TabWallpaper.IsChecked = tab == 1;
            TabAppearance.IsChecked = tab == 2;
        }
        finally
        {
            _loading = false;
        }
        PanelGeneral.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelWallpaper.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelAppearance.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        if (tab == 1)
            _ = RefreshCoveringWindowsAsync();
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        if (ReferenceEquals(sender, TabGeneral))
            SelectTab(0);
        else if (ReferenceEquals(sender, TabWallpaper))
            SelectTab(1);
        else if (ReferenceEquals(sender, TabAppearance))
            SelectTab(2);
    }

    #region general

    private void CbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || CbLanguage.SelectedValue is not string lan)
            return;
        if (lan == _general.CurrentLan)
            return;
        _general.CurrentLan = lan;
        AppService.SaveGeneralConfig(_general);
        // 重建整个主界面文字（设置页也会被重建）
        (Window.GetWindow(this) as ShellWindow)?.OnLanguageChanged();
    }

    private void ChkGeneral_Click(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        _general.AutoStart = ChkAutoStart.IsChecked == true;
        _general.HideWindow = ChkHideWindow.IsChecked == true;
        AppService.SaveGeneralConfig(_general);
    }

    #endregion

    #region wallpaper settings

    private void RebuildDirUi()
    {
        DirPanel.Children.Clear();
        for (int i = 0; i < _directories.Count; i++)
        {
            int index = i;
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            row.Children.Add(new TextBlock
            {
                Text = Loc.Get(index == 0 ? "settings.save_wallpaper_directory" : "settings.wallpaper_directory"),
                FontSize = 11,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(0, 0, 0, 4),
            });

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var box = new TextBox
            {
                Text = _directories[index],
                Style = (Style)FindResource("ThemeTextBox"),
            };
            box.LostFocus += (_, _) => OnDirectoryEdited(index, box.Text);
            box.KeyDown += (_, ke) =>
            {
                if (ke.Key == System.Windows.Input.Key.Enter)
                    OnDirectoryEdited(index, box.Text);
            };

            var chooseBtn = new Button
            {
                Content = Loc.Get("settings.choose"),
                Style = (Style)FindResource("SecondaryButton"),
                Margin = new Thickness(8, 0, 0, 0),
            };
            chooseBtn.Click += (_, _) =>
            {
                string? picked = PickFolder(Window.GetWindow(this));
                if (!string.IsNullOrEmpty(picked))
                    OnDirectoryEdited(index, picked);
            };
            Grid.SetColumn(chooseBtn, 1);

            var removeBtn = new Button
            {
                Content = "\uE74D",
                Style = (Style)FindResource("IconButton"),
                Margin = new Thickness(6, 0, 0, 0),
                Visibility = _directories.Count > 1 ? Visibility.Visible : Visibility.Collapsed,
                ToolTip = Loc.Get("local.delete"),
            };
            removeBtn.Click += (_, _) =>
            {
                if (index >= 0 && index < _directories.Count && _directories.Count > 1)
                {
                    _directories.RemoveAt(index);
                    SaveDirectories();
                }
            };
            Grid.SetColumn(removeBtn, 2);

            grid.Children.Add(box);
            grid.Children.Add(chooseBtn);
            grid.Children.Add(removeBtn);
            row.Children.Add(grid);
            DirPanel.Children.Add(row);
        }
    }

    private void OnDirectoryEdited(int index, string? text)
    {
        if (_loading || index < 0 || index >= _directories.Count)
            return;
        string value = (text ?? string.Empty).Trim();
        if (value.Length == 0 || string.Equals(value, _directories[index], StringComparison.Ordinal))
            return;
        _directories[index] = value;
        SaveDirectories();
    }

    private void SaveDirectories()
    {
        _wallpaper.Directories = _directories.ToArray();
        AppService.SaveWallpaperConfig(_wallpaper);
        _wallpaper = Configer.Get<ConfigWallpaper>() ?? _wallpaper;
        _directories = _wallpaper.EnsureDirectories().ToList();
        _loading = true;
        try
        {
            RebuildDirUi();
        }
        finally
        {
            _loading = false;
        }
    }

    private static string? PickFolder(Window? owner)
    {
        if (!VistaFolderBrowserDialog.IsVistaFolderDialogSupported)
            return null;
        var dialog = new VistaFolderBrowserDialog
        {
            Description = Loc.Get("settings.wallpaper_directory"),
            UseDescriptionForTitle = true,
        };
        return dialog.ShowDialog(owner) == true ? dialog.SelectedPath : null;
    }

    private void BtnAddDir_Click(object sender, RoutedEventArgs e)
    {
        string? picked = PickFolder(Window.GetWindow(this));
        if (string.IsNullOrEmpty(picked))
            return;
        if (_directories.Any(d => string.Equals(d, picked, StringComparison.OrdinalIgnoreCase)))
            return;
        _directories.Add(picked!);
        SaveDirectories();
    }

    private void CbCovered_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || CbCovered.SelectedValue is not WallpaperCoveredBehavior behavior)
            return;
        if (_wallpaper.CoveredBehavior == behavior)
            return;
        _wallpaper.CoveredBehavior = behavior;
        AppService.SaveWallpaperConfig(_wallpaper);
    }

    private void CbDefaultPlayer_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || CbDefaultPlayer.SelectedValue is not VideoPlayer player)
            return;
        if (_wallpaper.DefaultVideoPlayer == player)
            return;
        _wallpaper.DefaultVideoPlayer = player;
        AppService.SaveWallpaperConfig(_wallpaper);
    }

    private void RebuildIgnoreUi()
    {
        IgnorePanel.Children.Clear();
        for (int i = 0; i < _ignores.Count; i++)
        {
            int index = i;
            var chip = new Border
            {
                Background = (Brush)FindResource("CardBgBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 4, 4, 4),
                Margin = new Thickness(0, 0, 8, 8),
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text = _ignores[index],
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                FontSize = 12,
            });
            var remove = new Button
            {
                Content = "\uE711",
                Style = (Style)FindResource("IconButton"),
                Width = 24,
                Height = 24,
                FontSize = 10,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = Loc.Get("local.delete"),
            };
            remove.Click += (_, _) =>
            {
                if (index >= 0 && index < _ignores.Count)
                {
                    _ignores.RemoveAt(index);
                    SaveIgnores();
                }
            };
            sp.Children.Add(remove);
            chip.Child = sp;
            IgnorePanel.Children.Add(chip);
        }
    }

    private void SaveIgnores()
    {
        _wallpaper.CoveredIgnoreStrings = _ignores.ToArray();
        AppService.SaveWallpaperConfig(_wallpaper);
        _wallpaper = Configer.Get<ConfigWallpaper>() ?? _wallpaper;
        _ignores = (_wallpaper.CoveredIgnoreStrings ?? Array.Empty<string>()).ToList();
        RebuildIgnoreUi();
    }

    private void AddIgnore(string? value)
    {
        string text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
            return;
        if (_ignores.Any(i => string.Equals(i, text, StringComparison.OrdinalIgnoreCase)))
            return;
        _ignores.Add(text);
        SaveIgnores();
    }

    private void BtnAddIgnore_Click(object sender, RoutedEventArgs e)
    {
        AddIgnore(TxtIgnore.Text);
        TxtIgnore.Text = string.Empty;
    }

    private async Task RefreshCoveringWindowsAsync()
    {
        if (_coveringBusy || PanelWallpaper.Visibility != Visibility.Visible)
            return;
        _coveringBusy = true;
        try
        {
            var list = await Task.Run(() => NativeApi.GetCoveringWindows());
            if (!IsLoaded)
                return;
            RebuildCoveringUi(list);
        }
        catch
        {
            // ignore
        }
        finally
        {
            _coveringBusy = false;
        }
    }

    private void RebuildCoveringUi(List<CoveringWindowInfo> list)
    {
        CoveringPanel.Children.Clear();
        if (list == null || list.Count == 0)
        {
            CoveringPanel.Children.Add(new TextBlock
            {
                Text = Loc.Get("settings.no_covering_windows"),
                FontSize = 12,
                Foreground = (Brush)FindResource("TextMutedBrush"),
                Margin = new Thickness(0, 2, 0, 4),
            });
            return;
        }
        foreach (var item in list)
        {
            var row = new Border
            {
                Background = (Brush)FindResource("CardBgBrush"),
                BorderBrush = (Brush)FindResource("CardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string text = $"{item.Screen} · {item.Title} · {item.ClassName}";
            var tb = new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = text,
            };
            var ignoreBtn = new Button
            {
                Content = Loc.Get("settings.ignore"),
                Style = (Style)FindResource("SecondaryButton"),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(10, 0, 0, 0),
                IsEnabled = !string.IsNullOrEmpty(item.ClassName),
            };
            string? className = item.ClassName;
            ignoreBtn.Click += (_, _) => AddIgnore(className);
            Grid.SetColumn(ignoreBtn, 1);
            grid.Children.Add(tb);
            grid.Children.Add(ignoreBtn);
            row.Child = grid;
            CoveringPanel.Children.Add(row);
        }
    }

    #endregion

    #region appearance

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        string mode = ReferenceEquals(sender, ModeSystem) ? "system"
            : ReferenceEquals(sender, ModeLight) ? "light"
            : "dark";
        if (string.Equals(_appearance.Mode, mode, StringComparison.OrdinalIgnoreCase))
            return;
        _appearance.Mode = mode;
        AppService.SaveAppearanceConfig(_appearance);
        RebuildAccentButtons();
    }

    private void RebuildAccentButtons()
    {
        AccentPanel.Children.Clear();
        var accentBrush = (Brush)FindResource("AccentBrush");
        foreach (var name in ThemePalette.AccentOrder)
        {
            bool selected = string.Equals(_appearance.Theme, name, StringComparison.OrdinalIgnoreCase);
            var btn = new Button
            {
                Style = (Style)FindResource("SecondaryButton"),
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(10, 6, 12, 6),
                BorderBrush = selected ? accentBrush : (Brush)FindResource("CardBorderBrush"),
                BorderThickness = selected ? new Thickness(2) : new Thickness(1),
                Tag = name,
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var swatch = new Ellipse
            {
                Width = 16,
                Height = 16,
                Fill = new SolidColorBrush(ThemePalette.GetAccentColor(name, ThemePalette.IsDark)),
                VerticalAlignment = VerticalAlignment.Center,
            };
            sp.Children.Add(swatch);
            sp.Children.Add(new TextBlock
            {
                Text = ThemePalette.GetLabel(name),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                FontSize = 12,
            });
            btn.Content = sp;
            System.Windows.Automation.AutomationProperties.SetName(btn, ThemePalette.GetLabel(name));
            string captured = name;
            btn.Click += (_, _) =>
            {
                _appearance.Theme = captured;
                AppService.SaveAppearanceConfig(_appearance);
                RebuildAccentButtons();
            };
            AccentPanel.Children.Add(btn);
        }
    }

    #endregion
}
