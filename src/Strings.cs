using System.Collections.Generic;

// 界面文字集中在这里：中文 / English 两套。菜单和对话框都从这里取字，不再写死。
static class Strings
{
    public static string Lang = "zh";   // zh | en

    static readonly Dictionary<string, string[]> map = new Dictionary<string, string[]>
    {
        // 菜单
        { "next",            new[] { "立刻换下一张", "Next wallpaper now" } },
        { "interval",        new[] { "换图间隔（当前：{0}）", "Interval (now: {0})" } },
        { "interval.off",    new[] { "不切换", "Paused" } },
        { "interval.pause",  new[] { "不切换（暂停轮播）", "Don't switch (pause)" } },
        { "interval.custom", new[] { "自定义…（可填 45s / 10m / 2h / 1d）", "Custom… (45s / 10m / 2h / 1d)" } },
        { "mode",            new[] { "切换方式", "Switch mode" } },
        { "mode.random",     new[] { "自由切换（随机）", "Random" } },
        { "mode.time",       new[] { "顺序切换（按导入时间）", "Sequential (by import time)" } },
        { "mode.name",       new[] { "顺序切换（按文件名）", "Sequential (by file name)" } },
        { "mode.random.s",   new[] { "自由切换", "Random" } },
        { "mode.time.s",     new[] { "顺序（按导入时间）", "Sequential (time)" } },
        { "mode.name.s",     new[] { "顺序（按文件名）", "Sequential (name)" } },
        { "wmode",           new[] { "壁纸模式（当前：{0}）", "Wallpaper mode (now: {0})" } },
        { "wmode.static",    new[] { "静态壁纸", "Static" } },
        { "wmode.live",      new[] { "动态壁纸", "Live" } },
        { "wmode.interactive", new[] { "可交互壁纸", "Interactive" } },
        { "wmode.empty",     new[] { "这个模式的文件夹里还没有壁纸：{0}", "No wallpapers in this mode's folder: {0}" } },
        { "wmode.todo",      new[] { "{0}的播放引擎还没接上，先不切换", "The {0} engine is not wired yet; not switching" } },
        { "wmode.webempty",  new[] { "这个模式的文件夹里还没有网页：{0}", "No web pages in this mode's folder: {0}" } },
        { "wmode.videonempty", new[] { "这个模式的文件夹里还没有视频：{0}", "No videos in this mode's folder: {0}" } },
        { "wmode.videobad",   new[] { "动态壁纸文件夹里的视频播不了，已停止切换", "Videos in the Live Wallpaper folder can't play; switching stopped." } },
        { "info.web",        new[] { "{0} 个网页 · 点下面的入口打开", "{0} web pages · click an entry below" } },
        { "info.live",       new[] { "{0} 个视频 · 动态壁纸", "{0} videos · live wallpaper" } },
        { "res",             new[] { "壁纸资源", "Wallpaper sources" } },
        { "res.add",         new[] { "添加网址…", "Add URL…" } },
        { "fade",            new[] { "过渡（当前：{0}）", "Transition (now: {0})" } },
        { "fade.on",         new[] { "淡入淡出", "Crossfade" } },
        { "fade.off",        new[] { "无效果", "None" } },
        { "live",            new[] { "切换（当前：{0}）", "Switch (now: {0})" } },
        { "live.off",        new[] { "播完换", "When finished" } },
        { "live.repeat",     new[] { "不切换（播完重播当前）", "Don't switch (replay current)" } },
        { "live.custom",     new[] { "自定义…", "Custom…" } },
        { "pause",            new[] { "智能暂停（已启用 {0} 项）", "Smart pause ({0} on)" } },
        { "pause.fullscreen", new[] { "窗口全屏", "Window fullscreen" } },
        { "pause.maximized",  new[] { "窗口最大化", "Window maximized" } },
        { "pause.battery",    new[] { "用电池", "On battery" } },
        { "pause.lock",       new[] { "锁屏", "Screen locked" } },
        { "pause.remote",     new[] { "远程桌面", "Remote desktop" } },
        { "taskbar",         new[] { "任务栏样式", "Taskbar style" } },
        { "taskbar.scene",   new[] { "任务栏样式（当前场景：{0}）", "Taskbar style (scene: {0})" } },
        { "scene.item",      new[] { "{0}（{1}）", "{0} ({1})" } },
        { "scene.desktop",     new[] { "桌面", "Desktop" } },
        { "scene.anywindow",   new[] { "有窗口", "Window open" } },
        { "scene.maximized",   new[] { "窗口最大化", "Maximized window" } },
        { "scene.startmenu",   new[] { "开始菜单", "Start menu" } },
        { "scene.searchmenu",  new[] { "搜索", "Search" } },
        { "scene.taskview",    new[] { "任务视图", "Task view" } },
        { "scene.batterysaver", new[] { "节电模式", "Battery saver" } },
        { "style.0",          new[] { "还原", "Default" } },
        { "style.1",          new[] { "不透明", "Opaque" } },
        { "style.2",          new[] { "透明", "Clear" } },
        { "style.3",          new[] { "亚克力", "Acrylic" } },
        { "theme.color",      new[] { "主题色…", "Theme color…" } },
        { "line",             new[] { "任务栏细线（当前：{0}）", "Taskbar line (now: {0})" } },
        { "on",               new[] { "开", "on" } },
        { "off",              new[] { "关", "off" } },
        { "dbl",              new[] { "双击桌面 → 隐藏/显示图标（当前：{0}）", "Double-click desktop → hide/show icons (now: {0})" } },
        { "dbl.now",          new[] { "立即隐藏/显示图标一次", "Hide/show icons once" } },
        { "rescan",           new[] { "重新扫描文件夹", "Rescan folder" } },
        { "autostart",        new[] { "开机自启（当前：{0}）", "Start with Windows (now: {0})" } },
        { "help",             new[] { "使用说明", "User guide" } },
        { "about",            new[] { "关于", "About" } },
        { "about.title",      new[] { "关于：", "About:" } },
        { "about.version",    new[] { "版本：{0}", "Version: {0}" } },
        { "about.author",     new[] { "作者：{0}", "Author: {0}" } },
        { "about.co",         new[] { "共创：{0}", "Co-creator: {0}" } },
        { "about.mail",       new[] { "邮箱：{0}", "Email: {0}" } },
        { "about.license",    new[] { "许可：{0}", "License: {0}" } },
        { "about.home",       new[] { "项目主页：{0}", "Homepage: {0}" } },
        { "about.source",     new[] { "项目源码：{0}", "Source: {0}" } },
        { "about.tbd",        new[] { "待定", "TBD" } },
        { "about.guide",      new[] { "使用说明", "User guide" } },
        { "about.check",      new[] { "检查更新", "Check for updates" } },
        { "about.update",     new[] { "更新", "Update" } },
        { "about.checking",   new[] { "正在检查…", "Checking…" } },
        { "about.nosrc",      new[] { "还没有配置更新源，查不到新版本", "No update source configured" } },
        { "about.checkfail",  new[] { "检查失败：网络不通或更新源打不开", "Check failed: network or update source unreachable" } },
        { "about.uptodate",   new[] { "已经是最新版本", "Already up to date" } },
        { "about.norelease",  new[] { "仓库里还没有发布任何版本", "No release has been published yet" } },
        { "about.newver",     new[] { "有新版本：{0}", "New version: {0}" } },
        { "theme",            new[] { "主题", "Theme" } },
        { "theme.light",      new[] { "浅色（科技白）", "Light (Tech White)" } },
        { "theme.dark",       new[] { "深色（暗夜灰）", "Dark (Night Gray)" } },
        { "theme.system",     new[] { "跟随系统", "Follow system" } },
        { "lang",             new[] { "语言", "Language" } },
        { "lang.zh",          new[] { "中文", "中文" } },
        { "lang.en",          new[] { "English", "English" } },
        { "reset",            new[] { "恢复默认设置", "Restore defaults" } },
        { "reset.done",       new[] { "已恢复默认设置", "Defaults restored" } },
        { "exit",             new[] { "退出", "Exit" } },
        { "info",             new[] { "{0} 张图 · 每 {1} · {2}", "{0} images · every {1} · {2}" } },
        { "info.paused",      new[] { "{0} 张图 · 不切换 · {1}", "{0} images · paused · {1}" } },
        { "tray",             new[] { "TrayWall · {0} 张 · {1}", "TrayWall · {0} images · {1}" } },
        { "tray.free",        new[] { "自由", "random" } },
        { "tray.time",        new[] { "按时间", "by time" } },
        { "tray.name",        new[] { "按文件名", "by name" } },

        // 单位（菜单里显示用）
        { "unit.sec",         new[] { "秒", "s" } },
        { "unit.min",         new[] { "分钟", "min" } },
        { "unit.hour",        new[] { "小时", "h" } },
        { "unit.day",         new[] { "天", "d" } },

        // 对话框
        { "dlg.interval.title", new[] { "自定义换图间隔", "Custom interval" } },
        { "dlg.interval.tip",   new[] { "可填 45s / 10m / 2h / 1d，纯数字按分钟算", "45s / 10m / 2h / 1d; plain numbers are minutes" } },
        { "dlg.interval.err",   new[] { "格式不对：45s / 10m / 2h / 1d，纯数字按分钟", "Bad format: 45s / 10m / 2h / 1d; plain numbers are minutes" } },
        { "dlg.res.title",      new[] { "添加壁纸资源", "Add wallpaper source" } },
        { "dlg.res.url",        new[] { "网址", "URL" } },
        { "dlg.res.name",       new[] { "名称", "Name" } },
        { "dlg.res.err",        new[] { "网址和名称都要填", "Both URL and name are required" } },
        { "dlg.ok",             new[] { "确定", "OK" } },
        { "dlg.cancel",         new[] { "取消", "Cancel" } },
        { "dlg.color.title",    new[] { "{0} - 主题色", "{0} - Theme color" } },
        { "dlg.color.recent",   new[] { "最近用过的颜色", "Recent colors" } },

        // 提示
        { "help.title",       new[] { "使用说明", "User guide" } },
        { "help.missing",     new[] { "还没生成这份说明：{0}", "Not generated yet: {0}" } },
    };

    public static string T(string key)
    {
        string[] v;
        if (map.TryGetValue(key, out v)) return Lang == "en" ? v[1] : v[0];
        return key;
    }

    public static string T(string key, params object[] args)
    {
        return string.Format(T(key), args);
    }

    public static string Scene(int i) { return T("scene." + AppConfig.SceneKeys[i]); }

    public static string Style(int i) { return T("style." + i); }

    public static string OnOff(bool on) { return T(on ? "on" : "off"); }

    /// 菜单里显示的时长：5 分钟 / 2 小时 / 1 天
    public static string Human(int sec)
    {
        if (sec % 86400 == 0) return (sec / 86400) + " " + T("unit.day");
        if (sec % 3600 == 0) return (sec / 3600) + " " + T("unit.hour");
        if (sec % 60 == 0) return (sec / 60) + " " + T("unit.min");
        return sec + " " + T("unit.sec");
    }
}
