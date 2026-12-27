using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Client.Apps;
using WallpaperCore;

namespace Client.UI.Dialogs;

/// <summary>
/// 播放列表选择壁纸弹窗：勾选已有壁纸，或在弹窗内直接「新建壁纸」（导入文件创建一张新壁纸）
/// 并自动勾选加入列表——解决原来只能从现有壁纸里选的问题。
/// </summary>
public partial class SelectWallpaperDialog : Window
{
    private sealed class Item
    {
        public Wallpaper Wallpaper = null!;
        public string Key = string.Empty;
        public Border Card = null!;
        public CheckBox CheckBox = null!;
    }

    private readonly List<Item> _items = new();
    private readonly HashSet<string> _selected = new(StringComparer.OrdinalIgnoreCase);
    private bool _loading;

    public List<Wallpaper> SelectedWallpapers { get; private set; } = new();

    public SelectWallpaperDialog(IEnumerable<Wallpaper>? initialSelected = null)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DwmHelper.Apply(this, ThemePalette.IsDark);

        Title = Loc.Get("local.add_wallpaper_to_list");
        ChkAll.Content = Loc.Get("local.select_all");
        BtnNewWallpaper.Content = Loc.Get("local.create_new_wallpaper");
        BtnRefresh.Content = Loc.Get("refresh");
        BtnCancel.Content = Loc.Get("local.cancel");
        BtnConfirm.Content = Loc.Get("local.confirm");
        BtnNewWallpaper.ToolTip = Loc.Get("local.local_wallpaper_description");

        if (initialSelected != null)
        {
            foreach (var w in initialSelected)
            {
                string key = GetKey(w);
                if (!string.IsNullOrEmpty(key))
                    _selected.Add(key);
            }
        }

        Loaded += (_, _) => _ = RefreshAsync();
    }

    private static string GetKey(Wallpaper w)
    {
        return w.FilePath ?? w.FileName ?? w.Meta.Id ?? string.Empty;
    }

    private void LocalizeDynamic()
    {
        TbSelectedCount.Text = Loc.Format("local.wallpaper_count", _selected.Count);
    }

    private async Task RefreshAsync()
    {
        if (_loading)
            return;
        _loading = true;
        try
        {
            var all = await NativeApi.GetWallpapersAsync();
            var items = all
                .Where(w => w.Meta.Type != WallpaperType.Playlist && w.Meta.Type != WallpaperType.NotSupported)
                .Where(w => !string.IsNullOrEmpty(w.FilePath))
                .ToList();

            // 清理已不存在的选中项
            var keys = new HashSet<string>(items.Select(GetKey), StringComparer.OrdinalIgnoreCase);
            _selected.RemoveWhere(k => !keys.Contains(k));

            _items.Clear();
            CardsHost.Items.Clear();
            foreach (var w in items)
                AddItem(w);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Loc.Get("common.app_name"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _loading = false;
        }

        TbEmpty.Text = Loc.Get("local.no_wallpaper_found");
        TbEmpty.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateAllChecked();
        LocalizeDynamic();
    }

    private void AddItem(Wallpaper w)
    {
        string key = GetKey(w);
        var item = new Item { Wallpaper = w, Key = key };

        var card = new Border
        {
            Width = 196,
            Height = 158,
            Margin = new Thickness(8),
            CornerRadius = new CornerRadius(10),
            Background = (Brush)FindResource("CardBgBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Cursor = Cursors.Hand,
            ToolTip = w.Meta.Title,
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var imageHost = new Grid { ClipToBounds = true, Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x21, 0x2D)) };
        var image = CoverHelper.LoadImage(w.CoverPath ?? (w.Meta.Type == WallpaperType.Img || w.Meta.Type == WallpaperType.AnimatedImg ? w.FilePath : null), 320);
        if (image != null)
        {
            imageHost.Children.Add(new Image { Source = image, Stretch = Stretch.UniformToFill });
        }
        else
        {
            imageHost.Children.Add(new TextBlock
            {
                Text = CoverHelper.TypeLabel(w.Meta.Type),
                Foreground = Brushes.White,
                Opacity = 0.8,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        // 勾选框（左上角，实际点击由整张卡片代理）
        var chk = new CheckBox
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
            IsHitTestVisible = false,
            IsChecked = _selected.Contains(key),
            Style = (Style)FindResource("ThemeCheckBox"),
        };
        imageHost.Children.Add(chk);

        var title = new TextBlock
        {
            Text = w.Meta.Title ?? w.FileName ?? string.Empty,
            Margin = new Thickness(10, 7, 10, 8),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetRow(title, 1);
        grid.Children.Add(imageHost);
        grid.Children.Add(title);
        card.Child = grid;

        card.MouseLeftButtonUp += (_, e) =>
        {
            Toggle(item);
            e.Handled = true;
        };

        item.Card = card;
        item.CheckBox = chk;
        _items.Add(item);
        CardsHost.Items.Add(card);
        UpdateCardVisual(item);
    }

    private void Toggle(Item item)
    {
        if (_selected.Contains(item.Key))
            _selected.Remove(item.Key);
        else
            _selected.Add(item.Key);
        UpdateCardVisual(item);
        UpdateAllChecked();
        LocalizeDynamic();
    }

    private void UpdateCardVisual(Item item)
    {
        bool selected = _selected.Contains(item.Key);
        item.CheckBox.IsChecked = selected;
        item.Card.BorderBrush = selected ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("CardBorderBrush");
        item.Card.BorderThickness = selected ? new Thickness(2) : new Thickness(1);
    }

    private void UpdateAllChecked()
    {
        _loading = true;
        try
        {
            if (_items.Count == 0)
                ChkAll.IsChecked = false;
            else if (_items.All(i => _selected.Contains(i.Key)))
                ChkAll.IsChecked = true;
            else if (_items.All(i => !_selected.Contains(i.Key)))
                ChkAll.IsChecked = false;
            else
                ChkAll.IsChecked = null;
        }
        finally
        {
            _loading = false;
        }
    }

    private void ChkAll_Click(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        bool selectAll = ChkAll.IsChecked == true;
        _selected.Clear();
        if (selectAll)
        {
            foreach (var item in _items)
                _selected.Add(item.Key);
        }
        foreach (var item in _items)
            UpdateCardVisual(item);
        UpdateAllChecked();
        LocalizeDynamic();
    }

    private async void BtnNewWallpaper_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new WallpaperEditDialog(null) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        var created = dialog.ResultWallpaper;
        await RefreshAsync();

        // 自动勾选刚创建的新壁纸（按文件路径匹配；找不到时回退到标题匹配）
        Item? target = null;
        if (created != null)
        {
            string createdKey = GetKey(created);
            target = _items.FirstOrDefault(i => string.Equals(i.Key, createdKey, StringComparison.OrdinalIgnoreCase))
                ?? _items.FirstOrDefault(i => i.Wallpaper.Meta.Title == created.Meta.Title);
        }
        if (target != null)
        {
            _selected.Add(target.Key);
            UpdateCardVisual(target);
            UpdateAllChecked();
            LocalizeDynamic();
            target.Card.BringIntoView();
        }
    }

    private async void BtnRefresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        SelectedWallpapers = _items
            .Where(i => _selected.Contains(i.Key))
            .Select(i => i.Wallpaper)
            .ToList();
        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
