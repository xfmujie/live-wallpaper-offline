using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Client.Apps;
using Client.UI.Dialogs;
using WallpaperCore;

namespace Client.UI.Views;

/// <summary>
/// 本地壁纸分类页：按左侧分类（全部/列表/图片/视频/动图/网页）过滤展示卡片，
/// 支持搜索、播放、多屏应用、设置/编辑/删除/打开目录、拖拽导入与新建。
/// </summary>
public partial class LocalWallpapersView : UserControl
{
    private sealed class CardRef
    {
        public Wallpaper Wallpaper = null!;
        public Border Card = null!;
        public Border Badge = null!;
        public TextBlock BadgeText = null!;
        public string FormatBadge = string.Empty;
    }

    private List<Wallpaper> _all = new();
    private readonly List<CardRef> _cards = new();
    private WallpaperType? _category;
    private string _search = string.Empty;
    private PlayingStatus? _playingStatus;
    private bool _refreshing;
    private bool _loaded;

    public event EventHandler? LibraryChanged;
    public event EventHandler? OpenWallpaperSettingsRequested;
    public event EventHandler? PlaybackChanged;

    public int TotalCount => _all.Count;

    public Dictionary<WallpaperType, int> TypeCounts
    {
        get
        {
            var dict = new Dictionary<WallpaperType, int>();
            foreach (var w in _all)
            {
                dict.TryGetValue(w.Meta.Type, out int c);
                dict[w.Meta.Type] = c + 1;
            }
            return dict;
        }
    }

    public LocalWallpapersView()
    {
        InitializeComponent();
        ApplyTexts();
        Loaded += (_, _) =>
        {
            if (!_loaded)
            {
                _loaded = true;
                _ = RefreshAsync();
            }
        };
    }

    private void ApplyTexts()
    {
        TxtSearch.ToolTip = Loc.Get("local.search_placeholder");
        BtnCreateWallpaper.Content = Loc.Get("local.create_wallpaper");
        BtnCreatePlaylist.Content = Loc.Get("local.create_playlist");
        BtnEmptyCreate.Content = Loc.Get("local.create_wallpaper");
        BtnEmptyFolder.Content = Loc.Get("local.modify_folder");
        BtnCreateWallpaper.ToolTip = null;
    }

    public void SetCategory(WallpaperType? category)
    {
        _category = category;
        RebuildCards();
    }

