using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Client.Apps;
using Microsoft.Win32;
using WallpaperCore;

namespace Client.UI.Dialogs;

/// <summary>
/// 创建/编辑壁纸与播放列表：
/// - 普通壁纸：本地文件选择（或拖入）→ 自动识别类型 → 生成封面 → 后端 CreateWallpaper/UpdateWallpaper
/// - 播放列表：通过 SelectWallpaperDialog 管理成员（该弹窗内支持「新建壁纸」直接导入新壁纸并加入）
/// </summary>
public partial class WallpaperEditDialog : Window
{
    private sealed class Option
    {
        public string Text { get; set; } = string.Empty;
        public object Value { get; set; } = WallpaperType.NotSupported;
        public override string ToString() => Text;
    }

    private readonly Wallpaper? _editing;
    private List<Wallpaper> _playlist = new();
    private string? _filePath;
    private string? _coverPath;
    private WallpaperType _detectedFileType = WallpaperType.NotSupported;
    private bool _suppressTypeChange;
    private bool _busy;

    /// <summary>保存成功后的壁纸（新建时为从磁盘重新枚举出的真实对象，便于调用方选中/刷新）。</summary>
    public Wallpaper? ResultWallpaper { get; private set; }

    public WallpaperEditDialog(Wallpaper? editing, WallpaperType? presetType = null, string? initialFile = null)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DwmHelper.Apply(this, ThemePalette.IsDark);
        _editing = editing;

        ApplyStaticTexts();
        BuildTypeOptions();
        InitializeState(presetType ?? WallpaperType.NotSupported);

