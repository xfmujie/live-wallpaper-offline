using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Client.UI;

/// <summary>
/// Windows 11 原生窗口外观：DWM 圆角 + 深色标题栏（原生右上角控件由系统绘制）。
/// Windows 10 上设置圆角属性会静默失败，无副作用。
/// </summary>
public static class DwmHelper
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void Apply(Window? window, bool dark)
    {
        if (window == null)
            return;
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            int cornerPreference = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));

            int useDark = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
        }
        catch
        {
            // 非 Win11 / dwmapi 不可用时忽略
        }
    }
}
