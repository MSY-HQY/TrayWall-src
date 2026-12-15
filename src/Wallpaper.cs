using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// 壁纸：扫描、排序、换图，以及换图间隔的解析和格式化。
static class Wallpaper
{
    static readonly string[] Exts = { ".jpg", ".jpeg", ".png", ".bmp" };
    const int SPI_SETDESKWALLPAPER = 20;
    const int SPIF_UPDATEINIFILE = 0x01;
    const int SPIF_SENDCHANGE = 0x02;

    public static List<string> Scan(string folder, bool byTime)
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(folder)) return list;
            var found = Directory.GetFiles(folder)
                .Where(f => Exts.Contains(Path.GetExtension(f).ToLowerInvariant()));
            list = byTime
                ? found.OrderBy(f => SafeCreationTime(f)).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
                : found.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) { Log.Write("扫描出错: " + e.Message); }
        return list;
    }

    public static bool Apply(string path)
    {
        return Native.SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, path,
            SPIF_UPDATEINIFILE | SPIF_SENDCHANGE) != 0;
    }

    static DateTime SafeCreationTime(string p)
    {
        try { return File.GetCreationTimeUtc(p); }
        catch { return DateTime.MinValue; }
    }

    // ===== 视频（动态壁纸模式） =====

    static readonly string[] VideoExts = { ".mp4", ".mkv", ".webm", ".avi", ".mov", ".m4v", ".flv", ".wmv", ".ts" };

    /// 扫文件夹里的视频，按和图片一样的顺序规则
    public static List<string> ScanVideo(string folder, bool byTime)
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(folder)) return list;
            var found = Directory.GetFiles(folder)
                .Where(f => VideoExts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Where(f => { try { return new FileInfo(f).Length > 0; } catch { return false; } });   // 0 字节的残缺文件跳过
            list = byTime ? found.OrderBy(f => SafeCreationTime(f)).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
                          : found.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) { Log.Write("扫视频出错: " + e.Message); }
        return list;
    }

    // ===== 网页入口（可交互壁纸模式） =====

    static readonly string[] WebExts = { ".html", ".htm", ".url" };

    /// 扫文件夹里的网页入口（本地 html / .url 快捷方式），按文件名排
    public static List<string> ScanWeb(string folder)
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(folder)) return list;
            var found = Directory.GetFiles(folder)
                .Where(f => WebExts.Contains(Path.GetExtension(f).ToLowerInvariant()));
            list = found.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) { Log.Write("扫网页入口出错: " + e.Message); }
        return list;
    }

    // ===== 换图间隔 =====

    /// 把用户输入解析成规范写法；格式不对返回 null（纯数字按分钟，5 秒下限，7 天上限）
    public static string ParseInterval(string raw)
    {
        if (raw == null) return null;
        string s = raw.Trim().ToLowerInvariant().Replace(" ", "");
        if (s.Length == 0) return null;
        char last = s[s.Length - 1];
        string numPart = s;
        char unit = 'm';
        if (!char.IsDigit(last))
        {
            numPart = s.Substring(0, s.Length - 1);
            switch (last)
            {
                case 's': unit = 's'; break;
                case 'm': unit = 'm'; break;
                case 'h': unit = 'h'; break;
                case 'd': unit = 'd'; break;
                case '秒': unit = 's'; break;
                case '分': unit = 'm'; break;
                case '时': case '小': unit = 'h'; break;
                case '天': unit = 'd'; break;
                default: return null;
            }
        }
        int n;
        if (!int.TryParse(numPart, out n) || n <= 0) return null;
        long sec = n;
        if (unit == 'm') sec = (long)n * 60;
        else if (unit == 'h') sec = (long)n * 3600;
        else if (unit == 'd') sec = (long)n * 86400;
        if (sec < 5) sec = 5;
        if (sec > 7L * 86400) sec = 7L * 86400;
        return Canonical((int)sec);
    }

    public static string Canonical(int sec)
    {
        if (sec % 86400 == 0) return (sec / 86400) + "d";
        if (sec % 3600 == 0) return (sec / 3600) + "h";
        if (sec % 60 == 0) return (sec / 60) + "m";
        return sec + "s";
    }

    public static int ToSeconds(string canonical)
    {
        string s = (canonical ?? "").Trim().ToLowerInvariant();
        if (s.Length < 2) return 1800;
        int n;
        if (!int.TryParse(s.Substring(0, s.Length - 1), out n) || n <= 0) return 1800;
        char u = s[s.Length - 1];
        if (u == 'd') return n * 86400;
        if (u == 'h') return n * 3600;
        if (u == 'm') return n * 60;
        return n;
    }

    public static string Human(int sec)
    {
        if (sec % 86400 == 0) return (sec / 86400) + " 天";
        if (sec % 3600 == 0) return (sec / 3600) + " 小时";
        if (sec % 60 == 0) return (sec / 60) + " 分钟";
        return sec + " 秒";
    }
}