    public async Task RefreshAsync()
    {
        if (_refreshing)
            return;
        _refreshing = true;
        try
        {
            var items = await NativeApi.GetWallpapersAsync();
            _all = items.Where(w => w.FilePath != null).ToList();
            _playingStatus = NativeApi.GetPlayingStatus();
            RebuildCards();
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>由主窗口播放状态定时器调用，仅更新卡片的高亮/播放标记，不重建界面。</summary>
    public void UpdatePlaying(PlayingStatus status)
    {
        _playingStatus = status;
        foreach (var c in _cards)
            UpdateCardPlayingVisual(c);
    }

    #region cards

    private bool IsPlaying(Wallpaper w, PlayingStatus? status)
    {
        if (status == null || status.Wallpapers.Count == 0)
            return false;
        return status.Wallpapers.Any(p =>
            (!string.IsNullOrEmpty(p.FilePath) && p.FilePath == w.FilePath) ||
            (!string.IsNullOrEmpty(p.Meta.Id) && p.Meta.Id == w.Meta.Id));
    }

    private void RebuildCards()
    {
        CardsHost.Items.Clear();
        _cards.Clear();

        string q = _search.Trim();
        var list = _all
            .Where(w => _category == null || w.Meta.Type == _category.Value)
            .Where(w => string.IsNullOrEmpty(q)
                || (w.Meta.Title ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                || (w.FileName ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();

        TbHeader.Text = _category == null
            ? Loc.Get("local.filter_all")
            : CoverHelper.TypeLabel(_category.Value);
        TbCount.Text = Loc.Format("local.wallpaper_count", list.Count);

        if (list.Count == 0)
        {
            Scroller.Visibility = Visibility.Collapsed;
            EmptyPanel.Visibility = Visibility.Visible;
            if (_all.Count == 0)
            {
                TbEmptyTitle.Text = Loc.Get("local.no_wallpaper_found");
                TbEmptyHint.Text = Loc.Get("local.you_can_create_wallpaper");
                BtnEmptyCreate.Visibility = Visibility.Visible;
                BtnEmptyFolder.Visibility = Visibility.Visible;
            }
            else
            {
                TbEmptyTitle.Text = _category != null
                    ? Loc.Get("local.no_wallpaper_in_category")
                    : Loc.Get("local.no_wallpaper_found");
                TbEmptyHint.Text = string.Empty;
                BtnEmptyCreate.Visibility = Visibility.Collapsed;
                BtnEmptyFolder.Visibility = Visibility.Collapsed;
            }
            return;
        }

        Scroller.Visibility = Visibility.Visible;
        EmptyPanel.Visibility = Visibility.Collapsed;
        foreach (var w in list)
        {
            var cardRef = CreateCard(w);
            _cards.Add(cardRef);
            CardsHost.Items.Add(cardRef.Card);
        }
    }

    private CardRef CreateCard(Wallpaper w)
    {
        const double cardWidth = 292;
        const double cardHeight = 182;

        string typeLabel = CoverHelper.TypeLabel(w.Meta.Type);
        string formatBadge = GetFormatBadge(w, typeLabel);

        var card = new Border
        {
            Width = cardWidth,
            Height = cardHeight,
            Margin = new Thickness(10),
            CornerRadius = new CornerRadius(12),
            Background = (Brush)FindResource("CardBgBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            Tag = w,
            ToolTip = Loc.Get("local.apply_to_all_screens"),
        };

        var grid = new Grid();

        // 封面（解码失败时显示占位块，例如系统缺少 WebP/AVIF 解码器）
        string? coverPath = GetCoverPath(w);
        var image = CoverHelper.LoadImage(coverPath, 520);
        if (image != null)
        {
            grid.Children.Add(new Image { Source = image, Stretch = Stretch.UniformToFill });
        }
        else
        {
            var placeholder = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x21, 0x2D)) };
            var sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            sp.Children.Add(new TextBlock
            {
                Text = GetTypeGlyph(w.Meta.Type),
                FontFamily = (FontFamily)FindResource("IconFont"),
                FontSize = 30,
                Foreground = Brushes.White,
                Opacity = 0.75,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            sp.Children.Add(new TextBlock
            {
                Text = typeLabel,
                FontSize = 12,
                Foreground = Brushes.White,
                Opacity = 0.8,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            placeholder.Child = sp;
            grid.Children.Add(placeholder);
        }

        // 底部渐变 + 标题
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.2));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb(0xD9, 0, 0, 0), 1));
        var bottom = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Padding = new Thickness(12, 28, 12, 10),
            Background = gradient,
        };
        var bottomGrid = new Grid();
        bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock
        {
            Text = w.Meta.Title ?? w.FileName ?? string.Empty,
            Foreground = Brushes.White,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var typeText = new TextBlock
        {
            Text = typeLabel,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        };
        Grid.SetColumn(typeText, 1);
        bottomGrid.Children.Add(title);
        bottomGrid.Children.Add(typeText);
        bottom.Child = bottomGrid;
        grid.Children.Add(bottom);

        // 左上角格式角标 / 播放中标记
        var badgeText = new TextBlock
        {
            Text = formatBadge,
            Foreground = Brushes.White,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
        };
        var badge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(10),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3, 8, 3),
            Background = new SolidColorBrush(Color.FromArgb(0xB3, 0x00, 0x00, 0x00)),
            Child = badgeText,
        };
        grid.Children.Add(badge);

        // 右上角悬停操作区：多屏应用 + 设置/编辑/文件夹/删除
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 8, 8, 0),
            Visibility = Visibility.Collapsed,
        };

