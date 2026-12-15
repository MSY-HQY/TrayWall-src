using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 配置只有一个解析器：读一次进内存，写一次回文件。键的清单全在这一个文件里。
class AppConfig
{
    public static readonly string[] SceneKeys = { "desktop", "anywindow", "maximized", "startmenu", "searchmenu", "taskview", "batterysaver" };
    public static readonly string[] SceneNames = { "桌面", "有窗口", "窗口最大化", "开始菜单", "搜索", "任务视图", "节电模式" };
    public static readonly string[] StyleNames = { "还原", "不透明", "透明", "亚克力" };

    // 壁纸模式：根目录下面按模式分三个子文件夹，扫哪个由 mode 决定
    public static readonly string[] ModeKeys = { "static", "live", "interactive" };
    public static readonly string[] ModeFolders = { "StatiWallpaper", "LiveWallpaper", "InteractiveWallpaper" };

    public string Folder;                 // 壁纸根目录
    public string Mode = "static";        // static / live / interactive
    public bool Fade = true;              // 换图过渡：true 淡入淡出 / false 直接换
    public int LiveIntervalSec = 0;       // 动态壁纸的切换时长：0 = 播完再换
    public bool LiveRepeat = false;       // 动态壁纸「不切换」：播完重播当前这个
    // 智能暂停的五个触发条件（动态壁纸用），各自可勾
    public bool PauseFullscreen = true;    // 窗口真全屏：矩形盖住整块主屏，连任务栏那条也盖住
    public bool PauseMaximized = false;    // 窗口最大化（IsZoomed）；默认关：浏览器最大化就暂停太容易误触
    public bool PauseBattery = true;
    public bool PauseLock = true;
    public bool PauseRemote = true;
    public int IntervalSec = 1800;       // 0 = 不切换（暂停轮播）
    public int PrevIntervalSec = 1800;   // 暂停前的间隔，恢复时用
    public bool Shuffle = true;
    public bool DblClick = true;
    public string Last;
    public bool OrderByTime = true;      // 顺序模式按导入时间（默认）还是按文件名
    public bool Line = true;             // 任务栏细线
    public string Lang = "zh";            // 界面语言 zh / en
    public string Theme = "light";       // light / dark / system
    public int[] SceneStyle = new int[7];
    public uint[] SceneColor = new uint[7];

    readonly List<string> keep = new List<string>();   // 不认识但有值的键，原样留着

    public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayWall"); } }
    public static string ConfigPath { get { return Path.Combine(Dir, "config.txt"); } }
    public static string LogPath { get { return Path.Combine(Dir, "log.txt"); } }
    public static string TapDir { get { return Path.Combine(Dir, "tw"); } }

    public AppConfig()
    {
        for (int i = 0; i < 7; i++) { SceneStyle[i] = 2; SceneColor[i] = 0x80202020; }
        Folder = DefaultFolder();
    }

    /// 第一次运行时壁纸根目录给哪：用户图片文件夹。
    /// 不写死任何机器上的路径——换台机器、或者你把程序挪到别处都能用。
    public static string DefaultFolder()
    {
        return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    }

    public static int SceneIndex(string key)
    {
        for (int i = 0; i < SceneKeys.Length; i++) if (SceneKeys[i] == key) return i;
        return -1;
    }

    public int ModeIndex()
    {
        for (int i = 0; i < ModeKeys.Length; i++) if (ModeKeys[i] == Mode) return i;
        return 0;
    }

    /// 当前模式实际扫的文件夹：根目录 + 该模式的子文件夹
    public string ModeFolder() { return ModeFolderOf(Folder, ModeIndex()); }

    public static string ModeFolderOf(string root, int idx)
    {
        return Path.Combine(root, ModeFolders[idx]);
    }

    static bool Truthy(string v)
    {
        string s = (v ?? "").ToLowerInvariant();
        return !(s == "0" || s == "false" || s == "no" || s == "off");
    }

    /// interval 写 0 / off / none 都算「不切换」
    static bool IsOff(string v)
    {
        string s = (v ?? "").Trim().ToLowerInvariant();
        return s == "0" || s == "off" || s == "none" || s == "no";
    }

    public static AppConfig Load()
    {
        var c = new AppConfig();
        try
        {
            Directory.CreateDirectory(Dir);
            string legacy = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.txt");
            if (!File.Exists(ConfigPath) && File.Exists(legacy))
            {
                File.Copy(legacy, ConfigPath, false);   // 老版本把配置放在 exe 旁边，第一次搬过来
                Log.Write("配置已从程序目录搬到 " + ConfigPath);
            }
            if (!File.Exists(ConfigPath)) { c.Save(); return c; }
            foreach (string raw in File.ReadAllLines(ConfigPath)) c.Parse(raw);
        }
        catch (Exception e) { Log.Write("读配置失败: " + e.Message); }
        return c;
    }