        Loaded += (_, _) =>
        {
            if (_editing == null && !string.IsNullOrWhiteSpace(initialFile))
                _ = PickFileAsync(initialFile!);
        };
    }

    private void ApplyStaticTexts()
    {
        BtnCancel.Content = Loc.Get("local.cancel");
        BtnSave.Content = Loc.Get("local.save");
        LbTitle.Text = Loc.Get("local.input_title");
        LbType.Text = Loc.Get("local.wallpaper_type");
        TbPreviewHint.Text = Loc.Get("local.click_to_import_or_drag_file_here");
        BtnRemoveFile.Content = Loc.Get("local.delete");
    }

    private void BuildTypeOptions()
    {
        CbType.ItemsSource = new List<Option>
        {
            new() { Text = Loc.Get("local.wallpaper_type_auto_detect"), Value = WallpaperType.NotSupported },
            new() { Text = Loc.Get("local.wallpaper_type_img"), Value = WallpaperType.Img },
            new() { Text = Loc.Get("local.wallpaper_type_animated_img"), Value = WallpaperType.AnimatedImg },
            new() { Text = Loc.Get("local.wallpaper_type_video"), Value = WallpaperType.Video },
            new() { Text = Loc.Get("local.wallpaper_type_web"), Value = WallpaperType.Web },
            new() { Text = Loc.Get("local.wallpaper_type_exe"), Value = WallpaperType.Exe },
            new() { Text = Loc.Get("local.wallpaper_type_playlist"), Value = WallpaperType.Playlist },
        };
    }

    private void InitializeState(WallpaperType presetType)
    {
        _suppressTypeChange = true;
        try
        {
            if (_editing != null)
            {
                TxtTitle.Text = _editing.Meta.Title ?? string.Empty;
                WallpaperType type = _editing.Meta.Type;
                CbType.SelectedValue = type;
                CbType.IsEnabled = false; // 编辑时不允许切换类型，避免破坏已有文件

                if (_editing.Meta.IsPlaylist())
                {
                    _playlist = _editing.Meta.Wallpapers != null
                        ? new List<Wallpaper>(_editing.Meta.Wallpapers)
                        : new List<Wallpaper>();
                    RebuildPlaylistUi();
                }
                else
                {
                    _filePath = _editing.FilePath;
                    _detectedFileType = type;
                    _coverPath = !string.IsNullOrEmpty(_editing.CoverPath) && File.Exists(_editing.CoverPath)
                        ? _editing.CoverPath
                        : _editing.FilePath;
                    UpdateFileUi();
                    SetPreviewImage(_coverPath != null ? CoverHelper.LoadImage(_coverPath, 520) : null);
                }
            }
            else
            {
                CbType.SelectedValue = presetType;
                UpdateFileUi();
                if (presetType == WallpaperType.Playlist)
                    RebuildPlaylistUi();
            }
        }
        finally
        {
            _suppressTypeChange = false;
        }
        ApplyPanelVisibility();
        UpdateHeaderTexts();
    }

    private WallpaperType GetSelectedType()
    {
        return CbType.SelectedValue is WallpaperType t ? t : WallpaperType.NotSupported;
    }

    private void ApplyPanelVisibility()
    {
        bool isPlaylist = GetSelectedType() == WallpaperType.Playlist;
        FilePanel.Visibility = isPlaylist ? Visibility.Collapsed : Visibility.Visible;
        PlaylistPanel.Visibility = isPlaylist ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateHeaderTexts()
    {
        bool editing = _editing != null;
        bool isPlaylist = GetSelectedType() == WallpaperType.Playlist;
        Title = editing
            ? Loc.Get(isPlaylist ? "local.edit_list" : "local.edit_wallpaper")
            : Loc.Get(isPlaylist ? "local.create_playlist" : "local.create_wallpaper");
        TbSub.Text = Loc.Get(isPlaylist ? "local.local_list_description" : "local.local_wallpaper_description");
    }

    private void UpdateFileUi()
    {
        TbFileName.Text = _filePath != null ? Path.GetFileName(_filePath) : string.Empty;
        BtnRemoveFile.Visibility = _filePath != null ? Visibility.Visible : Visibility.Collapsed;
        BtnChooseFile.Content = _filePath == null ? Loc.Get("local.choose_file") : Loc.Get("local.change_file");
    }

    private void SetPreviewImage(BitmapSource? image)
    {
        ImgPreview.Source = image;
        PreviewPlaceholder.Visibility = image == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetBusy(bool busy, string? text)
    {
        _busy = busy;
        BusyOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        TbBusy.Text = text ?? string.Empty;
        BtnSave.IsEnabled = !busy;
        BtnChooseFile.IsEnabled = !busy;
    }

    #region file picking

    private static string BuildFilter()
    {
        static string Exts(IEnumerable<string> exts) => string.Join(";", exts.Select(e => "*" + e));
        string all = Exts(new[]
        {
            Wallpaper.ImgExtension, Wallpaper.VideoExtension, Wallpaper.AnimatedImgExtension,
            Wallpaper.WebExtension, Wallpaper.ExeExtension
        }.SelectMany(x => x));
        return $"{Loc.Get("local.wallpaper_type")}|{all}|" +
               $"{Loc.Get("local.wallpaper_type_img")}|{Exts(Wallpaper.ImgExtension)}|" +
               $"{Loc.Get("local.wallpaper_type_video")}|{Exts(Wallpaper.VideoExtension)}|" +
               $"{Loc.Get("local.wallpaper_type_animated_img")}|{Exts(Wallpaper.AnimatedImgExtension)}|" +
               $"{Loc.Get("local.wallpaper_type_web")}|{Exts(Wallpaper.WebExtension)}|" +
               "*.*|*.*";
    }

    private void ChooseFile()
    {
        if (_busy)
            return;
        var dialog = new OpenFileDialog
        {
            Multiselect = false,
            Filter = BuildFilter(),
        };
        if (dialog.ShowDialog(this) == true)
            _ = PickFileAsync(dialog.FileName);
    }

    private async Task PickFileAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;
        var resolved = Wallpaper.ResolveType(Path.GetExtension(path));
        if (resolved == WallpaperType.NotSupported)
        {
            ShowError(Loc.Get("local.create_failed_format_not_supported"));
            return;
        }

        bool fileChanged = !string.Equals(path, _filePath, StringComparison.OrdinalIgnoreCase);
        _filePath = path;
        _detectedFileType = resolved;
        UpdateFileUi();

        if (string.IsNullOrWhiteSpace(TxtTitle.Text))
            TxtTitle.Text = Path.GetFileNameWithoutExtension(path);

        // 编辑已有壁纸且文件未更换：沿用旧封面，无需重新生成
        bool keepOldCover = _editing != null && !_editing.Meta.IsPlaylist()
            && string.Equals(path, _editing.FilePath, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(_editing.CoverPath) && File.Exists(_editing.CoverPath);
        if (keepOldCover)
        {
            _coverPath = _editing!.CoverPath;
            SetPreviewImage(CoverHelper.LoadImage(_coverPath, 520));
            return;
        }

        // 更换文件时清理旧的临时封面
        if (fileChanged && CoverHelper.IsTempCover(_coverPath))
            CoverHelper.TryDelete(_coverPath);

        var wantedType = GetSelectedType();
        var typeForCover = wantedType == WallpaperType.NotSupported || wantedType == WallpaperType.Playlist
            ? resolved
            : wantedType;

        SetBusy(true, Loc.Get("local.importing"));
        try
        {
            string cover = await CoverHelper.GenerateCoverForFileAsync(path, typeForCover, Path.GetFileNameWithoutExtension(path));
            _coverPath = cover;
            SetPreviewImage(CoverHelper.LoadImage(cover, 520));
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            SetBusy(false, null);
        }
    }

    #endregion

    #region playlist

    private void RebuildPlaylistUi()
    {
        PlaylistHost.Items.Clear();
        LbAddWallpaper.Text = _playlist.Count == 0
            ? Loc.Get("local.set_wallpaper_list")
            : Loc.Get("local.add_wallpaper");
        System.Windows.Automation.AutomationProperties.SetName(BtnAddWallpaper, LbAddWallpaper.Text);

        for (int i = 0; i < _playlist.Count; i++)
            PlaylistHost.Items.Add(CreatePlaylistItem(_playlist[i], i));
    }

    private FrameworkElement CreatePlaylistItem(Wallpaper w, int index)
    {
        var card = new Border
        {
            Width = 150,
            Margin = new Thickness(6),
            CornerRadius = new CornerRadius(9),
            Background = (Brush)FindResource("CardBgBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            ToolTip = w.Meta.Title,
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(88) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var imageHost = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x21, 0x2D)) };
        var cover = CoverHelper.LoadImage(w.CoverPath ?? ((w.Meta.Type == WallpaperType.Img || w.Meta.Type == WallpaperType.AnimatedImg) ? w.FilePath : null), 300);
        if (cover != null)
        {
            imageHost.Children.Add(new Image { Source = cover, Stretch = Stretch.UniformToFill });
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

        var removeBtn = new Button
        {
            Style = (Style)FindResource("CardIconButton"),
            Content = "\uE711",
            Width = 24,
            Height = 24,
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 5, 5, 0),
            ToolTip = Loc.Get("local.delete"),
        };
        removeBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (index >= 0 && index < _playlist.Count)
            {
                _playlist.RemoveAt(index);
                RebuildPlaylistUi();
            }
        };
        imageHost.Children.Add(removeBtn);

        var title = new TextBlock
        {
            Text = w.Meta.Title ?? w.FileName ?? string.Empty,
            Margin = new Thickness(8, 5, 8, 7),
            FontSize = 11,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetRow(title, 1);
        grid.Children.Add(imageHost);
        grid.Children.Add(title);
        card.Child = grid;
        return card;
    }

    private void OpenSelectDialog()
    {
        var dialog = new SelectWallpaperDialog(_playlist) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _playlist = dialog.SelectedWallpapers;
            RebuildPlaylistUi();
        }
    }

    private void BtnAddWallpaper_Click(object sender, RoutedEventArgs e)
    {
        OpenSelectDialog();
    }

    #endregion

    #region save

    private static void CleanTempCover(string? cover)
    {
        if (CoverHelper.IsTempCover(cover))
            CoverHelper.TryDelete(cover);
    }

    private static async Task<HashSet<string>> SnapshotPathsAsync()
    {
        var items = await NativeApi.GetWallpapersAsync();
        return new HashSet<string>(
            items.Where(w => !string.IsNullOrEmpty(w.FilePath)).Select(w => w.FilePath!),
            StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<Wallpaper?> FindCreatedAsync(HashSet<string> beforePaths)
    {
        var after = await NativeApi.GetWallpapersAsync();
        return after.FirstOrDefault(w => !string.IsNullOrEmpty(w.FilePath) && !beforePaths.Contains(w.FilePath!));
    }

    private async void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;
        try
        {
            var selectedType = GetSelectedType();
            if (_editing == null)
            {
                if (selectedType == WallpaperType.Playlist)
                    await CreatePlaylistAsync();
                else
                    await CreateWallpaperAsync(selectedType);
            }
            else if (_editing.Meta.IsPlaylist())
            {
                await UpdatePlaylistAsync();
            }
            else
            {
                await UpdateWallpaperAsync();
            }
        }
        catch (Exception ex)
        {
            SetBusy(false, null);
            ShowError(ex.Message);
        }
    }

    private async Task CreateWallpaperAsync(WallpaperType selectedType)
    {
        if (string.IsNullOrEmpty(_filePath) || !File.Exists(_filePath))
        {
            ShowError(Loc.Get("local.file_not_selected"));
            return;
        }
        var type = selectedType == WallpaperType.NotSupported ? _detectedFileType : selectedType;
        if (type == WallpaperType.NotSupported || type == WallpaperType.Playlist)
        {
            ShowError(Loc.Get("local.create_failed_format_not_supported"));
            return;
        }

        string title = TxtTitle.Text.Trim();
        if (string.IsNullOrEmpty(title))
            title = Path.GetFileNameWithoutExtension(_filePath);
        if (string.IsNullOrEmpty(title))
            title = Loc.Get("local.default_title");

        SetBusy(true, Loc.Get("local.creating"));
        string cover = await CoverHelper.GenerateCoverForFileAsync(_filePath!, type, title);
        var before = await SnapshotPathsAsync();

        var wallpaper = new Wallpaper(_filePath) { CoverPath = cover };
        wallpaper.Meta.Title = title;
        wallpaper.Meta.Type = type;

        bool ok = NativeApi.CreateWallpaper(wallpaper);
        if (!ok)
        {
            CleanTempCover(cover);
            SetBusy(false, null);
            ShowError(Loc.Get("local.create_failed_format_not_supported"));
            return;
        }

        ResultWallpaper = await FindCreatedAsync(before);
        CleanTempCover(cover);
        SetBusy(false, null);
        DialogResult = true;
    }

    private async Task UpdateWallpaperAsync()
    {
        if (_editing == null)
            return;
        if (string.IsNullOrEmpty(_filePath) || !File.Exists(_filePath))
        {
            ShowError(Loc.Get("local.file_not_selected"));
            return;
        }

        string title = TxtTitle.Text.Trim();
        if (string.IsNullOrEmpty(title))
            title = Loc.Get("local.default_title");

        SetBusy(true, Loc.Get("local.saving"));
        var newWallpaper = (Wallpaper)_editing.Clone();
        newWallpaper.Meta.Title = title;
        newWallpaper.Meta.Type = _editing.Meta.Type;

        bool fileChanged = !string.Equals(_filePath, _editing.FilePath, StringComparison.OrdinalIgnoreCase);
        string cover;
        if (fileChanged)
        {
            newWallpaper.FilePath = _filePath;
            cover = await CoverHelper.GenerateCoverForFileAsync(_filePath!, _editing.Meta.Type, title);
            newWallpaper.CoverPath = cover;
        }
        else
        {
            newWallpaper.FilePath = _editing.FilePath;
            if (!string.IsNullOrEmpty(_coverPath) && File.Exists(_coverPath))
            {
                cover = _coverPath!;
            }
            else
            {
                cover = await CoverHelper.GenerateCoverForFileAsync(_filePath!, _editing.Meta.Type, title);
            }
            newWallpaper.CoverPath = cover;
        }

        bool ok = NativeApi.UpdateWallpaper(newWallpaper, _editing);
        if (!ok)
        {
            SetBusy(false, null);
            ShowError(Loc.Get("local.update_failed_format_not_supported"));
            return;
        }

        if (fileChanged)
            CleanTempCover(cover);
        ResultWallpaper = newWallpaper;
        SetBusy(false, null);
        DialogResult = true;
    }

    private async Task CreatePlaylistAsync()
    {
        if (_playlist.Count == 0)
        {
            ShowError(Loc.Get("local.empty_wallpaper_not_allowed_in_list_mode"));
            return;
        }

        string title = TxtTitle.Text.Trim();
        if (string.IsNullOrEmpty(title))
            title = Loc.Get("local.unnamed_list");

        SetBusy(true, Loc.Get("local.creating"));
        string cover = CoverHelper.CreatePlaylistCover(_playlist, title);
        var before = await SnapshotPathsAsync();

        var wallpaper = new Wallpaper(null) { CoverPath = cover };
        wallpaper.Meta.Title = title;
        wallpaper.Meta.Type = WallpaperType.Playlist;
        wallpaper.Meta.Wallpapers = new List<Wallpaper>(_playlist);

        bool ok = NativeApi.CreateWallpaper(wallpaper);
        if (!ok)
        {
            CleanTempCover(cover);
            SetBusy(false, null);
            ShowError(Loc.Get("local.create_failed_format_not_supported"));
            return;
        }

        ResultWallpaper = await FindCreatedAsync(before);
        CleanTempCover(cover);
        SetBusy(false, null);
        DialogResult = true;
    }

    private async Task UpdatePlaylistAsync()
    {
        if (_editing == null)
            return;
        if (_playlist.Count == 0)
        {
            ShowError(Loc.Get("local.empty_wallpaper_not_allowed_in_list_mode"));
            return;
        }

        string title = TxtTitle.Text.Trim();
        if (string.IsNullOrEmpty(title))
            title = Loc.Get("local.unnamed_list");

        SetBusy(true, Loc.Get("local.saving"));
        var newWallpaper = (Wallpaper)_editing.Clone();
        newWallpaper.Meta.Title = title;
        newWallpaper.Meta.Type = WallpaperType.Playlist;
        newWallpaper.Meta.Wallpapers = new List<Wallpaper>(_playlist);
        newWallpaper.FilePath = _editing.FilePath;

        string cover = CoverHelper.CreatePlaylistCover(_playlist, title);
        newWallpaper.CoverPath = cover;

        bool ok = NativeApi.UpdateWallpaper(newWallpaper, _editing);
        CleanTempCover(cover);
        if (!ok)
        {
            SetBusy(false, null);
            ShowError(Loc.Get("local.update_failed_format_not_supported"));
            return;
        }

        ResultWallpaper = newWallpaper;
        SetBusy(false, null);
        DialogResult = true;
    }

    private void ShowError(string message)
    {
        MessageBox.Show(this, message, Loc.Get("common.app_name"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    #endregion

    #region event handlers

    private void CbType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressTypeChange)
            return;
        ApplyPanelVisibility();
        UpdateHeaderTexts();
    }

    private void BtnChooseFile_Click(object sender, RoutedEventArgs e) => ChooseFile();

    private void PreviewBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_busy)
            return;
        ChooseFile();
    }

    private void PreviewBorder_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void PreviewBorder_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            _ = PickFileAsync(files[0]);
    }

    private void BtnRemoveFile_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;
        if (CoverHelper.IsTempCover(_coverPath))
            CoverHelper.TryDelete(_coverPath);
        _filePath = null;
        _coverPath = null;
        _detectedFileType = WallpaperType.NotSupported;
        UpdateFileUi();
        SetPreviewImage(null);
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    #endregion
}