        int screenCount = _playingStatus?.Screens?.Length ?? 0;
        if (screenCount > 1)
        {
            for (int i = 0; i < screenCount; i++)
            {
                int capturedScreen = i;
                var screenBtn = CreateCardButton((i + 1).ToString(), Loc.Format("local.apply_screen_effect", i + 1));
                screenBtn.Click += async (_, e) =>
                {
                    e.Handled = true;
                    await PlayAsync(w, capturedScreen);
                };
                actions.Children.Add(screenBtn);
            }
            actions.Children.Add(new Border { Width = 1, Margin = new Thickness(4, 4, 4, 4), Background = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)) });
        }

        var btnSetting = CreateCardButton("\uE713", Loc.Get("local.setting"));
        btnSetting.Click += (_, e) =>
        {
            e.Handled = true;
            OpenSettingDialog(w);
        };
        var btnEdit = CreateCardButton("\uE70F", Loc.Get("local.edit"));
        btnEdit.Click += (_, e) =>
        {
            e.Handled = true;
            _ = OpenEditDialogAsync(w);
        };
        var btnFolder = CreateCardButton("\uE838", Loc.Get("local.open_folder"));
        btnFolder.Click += (_, e) =>
        {
            e.Handled = true;
            if (!string.IsNullOrEmpty(w.FilePath))
                AppService.OpenFolder(w.FilePath!);
        };
        var btnDelete = CreateCardButton("\uE74D", Loc.Get("local.delete"));
        btnDelete.Click += (_, e) =>
        {
            e.Handled = true;
            _ = DeleteAsync(w);
        };
        actions.Children.Add(btnSetting);
        actions.Children.Add(btnEdit);
        actions.Children.Add(btnFolder);
        actions.Children.Add(btnDelete);
        grid.Children.Add(actions);

        card.MouseEnter += (_, _) => actions.Visibility = Visibility.Visible;
        card.MouseLeave += (_, _) => actions.Visibility = Visibility.Collapsed;
        card.MouseLeftButtonUp += async (_, e) =>
        {
            if (IsInsideButton(e.OriginalSource as DependencyObject))
                return;
            await PlayAsync(w, null);
        };

        card.Child = grid;

        var cardRef = new CardRef
        {
            Wallpaper = w,
            Card = card,
            Badge = badge,
            BadgeText = badgeText,
            FormatBadge = formatBadge,
        };
        UpdateCardPlayingVisual(cardRef);
        return cardRef;
    }

    private Button CreateCardButton(string content, string tooltip)
    {
        var button = new Button
        {
            Style = (Style)FindResource("CardIconButton"),
            Content = content,
            ToolTip = tooltip,
            Margin = new Thickness(3, 0, 0, 0),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, tooltip);
        return button;
    }

    private void UpdateCardPlayingVisual(CardRef c)
    {
        bool playing = IsPlaying(c.Wallpaper, _playingStatus);
        if (playing)
        {
            c.Card.BorderBrush = (Brush)FindResource("AccentBrush");
            c.Card.BorderThickness = new Thickness(2.5);
            c.Badge.Background = (Brush)FindResource("AccentBrush");
            c.BadgeText.Foreground = (Brush)FindResource("AccentTextBrush");
            c.BadgeText.Text = "▶ " + c.FormatBadge;
        }
        else
        {
            c.Card.BorderBrush = (Brush)FindResource("CardBorderBrush");
            c.Card.BorderThickness = new Thickness(1);
            c.Badge.Background = new SolidColorBrush(Color.FromArgb(0xB3, 0x00, 0x00, 0x00));
            c.BadgeText.Foreground = Brushes.White;
            c.BadgeText.Text = c.FormatBadge;
        }
    }

    private static string GetFormatBadge(Wallpaper w, string typeLabel)
    {
        if (w.Meta.Type == WallpaperType.Playlist)
            return typeLabel;
        string? ext = Path.GetExtension(w.FileName ?? w.FilePath ?? string.Empty);
        if (string.IsNullOrEmpty(ext))
            return typeLabel;
        return ext.TrimStart('.').ToUpperInvariant();
    }

    private static string GetTypeGlyph(WallpaperType type)
    {
        return type switch
        {
            WallpaperType.Img => "\uE91B",
            WallpaperType.AnimatedImg => "\uE768",
            WallpaperType.Video => "\uE714",
            WallpaperType.Web => "\uE774",
            WallpaperType.Exe => "\uE71D",
            WallpaperType.Playlist => "\uE8FD",
            _ => "\uE8A9",
        };
    }

    private static string? GetCoverPath(Wallpaper w)
    {
        if (!string.IsNullOrEmpty(w.CoverPath))
            return w.CoverPath;
        if (w.Meta.Type == WallpaperType.Img || w.Meta.Type == WallpaperType.AnimatedImg)
            return w.FilePath;
        return null;
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ButtonBase)
                return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    #endregion

    #region actions

    private async Task PlayAsync(Wallpaper w, int? screenIndex)
    {
        try
        {
            bool ok = await NativeApi.ShowWallpaperAsync(w, screenIndex);
            if (!ok)
                return;
            _playingStatus = NativeApi.GetPlayingStatus();
            foreach (var c in _cards)
                UpdateCardPlayingVisual(c);
            PlaybackChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private void OpenSettingDialog(Wallpaper w)
    {
        var dlg = new WallpaperSettingDialog(w) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
            _ = RefreshAsync();
    }

    private async Task OpenEditDialogAsync(Wallpaper w)
    {
        var dlg = new WallpaperEditDialog(w) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
            await RefreshAsync();
    }

    private async Task DeleteAsync(Wallpaper w)
    {
        var owner = Window.GetWindow(this);
        var res = MessageBox.Show(owner, Loc.Get("local.confirm_delete"), Loc.Get("local.delete_confirm"),
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (res != MessageBoxResult.OK)
            return;
        try
        {
            bool ok = NativeApi.DeleteWallpaper(w);
            if (!ok)
            {
                ShowError(Loc.Get("local.delete_failed"));
                return;
            }
            await RefreshAsync();
            PlaybackChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private void CreateWallpaper()
    {
        var dlg = new WallpaperEditDialog(null) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
            _ = RefreshAsync();
    }

    private void CreatePlaylist()
    {
        var dlg = new WallpaperEditDialog(null, WallpaperType.Playlist) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
            _ = RefreshAsync();
    }

    private void ShowError(string message)
    {
        var owner = Window.GetWindow(this);
        if (owner != null)
            MessageBox.Show(owner, message, Loc.Get("common.app_name"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    #endregion

    #region event handlers

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _search = TxtSearch.Text ?? string.Empty;
        BtnClearSearch.Visibility = string.IsNullOrEmpty(_search) ? Visibility.Collapsed : Visibility.Visible;
        RebuildCards();
    }

    private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
    {
        TxtSearch.Text = string.Empty;
    }

    private void BtnCreateWallpaper_Click(object sender, RoutedEventArgs e) => CreateWallpaper();

    private void BtnCreatePlaylist_Click(object sender, RoutedEventArgs e) => CreatePlaylist();

    private void BtnEmptyFolder_Click(object sender, RoutedEventArgs e) => OpenWallpaperSettingsRequested?.Invoke(this, EventArgs.Empty);

    private void View_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void View_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
            return;
        string? path = files.FirstOrDefault(f => File.Exists(f) && Wallpaper.IsSupportedFile(Path.GetExtension(f)));
        if (string.IsNullOrEmpty(path))
            return;
        var dlg = new WallpaperEditDialog(null, null, path) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
            _ = RefreshAsync();
    }

    #endregion
}