    void Parse(string raw)
    {
        string l = raw.Trim();
        if (l.Length == 0 || l.StartsWith("#")) return;   // 注释和空行不保留，写回时用我们自己的表头
        int eq = l.IndexOf('=');
        if (eq < 1) return;
        string k = l.Substring(0, eq).Trim().ToLowerInvariant();
        string v = l.Substring(eq + 1).Trim().Trim('"');
        int n;
        uint u;

        if (k == "folder") { if (v.Length > 0) Folder = v; }
        else if (k == "interval")
        {
            if (IsOff(v)) IntervalSec = 0;
            else { string c = Wallpaper.ParseInterval(v); if (c != null) IntervalSec = Wallpaper.ToSeconds(c); }
        }
        else if (k == "interval_prev") { string c = Wallpaper.ParseInterval(v); if (c != null) PrevIntervalSec = Wallpaper.ToSeconds(c); }
        else if (k == "minutes") { if (int.TryParse(v, out n) && n > 0) IntervalSec = n * 60; }   // 旧键，只读
        else if (k == "shuffle") Shuffle = Truthy(v);
        else if (k == "dblclick") DblClick = Truthy(v);
        else if (k == "last") Last = v.Length > 0 ? v : null;
        else if (k == "orderby") OrderByTime = (v.ToLowerInvariant() != "name");
        else if (k == "line") Line = (v != "0");
        else if (k == "lang") { string s = v.ToLowerInvariant(); if (s == "zh" || s == "en") Lang = s; }
        else if (k == "theme") { string t = v.ToLowerInvariant(); if (t == "light" || t == "dark" || t == "system") Theme = t; }
        else if (k == "mode") { string m = v.ToLowerInvariant(); if (Array.IndexOf(ModeKeys, m) >= 0) Mode = m; }
        else if (k == "fade") Fade = Truthy(v);
        else if (k == "live_interval")
        {
            if (IsOff(v)) LiveIntervalSec = 0;
            else { string c = Wallpaper.ParseInterval(v); if (c != null) LiveIntervalSec = Wallpaper.ToSeconds(c); }
        }
        else if (k == "live_repeat") LiveRepeat = Truthy(v);
        else if (k == "pause_fullscreen") PauseFullscreen = Truthy(v);
        else if (k == "pause_maximized") PauseMaximized = Truthy(v);
        else if (k == "pause_battery") PauseBattery = Truthy(v);
        else if (k == "pause_lock") PauseLock = Truthy(v);
        else if (k == "pause_remote") PauseRemote = Truthy(v);
        else if (k == "taskbar") { if (int.TryParse(v, out n) && n >= 0 && n <= 3) SceneStyle[0] = n; }   // 旧键，只读
        else if (k.StartsWith("ctx_"))
        {
            int i = SceneIndex(k.Substring(4));
            if (i >= 0) { if (int.TryParse(v, out n) && n >= 0 && n <= 3) SceneStyle[i] = n; }
            else keep.Add(raw);
        }
        else if (k.StartsWith("color_ctx_"))
        {
            int i = SceneIndex(k.Substring(10));
            string hex = v.Replace("0x", "").Replace("0X", "");
            if (i >= 0) { if (uint.TryParse(hex, NumberStyles.HexNumber, null, out u)) SceneColor[i] = u; }
            else keep.Add(raw);
        }
        else if (k.StartsWith("line_ctx_") || k.StartsWith("accent_ctx_") || k == "pause_game") { }   // 死配置，早就不生效，直接丢
        else keep.Add(raw);
    }

