using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WallpaperCore;

namespace Client.UI;

/// <summary>
/// 封面加载与生成（替代原前端 &lt;canvas&gt;/&lt;video&gt; 的封面合成）：
/// - 卡片封面：WPF 解码失败（webp/avif 无系统解码器）时返回 null，由界面显示占位块
/// - 视频封面：mpv 首帧截图（WallpaperApi.TakeScreenshot）
/// - 播放列表封面：取前 4 张壁纸封面拼成 2×2 宫格
/// - 兜底：纯 WPF 绘制渐变占位封面，不依赖任何外部图片解码器
/// </summary>
public static class CoverHelper
{
    private const int PlaylistCoverWidth = 800;
    private const int PlaylistCoverHeight = 500;

    private static readonly object _cacheLock = new();
    private static readonly Dictionary<string, (DateTime Stamp, BitmapSource? Image)> _cache = new();

    public static BitmapSource? LoadImage(string? path, int decodeWidth = 480)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        DateTime stamp;
        try
        {
            stamp = File.GetLastWriteTimeUtc(path);
        }
        catch
        {
            return null;
        }

        string cacheKey = path + "|" + decodeWidth;
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(cacheKey, out var hit) && hit.Stamp == stamp)
                return hit.Image;
        }

        BitmapSource? image = null;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = Math.Max(64, decodeWidth);
            bmp.StreamSource = fs;
            bmp.EndInit();
            bmp.Freeze();
            image = bmp;
        }
        catch
        {
            image = null;
        }

        lock (_cacheLock)
        {
            _cache[cacheKey] = (stamp, image);
        }
        return image;
    }

    public static void InvalidateCache()
    {
        lock (_cacheLock)
        {
            _cache.Clear();
        }
    }

    public static string TypeLabel(WallpaperType type)
    {
        return type switch
        {
            WallpaperType.Img => Loc.Get("local.wallpaper_type_img"),
            WallpaperType.AnimatedImg => Loc.Get("local.wallpaper_type_animated_img"),
            WallpaperType.Video => Loc.Get("local.wallpaper_type_video"),
            WallpaperType.Web => Loc.Get("local.wallpaper_type_web"),
            WallpaperType.Exe => Loc.Get("local.wallpaper_type_exe"),
            WallpaperType.Playlist => Loc.Get("local.wallpaper_type_playlist"),
            _ => string.Empty,
        };
    }

    /// <summary>为新导入/编辑的壁纸生成封面文件路径（图片直接用自身，视频用 mpv 截图，失败则绘制占位封面）。</summary>
    public static async Task<string> GenerateCoverForFileAsync(string filePath, WallpaperType type, string title)
    {
        if (type == WallpaperType.Img || type == WallpaperType.AnimatedImg)
        {
            if (LoadImage(filePath, 640) != null)
                return filePath;
            return CreatePlaceholderCover(title, TypeLabel(type));
        }

        if (type == WallpaperType.Video)
        {
            string tmp = NewTempCoverPath();
            bool ok = await Task.Run(() =>
            {
                try
                {
                    return WallpaperApi.TakeScreenshot(filePath, tmp);
                }
                catch
                {
                    return false;
                }
            });
            if (ok && File.Exists(tmp) && new FileInfo(tmp).Length > 0)
                return tmp;
            TryDelete(tmp);
        }

        return CreatePlaceholderCover(title, TypeLabel(type));
    }

    /// <summary>取前 4 张封面的 2×2 拼图作为播放列表封面。</summary>
    public static string CreatePlaylistCover(IReadOnlyList<Wallpaper> wallpapers, string title)
    {
        try
        {
            var images = new List<BitmapSource>();
            foreach (var w in wallpapers)
            {
                if (images.Count >= 4)
                    break;
                var img = LoadImage(w.CoverPath ?? w.FilePath, 480);
                if (img != null)
                    images.Add(img);
            }
            if (images.Count == 0)
                return CreatePlaceholderCover(title, TypeLabel(WallpaperType.Playlist));

            double w0 = PlaylistCoverWidth;
            int h0 = PlaylistCoverHeight;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x18, 0x1B, 0x22)), null, new Rect(0, 0, w0, h0));
                if (images.Count == 1)
                {
                    DrawCover(dc, images[0], new Rect(0, 0, w0, h0));
                }
                else
                {
                    double cw = w0 / 2, ch = h0 / 2.0;
                    Rect[] cells =
                    {
                        new Rect(0, 0, cw, ch),
                        new Rect(cw, 0, cw, ch),
                        new Rect(0, ch, cw, ch),
                        new Rect(cw, ch, cw, ch),
                    };
                    for (int i = 0; i < 4; i++)
                    {
                        var img = images[i % images.Count];
                        DrawCover(dc, img, cells[i]);
                    }
                }
            }
            return SaveVisual(dv, PlaylistCoverWidth, PlaylistCoverHeight);
        }
        catch
        {
            return CreatePlaceholderCover(title, TypeLabel(WallpaperType.Playlist));
        }
    }

    /// <summary>绘制占位封面（渐变底 + 标题 + 类型角标）。</summary>
    public static string CreatePlaceholderCover(string title, string badge)
    {
        int w = 800, h = 500;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var gradient = new LinearGradientBrush(
                Color.FromRgb(0x1B, 0x1F, 0x2B),
                Color.FromRgb(0x0E, 0x10, 0x16),
                new Point(0, 0), new Point(1, 1));
            gradient.Freeze();
            dc.DrawRectangle(gradient, null, new Rect(0, 0, w, h));

            // 装饰圆
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), null,
                new Point(w - 90, 80), 150, 150);

            string text = string.IsNullOrWhiteSpace(title) ? Loc.Get("local.default_title") : title;
            if (text.Length > 26)
                text = text[..26] + "…";
            var typeface = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, 46,
                Brushes.White, 1.0)
            {
                MaxTextWidth = w - 120,
                MaxLineCount = 2,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            dc.DrawText(ft, new Point(60, h / 2 - ft.Height / 2));

            if (!string.IsNullOrEmpty(badge))
            {
                var badgeFace = new Typeface(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                var bft = new FormattedText(badge, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, badgeFace, 20,
                    new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)), 1.0);
                dc.DrawText(bft, new Point(60, 48));
            }
        }
        return SaveVisual(dv, w, h);
    }

    private static void DrawCover(DrawingContext dc, BitmapSource img, Rect cell)
    {
        // UniformToFill 裁剪
        double scale = Math.Max(cell.Width / img.PixelWidth, cell.Height / img.PixelHeight);
        double dw = img.PixelWidth * scale, dh = img.PixelHeight * scale;
        double dx = cell.X + (cell.Width - dw) / 2, dy = cell.Y + (cell.Height - dh) / 2;
        dc.PushClip(new RectangleGeometry(cell));
        dc.DrawImage(img, new Rect(dx, dy, dw, dh));
        dc.Pop();
    }

    private static string SaveVisual(DrawingVisual dv, int width, int height)
    {
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        string path = NewTempCoverPath();
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        {
            encoder.Save(fs);
        }
        return path;
    }

    private static string NewTempCoverPath()
    {
        string dir = Path.Combine(Path.GetTempPath(), "LiveWallpaper3", "covers");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"cover_{Guid.NewGuid():N}.png");
    }

    public static bool IsTempCover(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return false;
        string dir = Path.Combine(Path.GetTempPath(), "LiveWallpaper3", "covers");
        return path!.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
    }

    public static void TryDelete(string? path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // ignore
        }
    }
}
