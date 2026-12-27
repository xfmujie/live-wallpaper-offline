using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Client.UI;

/// <summary>
/// 原生界面的调色板：12 套主题色 × 明/暗两套基底。
/// 主题色取自原前端 settings/appearance/themes.ts 的 activeColor（HSL）。
/// </summary>
public static class ThemePalette
{
    private const string MarkerKey = "NativeThemePaletteMarker";

    private static readonly Dictionary<string, (string Light, string Dark)> Accents =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["zinc"] = ("240 5.9% 10%", "240 5.2% 33.9%"),
            ["slate"] = ("215.4 16.3% 46.9%", "215.3 19.3% 34.5%"),
            ["stone"] = ("25 5.3% 44.7%", "33.3 5.5% 32.4%"),
            ["gray"] = ("220 8.9% 46.1%", "215 13.8% 34.1%"),
            ["neutral"] = ("0 0% 45.1%", "0 0% 32.2%"),
            ["red"] = ("0 72.2% 50.6%", "0 72.2% 50.6%"),
            ["rose"] = ("346.8 77.2% 49.8%", "346.8 77.2% 49.8%"),
            ["orange"] = ("24.6 95% 53.1%", "20.5 90.2% 48.2%"),
            ["green"] = ("142.1 76.2% 36.3%", "142.1 70.6% 45.3%"),
            ["blue"] = ("221.2 83.2% 53.3%", "217.2 91.2% 59.8%"),
            ["yellow"] = ("47.9 95.8% 53.1%", "47.9 95.8% 53.1%"),
            ["violet"] = ("262.1 83.3% 57.8%", "263.4 70% 50.4%"),
        };

    public static readonly string[] AccentOrder =
    {
        "zinc", "slate", "stone", "gray", "neutral",
        "red", "rose", "orange", "green", "blue", "yellow", "violet"
    };

    public static string GetLabel(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToUpperInvariant(name[0]) + name[1..];

    public static bool IsDark { get; private set; } = true;

    public static bool IsKnownAccent(string? name) => !string.IsNullOrEmpty(name) && Accents.ContainsKey(name!);

    public static Color GetAccentColor(string? themeName, bool dark)
    {
        string key = IsKnownAccent(themeName) ? themeName! : "zinc";
        var (lightHsl, darkHsl) = Accents[key];
        return HslToColor(dark ? darkHsl : lightHsl);
    }

    public static void Apply(string? themeName, bool dark)
    {
        IsDark = dark;
        var accent = GetAccentColor(themeName, dark);

        Color appBg, sidebarBg, panelBg, cardBg, border, textPrimary, textSecondary, textMuted, danger;
        if (dark)
        {
            appBg = Hex("#0B0C10");
            sidebarBg = Hex("#0E0F13");
            panelBg = Hex("#12141A");
            cardBg = Hex("#181B22");
            border = Hex("#262B36");
            textPrimary = Hex("#F1F5F9");
            textSecondary = Hex("#A8B0BF");
            textMuted = Hex("#7D8697");
            danger = Hex("#F87171");
        }
        else
        {
            appBg = Hex("#F4F5F7");
            sidebarBg = Hex("#ECEEF2");
            panelBg = Hex("#FFFFFF");
            cardBg = Hex("#FFFFFF");
            border = Hex("#DDE1E8");
            textPrimary = Hex("#111827");
            textSecondary = Hex("#4B5563");
            textMuted = Hex("#6B7280");
            danger = Hex("#DC2626");
        }

        Color accentHover = dark ? Mix(accent, Colors.White, 0.14) : Mix(accent, Colors.Black, 0.12);
        Color accentSoft = WithAlpha(accent, dark ? (byte)0x2E : (byte)0x22);
        Color accentText = Luminance(accent) > 0.72 ? Hex("#0B0C10") : Colors.White;

        var dict = new ResourceDictionary { [MarkerKey] = "native-palette" };
        void Set(string k, Color c) => dict[k] = FreezeBrush(c);
        Set("AppBgBrush", appBg);
        Set("SidebarBgBrush", sidebarBg);
        Set("PanelBgBrush", panelBg);
        Set("CardBgBrush", cardBg);
        Set("CardBorderBrush", border);
        Set("TextPrimaryBrush", textPrimary);
        Set("TextSecondaryBrush", textSecondary);
        Set("TextMutedBrush", textMuted);
        Set("AccentBrush", accent);
        Set("AccentHoverBrush", accentHover);
        Set("AccentSoftBrush", accentSoft);
        Set("AccentTextBrush", accentText);
        Set("DangerBrush", danger);
        // 旧窗口样式键
        Set("WindowButtonBackground", accent);
        Set("WindowButtonForeground", textSecondary);
        Set("WindowBorderActive", border);
        Set("TitleBackground", appBg);
        Set("TitleForeground", textSecondary);

        var app = Application.Current;
        if (app == null)
            return;
        var merged = app.Resources.MergedDictionaries;
        var old = merged.FirstOrDefault(d => d.Contains(MarkerKey));
        if (old != null)
            merged.Remove(old);
        merged.Add(dict);
    }

    private static SolidColorBrush FreezeBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static Color Mix(Color a, Color b, double t)
    {
        byte L(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromArgb(a.A, L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
    }

    private static double Luminance(Color c) =>
        (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    /// <summary>HSL 字符串（"H S% L%"）→ RGB</summary>
    private static Color HslToColor(string hsl)
    {
        string[] parts = hsl.Split(new[] { ' ', '%' }, StringSplitOptions.RemoveEmptyEntries);
        double h = double.Parse(parts[0], CultureInfo.InvariantCulture) / 360.0;
        double s = double.Parse(parts[1], CultureInfo.InvariantCulture) / 100.0;
        double l = double.Parse(parts[2], CultureInfo.InvariantCulture) / 100.0;

        double r, g, b;
        if (s == 0)
        {
            r = g = b = l;
        }
        else
        {
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            double p = 2 * l - q;
            r = HueToRgb(p, q, h + 1.0 / 3.0);
            g = HueToRgb(p, q, h);
            b = HueToRgb(p, q, h - 1.0 / 3.0);
        }
        return Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
    }

    private static double HueToRgb(double p, double q, double t)
    {
        if (t < 0) t += 1;
        if (t > 1) t -= 1;
        if (t < 1.0 / 6.0) return p + (q - p) * 6 * t;
        if (t < 0.5) return q;
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6;
        return p;
    }
}