    /// 恢复默认设置的口径（只改内存里的值，存盘由调用方做）：
    /// 不切换壁纸、顺序（按导入时间）、任务栏七场景全还原、主题色无、双击隐藏开、中文。
    /// 开机自启在注册表里，由调用方自己关。
    public void ApplyDefaults()
    {
        IntervalSec = 0;            // 不切换
        PrevIntervalSec = 1800;     // 取消暂停后回到 30 分钟
        Shuffle = false;            // 顺序
        OrderByTime = true;         // 按导入时间
        DblClick = true;            // 双击桌面隐藏图标 开
        Line = true;                // 任务栏细线保留（还原档下就是系统原样）
        Lang = "zh";
        for (int i = 0; i < 7; i++) { SceneStyle[i] = 0; SceneColor[i] = 0x00000000; }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var lines = new List<string>();
            lines.Add("# TrayWall 配置（改完保存，托盘菜单里点「重新扫描文件夹」生效）");
            lines.Add("# folder     = 壁纸根目录（里面按模式分 StatiWallpaper / LiveWallpaper / InteractiveWallpaper）");
            lines.Add("# mode       = static 静态 / live 动态 / interactive 可交互");
            lines.Add("# interval   = 45s / 10m / 2h / 1d（纯数字按分钟）/ 0 不切换");
            lines.Add("# interval_prev = 暂停前的间隔（点「不切换」再点一次恢复用）");
            lines.Add("# shuffle    = 1 自由（随机） / 0 顺序");
            lines.Add("# orderby    = time（顺序按导入时间，默认） / name（按文件名）");
            lines.Add("# ctx_*      = 0 还原 / 1 不透明 / 2 透明 / 3 亚克力");
            lines.Add("# color_ctx_*= 0xAARRGGBB（主题色）");
            lines.Add("# line       = 1 保留任务栏细线 / 0 隐藏");
            lines.Add("# lang       = zh 中文 / en English");
            lines.Add("folder=" + Folder);
            lines.Add("mode=" + Mode);
            lines.Add("fade=" + (Fade ? "1" : "0"));
            lines.Add("live_interval=" + (LiveIntervalSec > 0 ? Wallpaper.Canonical(LiveIntervalSec) : "0"));
            lines.Add("live_repeat=" + (LiveRepeat ? "1" : "0"));
            lines.Add("pause_fullscreen=" + (PauseFullscreen ? "1" : "0"));
            lines.Add("pause_maximized=" + (PauseMaximized ? "1" : "0"));
            lines.Add("pause_battery=" + (PauseBattery ? "1" : "0"));
            lines.Add("pause_lock=" + (PauseLock ? "1" : "0"));
            lines.Add("pause_remote=" + (PauseRemote ? "1" : "0"));
            lines.Add("interval=" + (IntervalSec > 0 ? Wallpaper.Canonical(IntervalSec) : "0"));
            lines.Add("interval_prev=" + Wallpaper.Canonical(PrevIntervalSec > 0 ? PrevIntervalSec : 1800));
            lines.Add("shuffle=" + (Shuffle ? "1" : "0"));
            lines.Add("dblclick=" + (DblClick ? "1" : "0"));
            lines.Add("last=" + (Last ?? ""));
            lines.Add("orderby=" + (OrderByTime ? "time" : "name"));
            lines.Add("line=" + (Line ? "1" : "0"));
            lines.Add("lang=" + Lang);
            lines.Add("theme=" + Theme);
            for (int i = 0; i < 7; i++)
            {
                lines.Add("ctx_" + SceneKeys[i] + "=" + SceneStyle[i]);
                lines.Add("color_ctx_" + SceneKeys[i] + "=0x" + SceneColor[i].ToString("X8"));
            }
            foreach (string raw in keep) lines.Add(raw);
            File.WriteAllLines(ConfigPath, lines.ToArray(), new UTF8Encoding(true));
        }
        catch (Exception e) { Log.Write("写配置失败: " + e.Message); }
    }
}

// 壁纸资源：单独一个文件，一行一条「名称|网址」。菜单里点一下就开网页。
class Sources
{
    public readonly List<string[]> Items = new List<string[]>();   // 每条：[名称, 网址]

    public static string FilePath { get { return Path.Combine(AppConfig.Dir, "sources.txt"); } }

    public static Sources Load()
    {
        var s = new Sources();
        try
        {
            if (!File.Exists(FilePath)) return s;
            foreach (string raw in File.ReadAllLines(FilePath))
            {
                string l = raw.Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                int bar = l.IndexOf('|');
                if (bar < 1) continue;
                string name = l.Substring(0, bar).Trim();
                string url = l.Substring(bar + 1).Trim();
                if (name.Length > 0 && url.Length > 0) s.Items.Add(new[] { name, url });
            }
        }
        catch (Exception e) { Log.Write("读壁纸资源失败: " + e.Message); }
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppConfig.Dir);
            var lines = new List<string>();
            lines.Add("# 壁纸资源：一行一条，格式 名称|网址");
            foreach (var it in Items) lines.Add(it[0] + "|" + it[1]);
            File.WriteAllLines(FilePath, lines.ToArray(), new UTF8Encoding(true));
        }
        catch (Exception e) { Log.Write("写壁纸资源失败: " + e.Message); }
    }
}
