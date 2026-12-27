using MultiLanguageForXAML;

namespace Client.UI;

/// <summary>
/// 多语言访问统一入口（字典已合并到 Assets/Languages/{lang}.json，键形如 "local.create_wallpaper"）。
/// </summary>
public static class Loc
{
    public static string Get(string key)
    {
        try
        {
            string? text = LanService.Get(key);
            return string.IsNullOrEmpty(text) ? key : text!;
        }
        catch
        {
            return key;
        }
    }

    public static string Format(string key, params object[] args)
    {
        try
        {
            return string.Format(Get(key), args);
        }
        catch
        {
            return Get(key);
        }
    }
}
