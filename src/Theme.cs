using System;
using System.Drawing;

// 主题色板：浅色（科技白）/ 深色（暗夜灰）/ 跟随系统
static class Theme
{
    public static string Mode = "light";    // light / dark / system

    // 「跟随系统」真去读系统主题：AppsUseLightTheme = 0 是深色，1 是浅色。
    // 读一次缓存 1 秒——画菜单、取色都很频繁，不能每次都开注册表。
    static bool systemDark;
    static DateTime systemChecked = DateTime.MinValue;

    static bool SystemDark()
    {
        if ((DateTime.Now - systemChecked).TotalMilliseconds < 1000) return systemDark;
        systemDark = false;
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                if (v != null) systemDark = Convert.ToInt32(v) == 0;
            }
        }
        catch { }   // 读不到就按浅色，别因为注册表异常把界面搞崩
        systemChecked = DateTime.Now;
        return systemDark;
    }

    static bool Dark { get { return Mode == "dark" || (Mode == "system" && SystemDark()); } }

    public static Color Bg    { get { return Dark ? DarkBg    : LightBg; } }
    public static Color Hover { get { return Dark ? DarkHover : LightHover; } }
    public static Color Line  { get { return Dark ? DarkLine  : LightLine; } }
    public static Color Text  { get { return Dark ? DarkText  : LightText; } }
    public static Color Dim   { get { return Dark ? DarkDim   : LightDim; } }

    // ── 浅色：科技白 ──────────────────────────────────
    static readonly Color LightBg    = ColorTranslator.FromHtml("#FAFAF7");
    static readonly Color LightHover = ColorTranslator.FromHtml("#EFEFE8");
    static readonly Color LightLine  = ColorTranslator.FromHtml("#E2E2DA");
    static readonly Color LightText  = Color.FromArgb(255, 28, 28, 28);
    static readonly Color LightDim   = Color.FromArgb(255, 160, 160, 156);

    // ── 深色：暗夜灰 ──────────────────────────────────
    static readonly Color DarkBg    = ColorTranslator.FromHtml("#1F1F1F");
    static readonly Color DarkHover = ColorTranslator.FromHtml("#2A2A2A");
    static readonly Color DarkLine  = ColorTranslator.FromHtml("#3A3A3A");
    static readonly Color DarkText  = Color.FromArgb(255, 230, 230, 230);
    static readonly Color DarkDim   = Color.FromArgb(255, 110, 110, 106);
}
