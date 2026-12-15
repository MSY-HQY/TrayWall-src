using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// 托盘程序本体：把配置、壁纸、桌面图标、任务栏外观和菜单接到一起。
class TrayApp : ApplicationContext
{
    readonly AppConfig cfg;
    readonly TaskbarStyle taskbar;
    readonly Random rnd = new Random();

    List<string> files = new List<string>();
    string current;
    int count;

    NotifyIcon tray;
    Timer wallpaperTimer;
    Timer watchTimer;      // 50ms 轮询鼠标，代替全局钩子（钩子会被系统静默摘掉）
    Timer sceneTimer;      // 400ms 判一次任务栏场景

    ContextMenu menuModel;
    MenuItem infoItem, nextItem, rescanItem, exitItem;
    MenuItem intervalRoot, pauseItem, randomItem, timeItem, seqItem;
    MenuItem liveRoot;
    DateTime liveSwitchSince;
    MenuItem dblItem, dblNowItem, autoItem;
    MenuItem tbRoot, tbLineItem;
    MenuItem helpItem, themeRoot, themeLightItem, themeDarkItem, themeSysItem, langRoot, langZhItem, langEnItem;
    MenuItem resetItem;
    MenuItem wmodeRoot, resRoot;
    MenuItem fadeRoot, fadeOnItem, fadeOffItem;
    MenuItem pauseRoot, pauseFsItem, pauseMaxItem, pauseBatItem, pauseLockItem, pauseRemoteItem;
    FadeOverlay fadeOverlay;   // 正在淡入的叠层；又换图时要先取消它
    bool weHidIcons;           // 桌面图标是本程序藏的，退出时才还原
    readonly HashSet<string> badVideos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // 播不了的视频，本次运行不再试
    bool pendingFailed;        // 渲染进程报错了（它在它自己的线程里说，交给定时器在 UI 线程处理）
    string lastFailMsg;
    string pendingBadFile;      // 渲染进程点名的坏文件（只在它明确说了时才拉黑）
    DateTime pendingBadFileAt;
    int failStreak;            // 连续几个视频播不了
    LiveHost live;
    Timer liveTimer;
    bool livePaused, pendingEnded, pendingReplay, locked;
    Sources sources;
    List<string> webFiles = new List<string>();
    readonly string helpPath;
    AboutDialog aboutOpen;      // 关于窗口只允许一个
    readonly MenuItem[] tbSceneRoots = new MenuItem[7];
    readonly MenuItem[][] tbStyleItems = new MenuItem[7][];

    // 双击桌面判定
    bool lastDown;
    bool busy;
    int lastClickTick;
    Native.POINT lastPt;
    const int MinDoubleClickMs = 50;
    const int MaxDoubleClickMs = 500;

    const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValueName = "WallpaperSwitch";

    public TrayApp(AppConfig config)
    {
        cfg = config;
        taskbar = new TaskbarStyle(cfg);
        Strings.Lang = cfg.Lang;
        Theme.Mode = cfg.Theme;          // 同步全局色板
        helpPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "使用说明.pdf");
        sources = Sources.Load();

        // ===== 启动时对一次账 =====
        // icon flag: 标记在但图标没藏 → 删掉（用户可能手动恢复过）
        try { if (File.Exists(IconFlagPath) && DesktopIcons.HiddenNow() != 1) File.Delete(IconFlagPath); } catch { }
        // quit.flag: 超过 60 秒的旧标记删掉，防止误退
        try { string qf = Path.Combine(AppConfig.Dir, "quit.flag"); if (File.Exists(qf) && (DateTime.Now - File.GetLastWriteTime(qf)).TotalSeconds > 60) File.Delete(qf); } catch { }

        tray = new NotifyIcon();
        tray.Icon = LoadAppIcon();
        tray.Visible = true;
        tray.Text = "TrayWall";

        BuildMenu();
        tray.MouseUp += OnTrayMouseUp;
        tray.DoubleClick += OnNext;

        Rescan();

        // 顺序模式下接着上次那张往下走
        if (!cfg.Shuffle && !string.IsNullOrEmpty(cfg.Last))
        {
            int idx = files.FindIndex(f => string.Equals(f, cfg.Last, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) count = idx + 1;
        }

        wallpaperTimer = new Timer();
        wallpaperTimer.Interval = Math.Max(5, cfg.IntervalSec) * 1000;   // 下限 5 秒：太密会让桌面反复刷新
        wallpaperTimer.Tick += OnTick;
        if (WebMode) Log.Write("可交互壁纸模式：不轮播图片，菜单里列网页入口");
        else if (LiveMode) Log.Write("动态壁纸模式：视频交给渲染进程，播完自动换下一个");
        else if (!Paused) wallpaperTimer.Start();
        else Log.Write("换图间隔为「不切换」，本次不启动轮播");

        watchTimer = new Timer();
        watchTimer.Interval = 50;   // 配合 GetAsyncKeyState 的 0x0001 位，快速点击也抓得到
        watchTimer.Tick += OnWatchTick;
        watchTimer.Start();
        Log.Write("鼠标轮询已启动（双击隐藏=" + (cfg.DblClick ? "开" : "关") + "，间隔 50ms，含快速点击捕捉）");

        taskbar.Apply(TaskbarStyle.DetectScene(), true);
        UpdateTbMenu();
        taskbar.InjectAsync();

        sceneTimer = new Timer();
        sceneTimer.Interval = 400;
        sceneTimer.Tick += OnSceneTick;
        sceneTimer.Start();

        // 动态壁纸的心跳：智能暂停、渲染进程死了重启、播完换下一个
        liveTimer = new Timer();
        liveTimer.Interval = 1000;
        liveTimer.Tick += OnLiveTick;
        liveTimer.Start();
        try
        {
            Microsoft.Win32.SystemEvents.SessionSwitch += delegate(object s2, Microsoft.Win32.SessionSwitchEventArgs e2)
            {
                locked = (e2.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock);
            };
        }
        catch (Exception ex) { Log.Write("订阅锁屏事件失败: " + ex.Message); }

        // 动态壁纸按视频自己的时长轮播，跟「换图间隔」无关，所以即使设了「不切换」也要先把第一个播起来
        if (LiveMode || (!Paused && !WebMode)) NextWallpaper();
    }

    /// interval=0 就是「不切换」：定时器停掉，菜单和提示都换字
    bool Paused { get { return cfg.IntervalSec <= 0; } }

    /// 可交互壁纸模式：只列网页入口，不轮播图片
    bool WebMode { get { return cfg.ModeIndex() == 2; } }

    /// 动态壁纸模式：视频交给独立的渲染进程播
    bool LiveMode { get { return cfg.ModeIndex() == 1; } }

    string PausedText() { return Paused ? Strings.T("interval.off") : Strings.Human(cfg.IntervalSec); }

    /// 动态壁纸「切换」当前是什么：不切换（重播当前）/ 播完换 / 固定时长
    string LiveText()
    {
        if (cfg.LiveRepeat) return Strings.T("live.repeat");
        return cfg.LiveIntervalSec > 0 ? Strings.Human(cfg.LiveIntervalSec) : Strings.T("live.off");
    }

    // ================= 菜单 =================

    void BuildMenu()
    {
        infoItem = new MenuItem("TrayWall");
        infoItem.Enabled = false;
        nextItem = new MenuItem(Strings.T("next"), OnNext);

        intervalRoot = new MenuItem(Strings.T("interval", PausedText()));
        pauseItem = new MenuItem(Strings.T("interval.pause"), OnIntervalPause);
        pauseItem.Checked = Paused;
        intervalRoot.MenuItems.Add(pauseItem);
        intervalRoot.MenuItems.Add(new MenuItem("-"));
        string[] presets = { "1m", "5m", "10m", "15m", "30m", "1h" };
        foreach (string p in presets)
        {
            var mi = new MenuItem(Strings.T("scene.item", p, Strings.Human(Wallpaper.ToSeconds(p))));
            mi.Tag = p;
            mi.Click += OnIntervalPreset;
            intervalRoot.MenuItems.Add(mi);
        }
        intervalRoot.MenuItems.Add(new MenuItem("-"));
        var customItem = new MenuItem(Strings.T("interval.custom"));
        customItem.Click += OnIntervalCustom;
        intervalRoot.MenuItems.Add(customItem);

        // 「切换」只给动态壁纸用：别的模式下是灰的
        liveRoot = new MenuItem(Strings.T("live", LiveText()));
        var liveRepeat = new MenuItem(Strings.T("live.repeat"), OnLiveRepeat);
        liveRepeat.RadioCheck = true;
        liveRepeat.Checked = cfg.LiveRepeat;
        liveRoot.MenuItems.Add(liveRepeat);

        var liveOff = new MenuItem(Strings.T("live.off"), OnLiveOff);
        liveOff.RadioCheck = true;
        liveOff.Checked = !cfg.LiveRepeat && cfg.LiveIntervalSec <= 0;
        liveRoot.MenuItems.Add(liveOff);
        liveRoot.MenuItems.Add(new MenuItem("-"));
        foreach (string p in new[] { "30s", "1m", "5m", "10m", "15m", "30m", "1h" })
        {
            var mi = new MenuItem(Strings.T("scene.item", p, Strings.Human(Wallpaper.ToSeconds(p))));
            mi.Tag = p;
            mi.RadioCheck = true;
            mi.Checked = !cfg.LiveRepeat && cfg.LiveIntervalSec == Wallpaper.ToSeconds(p);
            mi.Click += OnLivePreset;
            liveRoot.MenuItems.Add(mi);
        }
        liveRoot.MenuItems.Add(new MenuItem("-"));
        var liveCustom = new MenuItem(Strings.T("live.custom"));
        liveCustom.Click += OnLiveCustom;
        liveRoot.MenuItems.Add(liveCustom);

        randomItem = new MenuItem(Strings.T("mode.random"), OnModeRandom);
        randomItem.RadioCheck = true;
        timeItem = new MenuItem(Strings.T("mode.time"), OnModeTime);
        timeItem.RadioCheck = true;
        seqItem = new MenuItem(Strings.T("mode.name"), OnModeSeq);
        seqItem.RadioCheck = true;
        var modeRoot = new MenuItem(Strings.T("mode"));
        modeRoot.MenuItems.Add(randomItem);
        modeRoot.MenuItems.Add(timeItem);
        modeRoot.MenuItems.Add(seqItem);

        // 壁纸模式：静态 / 动态 / 可交互，各扫各的子文件夹
        wmodeRoot = new MenuItem(Strings.T("wmode", Strings.T("wmode." + AppConfig.ModeKeys[cfg.ModeIndex()])));
        for (int i = 0; i < AppConfig.ModeKeys.Length; i++)
        {
            int idx = i;
            var wm = new MenuItem(Strings.T("wmode." + AppConfig.ModeKeys[i]),
                delegate(object s, EventArgs e) { OnWallpaperMode(idx); });
            wm.RadioCheck = true;
            wm.Checked = (cfg.ModeIndex() == i);
            wmodeRoot.MenuItems.Add(wm);
        }
        // 可交互模式下，把文件夹里的网页入口列在下面，点一下用浏览器打开
        if (WebMode)
        {
            webFiles = Wallpaper.ScanWeb(cfg.ModeFolder());
            if (webFiles.Count > 0) wmodeRoot.MenuItems.Add(new MenuItem("-"));
            foreach (string wf in webFiles)
            {
                string path = wf;
                wmodeRoot.MenuItems.Add(new MenuItem(Path.GetFileNameWithoutExtension(path),
                    delegate(object s, EventArgs e) { OnOpenWeb(path); }));
            }
        }

        // 壁纸资源：添加网址 + 已存入口，点一下开网页
        resRoot = new MenuItem(Strings.T("res"));
        resRoot.MenuItems.Add(new MenuItem(Strings.T("res.add"), OnAddSource));
        if (sources.Items.Count > 0) resRoot.MenuItems.Add(new MenuItem("-"));
        for (int i = 0; i < sources.Items.Count; i++)
        {
            int idx = i;
            var rm = new MenuItem(sources.Items[i][0], delegate(object s, EventArgs e) { OnOpenSource(idx); });
            resRoot.MenuItems.Add(rm);
        }

        // 过渡：淡入淡出 / 无效果
        fadeRoot = new MenuItem(Strings.T("fade", Strings.T(cfg.Fade ? "fade.on" : "fade.off")));
        fadeOnItem = new MenuItem(Strings.T("fade.on"), delegate(object s, EventArgs e) { OnFade(true); });
        fadeOnItem.RadioCheck = true;
        fadeOnItem.Checked = cfg.Fade;
        fadeOffItem = new MenuItem(Strings.T("fade.off"), delegate(object s, EventArgs e) { OnFade(false); });
        fadeOffItem.RadioCheck = true;
        fadeOffItem.Checked = !cfg.Fade;
        fadeRoot.MenuItems.Add(fadeOnItem);
        fadeRoot.MenuItems.Add(fadeOffItem);

        // 智能暂停：五个触发条件各一个勾，取消勾选就不再因它暂停
        pauseRoot = new MenuItem(PauseText());
        pauseFsItem = new MenuItem(Strings.T("pause.fullscreen"), OnPauseToggle); pauseFsItem.Tag = "fullscreen";
        pauseMaxItem = new MenuItem(Strings.T("pause.maximized"), OnPauseToggle); pauseMaxItem.Tag = "maximized";
        pauseBatItem = new MenuItem(Strings.T("pause.battery"), OnPauseToggle); pauseBatItem.Tag = "battery";
        pauseLockItem = new MenuItem(Strings.T("pause.lock"), OnPauseToggle); pauseLockItem.Tag = "lock";
        pauseRemoteItem = new MenuItem(Strings.T("pause.remote"), OnPauseToggle); pauseRemoteItem.Tag = "remote";
        pauseRoot.MenuItems.Add(pauseFsItem);
        pauseRoot.MenuItems.Add(pauseMaxItem);
        pauseRoot.MenuItems.Add(pauseBatItem);
        pauseRoot.MenuItems.Add(pauseLockItem);
        pauseRoot.MenuItems.Add(pauseRemoteItem);
        RefreshPauseMenu();

        tbRoot = new MenuItem(Strings.T("taskbar"));

        for (int i = 0; i < 7; i++)
        {
            var root = new MenuItem(Strings.Scene(i));
            tbStyleItems[i] = new MenuItem[4];
            for (int s = 0; s < 4; s++)
            {
                var mi = new MenuItem(Strings.Style(s));
                mi.RadioCheck = true;
                mi.Tag = i * 10 + s;
                mi.Click += OnTbStyleClick;
                tbStyleItems[i][s] = mi;
                root.MenuItems.Add(mi);
            }
            root.MenuItems.Add(new MenuItem("-"));
            var colorItem = new MenuItem(Strings.T("theme.color"));
            colorItem.Tag = i;
            colorItem.Click += OnTbColorClick;
            root.MenuItems.Add(colorItem);
            tbSceneRoots[i] = root;
            tbRoot.MenuItems.Add(root);
        }
        tbRoot.MenuItems.Add(new MenuItem("-"));
        tbLineItem = new MenuItem(Strings.T("line", Strings.OnOff(cfg.Line)));
        tbLineItem.Click += OnTbLineClick;
        tbRoot.MenuItems.Add(tbLineItem);

        dblItem = new MenuItem(Strings.T("dbl", Strings.OnOff(cfg.DblClick)));
        dblItem.Checked = cfg.DblClick;
        dblItem.Click += OnToggleDbl;
        dblNowItem = new MenuItem(Strings.T("dbl.now"), OnToggleIconsNow);

        rescanItem = new MenuItem(Strings.T("rescan"), OnRescan);

        autoItem = new MenuItem(Strings.T("autostart", Strings.OnOff(AutoStartOn())));
        autoItem.Checked = AutoStartOn();
        autoItem.Click += OnToggleAutoStart;

        helpItem = new MenuItem(Strings.T("about"));   // 菜单里只写「关于」，说明和更新都在这个窗口里
        helpItem.Click += OnAbout;

        themeRoot = new MenuItem(Strings.T("theme"));
        themeLightItem = new MenuItem(Strings.T("theme.light"), OnThemeLight);
        themeLightItem.RadioCheck = true;
        themeDarkItem = new MenuItem(Strings.T("theme.dark"), OnThemeDark);
        themeDarkItem.RadioCheck = true;
        themeSysItem = new MenuItem(Strings.T("theme.system"), OnThemeSystem);
        themeSysItem.RadioCheck = true;
        themeRoot.MenuItems.Add(themeLightItem);
        themeRoot.MenuItems.Add(themeDarkItem);
        themeRoot.MenuItems.Add(themeSysItem);

        langRoot = new MenuItem(Strings.T("lang"));
        langZhItem = new MenuItem(Strings.T("lang.zh"), OnLangZh);
        langZhItem.RadioCheck = true;
        langEnItem = new MenuItem(Strings.T("lang.en"), OnLangEn);
        langEnItem.RadioCheck = true;
        langRoot.MenuItems.Add(langZhItem);
        langRoot.MenuItems.Add(langEnItem);

        exitItem = new MenuItem(Strings.T("exit"), OnExit);

        resetItem = new MenuItem(Strings.T("reset"), OnResetDefaults);

        menuModel = new ContextMenu(new MenuItem[] {
            infoItem, nextItem, intervalRoot, liveRoot, modeRoot, wmodeRoot, resRoot, fadeRoot, pauseRoot, tbRoot,
            dblItem, dblNowItem, rescanItem, autoItem, helpItem, themeRoot, langRoot,
            new MenuItem("-"), resetItem, exitItem });
        // 换图间隔只管静态壁纸，「切换」只管动态壁纸：不是当前模式的那项灰掉
        intervalRoot.Enabled = !LiveMode && !WebMode;
        liveRoot.Enabled = LiveMode;
        // 智能暂停只管动态壁纸：不是动态模式就整组灰掉
        pauseFsItem.Enabled = pauseMaxItem.Enabled = pauseBatItem.Enabled = pauseLockItem.Enabled = pauseRemoteItem.Enabled = LiveMode;
        pauseRoot.Enabled = true;
        UpdateTbMenu();
    }

    // ================= 壁纸模式 =================

    void OnWallpaperMode(int idx)
    {
        if (idx == cfg.ModeIndex()) return;

        string folder = AppConfig.ModeFolderOf(cfg.Folder, idx);
        if (idx == 1)
        {
            if (Wallpaper.ScanVideo(folder, cfg.OrderByTime).Count == 0)
            {
                tray.BalloonTipTitle = "TrayWall";
                tray.BalloonTipText = Strings.T("wmode.videonempty", folder);
                tray.ShowBalloonTip(4000);
                Log.Write("动态壁纸文件夹里没有视频: " + folder);
                return;
            }
        }
        else if (idx == 2)
        {
            if (Wallpaper.ScanWeb(folder).Count == 0)
            {
                tray.BalloonTipTitle = "TrayWall";
                tray.BalloonTipText = Strings.T("wmode.webempty", folder);
                tray.ShowBalloonTip(4000);
                Log.Write("可交互壁纸文件夹里没有网页: " + folder);
                return;
            }
        }
        else if (Wallpaper.Scan(folder, cfg.OrderByTime).Count == 0)
        {
            tray.BalloonTipTitle = "TrayWall";
            tray.BalloonTipText = Strings.T("wmode.empty", folder);
            tray.ShowBalloonTip(4000);
            Log.Write("壁纸模式文件夹是空的: " + folder);
            return;
        }

        cfg.Mode = AppConfig.ModeKeys[idx];
        cfg.Save();
        Rescan();
        if (WebMode || LiveMode) { if (wallpaperTimer != null) wallpaperTimer.Stop(); }
        else if (!Paused) { if (wallpaperTimer != null) wallpaperTimer.Start(); NextWallpaper(); }
        if (LiveMode) NextWallpaper();                       // 起渲染进程播第一个
        else if (live != null) { live.Stop(); livePaused = false; }   // 离开动态模式就把渲染进程收掉
        BuildMenu();
        Log.Write("壁纸模式 -> " + cfg.Mode + "，扫 " + cfg.ModeFolder());
    }

    // ================= 壁纸资源 =================

    void OnAddSource(object s, EventArgs e)
    {
        var d = new SourceDialog();
        if (d.ShowDialog() != DialogResult.OK) return;
        sources.Items.Add(new[] { d.SiteName, d.Url });
        sources.Save();
        BuildMenu();
        Log.Write("已添加壁纸资源: " + d.SiteName + " -> " + d.Url);
    }

    void OnOpenSource(int idx)
    {
        if (idx < 0 || idx >= sources.Items.Count) return;
        string url = sources.Items[idx][1];
        try
        {
            System.Diagnostics.Process.Start(url);
            Log.Write("打开壁纸资源: " + url);
        }
        catch (Exception ex) { Log.Write("打开壁纸资源失败: " + ex.Message); }
    }

    void OnOpenWeb(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(path);
            Log.Write("打开网页入口: " + path);
        }
        catch (Exception ex) { Log.Write("打开网页入口失败: " + ex.Message); }
    }

    void OnAbout(object s, EventArgs e)
    {
        // 已经开着就把它提到前面，绝不再开第二个
        if (aboutOpen != null && !aboutOpen.IsDisposed)
        {
            aboutOpen.Activate();
            return;
        }
        aboutOpen = new AboutDialog(OpenGuide);
        aboutOpen.FormClosed += delegate { aboutOpen = null; };
        aboutOpen.ShowDialog();
    }

    /// 「使用说明」按钮：打开 exe 旁边的 PDF；还没生成就弹气泡，不弹报错窗
    void OpenGuide()
    {
        if (File.Exists(helpPath))
        {
            try { System.Diagnostics.Process.Start(helpPath); }
            catch (Exception ex) { Log.Write("打开使用说明失败: " + ex.Message); }
            return;
        }
        Log.Write("使用说明还没生成: " + helpPath);
        tray.BalloonTipTitle = Strings.T("help.title");
        tray.BalloonTipText = Strings.T("help.missing", helpPath);
        tray.ShowBalloonTip(5000);
    }

    void OnThemeLight(object s, EventArgs e) { SetTheme("light"); }
    void OnThemeDark(object s, EventArgs e) { SetTheme("dark"); }
    void OnThemeSystem(object s, EventArgs e) { SetTheme("system"); }

    void SetTheme(string theme)
    {
        if (cfg.Theme == theme) { UpdateThemeMenu(); return; }
        cfg.Theme = theme;
        Theme.Mode = theme;          // 更新全局色板
        cfg.Save();
        BuildMenu();                 // 重建菜单（颜色会在下次 ShowAt 时生效）
        UpdateThemeMenu();           // 重建后勾选要补上，不然要等下一次换图才恢复
        Log.Write("主题 -> " + theme);
    }

    void UpdateThemeMenu()
    {
        if (themeLightItem == null) return;
        themeLightItem.Checked = (cfg.Theme == "light");
        themeDarkItem.Checked  = (cfg.Theme == "dark");
        themeSysItem.Checked   = (cfg.Theme == "system");
    }

    void OnLangZh(object s, EventArgs e) { SetLang("zh"); }
    void OnLangEn(object s, EventArgs e) { SetLang("en"); }

    void SetLang(string lang)
    {
        if (cfg.Lang == lang) return;
        cfg.Lang = lang;
        Strings.Lang = lang;
        cfg.Save();
        BuildMenu();   // 菜单文字全部按新语言重建
        UpdateInfo();
        UpdateTbMenu();
        Log.Write("语言 -> " + lang);
    }

    void OnTrayMouseUp(object s, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) PopupMenu.ShowAt(menuModel.MenuItems, Control.MousePosition);
    }

    void UpdateInfo()
    {
        if (LiveMode)
        {
            infoItem.Text = Strings.T("info.live", files.Count);
            tray.Text = "TrayWall";
            UpdateThemeMenu();
            return;
        }
        if (WebMode)
        {
            infoItem.Text = Strings.T("info.web", webFiles.Count);
            tray.Text = "TrayWall";
            UpdateThemeMenu();
            return;
        }
        string mode = cfg.Shuffle ? Strings.T("mode.random.s") : (cfg.OrderByTime ? Strings.T("mode.time.s") : Strings.T("mode.name.s"));
        infoItem.Text = Paused
            ? Strings.T("info.paused", files.Count, mode)
            : Strings.T("info", files.Count, Strings.Human(cfg.IntervalSec), mode);
        if (intervalRoot != null) intervalRoot.Text = Strings.T("interval", PausedText());
        if (pauseItem != null) pauseItem.Checked = Paused;
        randomItem.Checked = cfg.Shuffle;
        if (timeItem != null) timeItem.Checked = !cfg.Shuffle && cfg.OrderByTime;
        seqItem.Checked = !cfg.Shuffle && !cfg.OrderByTime;
        tray.Text = Strings.T("tray", files.Count, cfg.Shuffle ? Strings.T("tray.free") : (cfg.OrderByTime ? Strings.T("tray.time") : Strings.T("tray.name")));
        UpdateThemeMenu();
    }

    void UpdateTbMenu()
    {
        if (tbRoot == null) return;
        for (int i = 0; i < 7; i++)
        {
            if (tbSceneRoots[i] == null) continue;
            tbSceneRoots[i].Text = Strings.T("scene.item", Strings.Scene(i), Strings.Style(cfg.SceneStyle[i]));
            for (int s = 0; s < 4; s++) tbStyleItems[i][s].Checked = (cfg.SceneStyle[i] == s);
        }
        if (tbLineItem != null)
        {
            tbLineItem.Text = Strings.T("line", Strings.OnOff(cfg.Line));
            tbLineItem.Checked = cfg.Line;
        }
        if (langZhItem != null) { langZhItem.Checked = (cfg.Lang == "zh"); langEnItem.Checked = (cfg.Lang == "en"); }
        if (taskbar.Scene >= 0) tbRoot.Text = Strings.T("taskbar.scene", Strings.Scene(taskbar.Scene));
    }

    // ================= 壁纸 =================

    void Rescan()
    {
        if (WebMode)
        {
            webFiles = Wallpaper.ScanWeb(cfg.ModeFolder());
            files = new List<string>();
            UpdateInfo();
            return;
        }
        if (LiveMode)
        {
            string lf = cfg.ModeFolder();
            files = Wallpaper.ScanVideo(lf, cfg.OrderByTime);
            files.RemoveAll(delegate(string f) { return badVideos.Contains(f); });   // 播不了的不再进轮播
            if (files.Count == 0) Log.Write("没有可用视频: " + lf);
            UpdateInfo();
            return;
        }
        string folder = cfg.ModeFolder();
        files = Wallpaper.Scan(folder, cfg.OrderByTime);
        if (files.Count == 0) Log.Write("没有可用图片: " + folder);
        UpdateInfo();
    }

    void NextWallpaper()
    {
        if (WebMode) return;   // 可交互模式不轮播图片
        Rescan();   // 每次换图前重扫一遍，新丢进文件夹的图会自动进轮播
        if (files.Count == 0) return;

        string pick;
        if (cfg.Shuffle)
        {
            pick = files[rnd.Next(files.Count)];
            if (files.Count > 1)
            {
                int guard = 0;
                while (pick == current && guard++ < 20) pick = files[rnd.Next(files.Count)];
            }
        }
        else
        {
            pick = files[count % files.Count];
            count++;
        }

        if (LiveMode)
        {
            // 动态壁纸：交给渲染进程播，播完它会报 ended，这边再换下一个
            EnsureLive();
            if (!live.Start()) return;
            SyncLiveFade();          // 「无效果」时动态壁纸也要直接切
            live.Play(pick);
            current = pick;
            cfg.Last = pick;
            cfg.Save();
            liveSwitchSince = DateTime.Now;
            Log.Write("换视频: " + pick);
            return;
        }

        // 上一次淡入还没播完就又换图：先把叠层取消掉，不然它结束时会拿旧图盖回去
        if (fadeOverlay != null)
        {
            try { fadeOverlay.Cancel(); } catch { }
            fadeOverlay = null;
        }

        if (cfg.Fade)
        {
            // 淡入淡出：新图先在叠层上渐显，渐显完才真正换系统壁纸
            string target = pick;
            FadeOverlay overlay = null;
            overlay = new FadeOverlay(target, Screen.PrimaryScreen.Bounds, delegate
            {
                if (fadeOverlay != overlay) return;   // 已经被取消了，别把旧图盖回去
                fadeOverlay = null;
                ApplyWallpaper(target);
            });
            fadeOverlay = overlay;
            overlay.FormClosed += delegate { if (fadeOverlay == overlay) fadeOverlay = null; };
            overlay.Show();
            return;
        }

        ApplyWallpaper(pick);
    }

    void ApplyWallpaper(string pick)
    {
        if (Wallpaper.Apply(pick))
        {
            current = pick;
            cfg.Last = pick;
            cfg.Save();
            Log.Write("换图: " + pick);
        }
        else Log.Write("换图失败: " + pick);
    }

    void OnFade(bool on)
    {
        if (cfg.Fade == on) return;
        cfg.Fade = on;
        cfg.Save();
        BuildMenu();
        SyncLiveFade();   // 动态壁纸的切换跟着变：无效果就硬切
        Log.Write("换图过渡 -> " + (on ? "淡入淡出" : "无效果"));
    }

    /// 把「过渡」的设置告诉渲染进程：淡入淡出 1 秒，无效果 0 秒（直接切）
    void SyncLiveFade()
    {
        if (live == null || !live.Running) return;
        live.Send("fade " + (cfg.Fade ? 1000 : 0));
    }

    void OnTick(object s, EventArgs e)
    {
        NextWallpaper();
    }

    // ================= 动态壁纸：渲染进程 + 智能暂停 =================

    void EnsureLive()
    {
        if (live != null) return;
        live = new LiveHost();
        live.Ended += delegate(string f) { OnLiveVideoEvent(); };
        live.NearEnd += delegate(string f) { OnLiveVideoEvent(); };
        // 渲染进程在自己的线程里报错，这儿只记个标记，交给定时器在 UI 线程上处理
        live.Failed += delegate(string m) { pendingFailed = true; lastFailMsg = m; };
        live.BadFile += delegate(string f) { pendingBadFile = f; pendingBadFileAt = DateTime.Now; };
    }

    /// 渲染进程说这个视频播不了：记下来，跳到下一个没坏的。
    /// 全是坏视频时要停下来，不能一直刷着换
    void OnLiveFailed(string msg)
    {
        // 只有渲染进程明确点名了文件才拉黑；挂桌面层失败之类的非文件错误只重试不拉黑
        // （5 秒内的点名才算数：error 和 badfile 是分两行来的，跨 tick 也接得上）
        string bad = (pendingBadFile != null && (DateTime.Now - pendingBadFileAt).TotalSeconds < 5) ? pendingBadFile : null;
        pendingBadFile = null;
        if (!string.IsNullOrEmpty(bad))
        {
            Log.Write("视频播不了: " + bad + " —— " + msg);
            badVideos.Add(bad);
        }
        else
        {
            Log.Write("渲染进程报错（不拉黑）: " + msg);
        }
        pendingReplay = false;   // 别让它重播这个坏的
        pendingEnded = false;

        failStreak++;
        if (failStreak >= 3)
        {
            Log.Write("连续 " + failStreak + " 个视频都播不了，先停下来");
            try
            {
                tray.BalloonTipTitle = "TrayWall";
                tray.BalloonTipText = Strings.T("wmode.videobad");
                tray.ShowBalloonTip(5000);
            }
            catch { }
            return;
        }

        Rescan();   // 坏的那个已经从列表里剔掉了
        if (files.Count == 0) { Log.Write("没有能播的视频了"); return; }
        NextWallpaper();
    }

    /// 渲染进程说视频快播完/播完了：按「切换」的设置决定重播、换下一个，还是等定时
    void OnLiveVideoEvent()
    {
        if (!LiveMode) return;
        failStreak = 0;   // 有视频正常播到头了，连续失败计数清零
        if (cfg.LiveRepeat) pendingReplay = true;                 // 不切换：重播当前这个
        else if (cfg.LiveIntervalSec <= 0) pendingEnded = true;   // 播完换下一个
        // 设了固定时长：不管视频播没播完，到点才换
    }

    void ReplayCurrent()
    {
        if (live == null) return;
        // current 空了就退回上次记录的那个，别顺手换一张新的
        string target = !string.IsNullOrEmpty(current) ? current : cfg.Last;
        if (string.IsNullOrEmpty(target)) { NextWallpaper(); return; }
        SyncLiveFade();
        live.Play(target);
        current = target;
        liveSwitchSince = DateTime.Now;
        Log.Write("重播当前视频: " + target);
    }

    // ===== 动态壁纸「切换」的四个入口 =====

    void OnLiveRepeat(object s, EventArgs e) { cfg.LiveRepeat = true; cfg.LiveIntervalSec = 0; SaveLive(); }
    void OnLiveOff(object s, EventArgs e) { cfg.LiveRepeat = false; cfg.LiveIntervalSec = 0; SaveLive(); }

    void OnLivePreset(object s, EventArgs e)
    {
        var mi = s as MenuItem;
        if (mi == null) return;
        cfg.LiveRepeat = false;
        cfg.LiveIntervalSec = Wallpaper.ToSeconds((string)mi.Tag);
        SaveLive();
    }

    void OnLiveCustom(object s, EventArgs e)
    {
        using (var dlg = new IntervalDialog(cfg.LiveIntervalSec > 0 ? Wallpaper.Canonical(cfg.LiveIntervalSec) : ""))
        {
            if (dlg.ShowDialog() != DialogResult.OK) return;
            cfg.LiveRepeat = false;
            cfg.LiveIntervalSec = Wallpaper.ToSeconds(dlg.CanonicalValue);
            SaveLive();
        }
    }

    void SaveLive()
    {
        cfg.Save();
        liveSwitchSince = DateTime.Now;
        pendingReplay = false;   // 换了设置，之前排队的动作全作废
        pendingEnded = false;
        BuildMenu();
        Log.Write("动态壁纸切换 -> " + LiveText());
    }

    void OnLiveTick(object s, EventArgs e)
    {
        if (pendingReplay) { pendingReplay = false; if (LiveMode) ReplayCurrent(); }
        // 「不切换」时就算有早先排队的「播完换」也作废：这条线上只允许重播当前这个
        if (pendingEnded) { pendingEnded = false; if (LiveMode && !cfg.LiveRepeat) NextWallpaper(); }
        if (pendingFailed) { pendingFailed = false; if (LiveMode) OnLiveFailed(lastFailMsg); }
        if (!LiveMode || live == null) return;

        // 设了固定切换时长：到点就换下一个
        if (!cfg.LiveRepeat && cfg.LiveIntervalSec > 0 &&
            (DateTime.Now - liveSwitchSince).TotalSeconds >= cfg.LiveIntervalSec)
        {
            liveSwitchSince = DateTime.Now;
            NextWallpaper();
            return;
        }

        // 渲染进程崩了就重启，把当前这个视频接着放
        if (!live.Running)
        {
            Log.Write("渲染进程没了，重启");
            livePaused = false;   // 新进程默认在播，状态机别再以为「已经暂停着」
            if (live.Start())
            {
                if (!string.IsNullOrEmpty(current)) live.Play(current);
                SyncLiveFade();   // 「无效果」要重新告诉新进程，不然会退回默认的 1 秒淡入
            }
            // 不 return：接着走下面的暂停判断——崩溃正好撞上锁屏/全屏时，新进程得马上被暂停
        }

        string why;
        bool want = ShouldPause(out why);
        if (want == livePaused) return;
        livePaused = want;
        if (want) { live.Pause(); Log.Write("智能暂停: " + why); }
        else { live.Resume(); Log.Write("智能暂停解除"); }
    }

    /// 该不该暂停：全屏、最大化、电池、锁屏、远程桌面——每一项都能在菜单里单独关掉
    bool ShouldPause(out string why)
    {
        why = "";
        if (cfg.PauseBattery && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline) { why = "用电池"; return true; }
        if (cfg.PauseRemote && Native.GetSystemMetrics(0x1000) != 0) { why = "远程桌面"; return true; }
        if (cfg.PauseLock && locked) { why = "锁屏"; return true; }

        if (!cfg.PauseFullscreen && !cfg.PauseMaximized) return false;
        IntPtr fg = CandidateForeground();
        if (fg == IntPtr.Zero) return false;
        if (cfg.PauseFullscreen && CoversWholeScreen(fg)) { why = "窗口全屏"; return true; }
        if (cfg.PauseMaximized && Native.IsZoomed(fg)) { why = "窗口最大化"; return true; }
        return false;
    }

    string PauseText()
    {
        int n = 0;
        if (cfg.PauseFullscreen) n++;
        if (cfg.PauseMaximized) n++;
        if (cfg.PauseBattery) n++;
        if (cfg.PauseLock) n++;
        if (cfg.PauseRemote) n++;
        return Strings.T("pause", n);
    }

    void RefreshPauseMenu()
    {
        if (pauseRoot == null) return;
        pauseFsItem.Checked = cfg.PauseFullscreen;
        pauseMaxItem.Checked = cfg.PauseMaximized;
        pauseBatItem.Checked = cfg.PauseBattery;
        pauseLockItem.Checked = cfg.PauseLock;
        pauseRemoteItem.Checked = cfg.PauseRemote;
        pauseRoot.Text = PauseText();
    }

    void OnPauseToggle(object s, EventArgs e)
    {
        var mi = s as MenuItem;
        if (mi == null) return;
        string k = mi.Tag as string;
        bool now;
        switch (k)
        {
            case "fullscreen": cfg.PauseFullscreen = !cfg.PauseFullscreen; now = cfg.PauseFullscreen; break;
            case "maximized": cfg.PauseMaximized = !cfg.PauseMaximized; now = cfg.PauseMaximized; break;
            case "battery": cfg.PauseBattery = !cfg.PauseBattery; now = cfg.PauseBattery; break;
            case "lock": cfg.PauseLock = !cfg.PauseLock; now = cfg.PauseLock; break;
            case "remote": cfg.PauseRemote = !cfg.PauseRemote; now = cfg.PauseRemote; break;
            default: return;
        }
        cfg.Save();
        RefreshPauseMenu();
        Log.Write("智能暂停 " + k + " -> " + (now ? "开" : "关"));
    }

    /// 拿当前有焦点的窗口；桌面、任务栏、我们自己的层和对话框都不算（返回 Zero）
    IntPtr CandidateForeground()
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero) return IntPtr.Zero;

        var sb = new System.Text.StringBuilder(64);
        Native.GetClassName(fg, sb, 64);
        string cls = sb.ToString();
        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
            cls == "Shell_SecondaryTrayWnd" || cls.StartsWith("WindowsForms10")) return IntPtr.Zero;
        return fg;
    }

    /// 真全屏：窗口矩形把整块主屏盖住，连任务栏那条也盖住
    bool CoversWholeScreen(IntPtr fg)
    {
        Native.RECT r;
        if (!Native.GetWindowRect(fg, out r)) return false;
        var b = Screen.PrimaryScreen.Bounds;
        return r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
    }
    void OnNext(object s, EventArgs e) { NextWallpaper(); }
    void OnRescan(object s, EventArgs e) { badVideos.Clear(); failStreak = 0; Rescan(); if (!Paused) NextWallpaper(); }

    // ================= 换图间隔 =================

    void OnIntervalPreset(object s, EventArgs e)
    {
        var mi = s as MenuItem;
        if (mi == null) return;
        ApplyInterval((string)mi.Tag);
    }

    void OnIntervalCustom(object s, EventArgs e)
    {
        using (var dlg = new IntervalDialog(Paused ? "" : Wallpaper.Canonical(cfg.IntervalSec)))
        {
            if (dlg.ShowDialog() != DialogResult.OK) return;
            ApplyInterval(dlg.CanonicalValue);
        }
    }

    /// 「不切换」是个开关：暂停时再点一次，恢复到暂停前的间隔
    void OnIntervalPause(object s, EventArgs e)
    {
        if (Paused) ApplyInterval(Wallpaper.Canonical(cfg.PrevIntervalSec > 0 ? cfg.PrevIntervalSec : 1800));
        else ApplyInterval("0");
    }

    void ApplyInterval(string canon)
    {
        if (canon == null) return;
        if (canon == "0")
        {
            if (cfg.IntervalSec > 0) cfg.PrevIntervalSec = cfg.IntervalSec;   // 记住暂停前的间隔
            cfg.IntervalSec = 0;
            if (wallpaperTimer != null) wallpaperTimer.Stop();
            Log.Write("换图间隔 -> 不切换（暂停轮播）");
        }
        else
        {
            cfg.IntervalSec = Wallpaper.ToSeconds(canon);
            if (wallpaperTimer != null)
            {
                wallpaperTimer.Stop();
                wallpaperTimer.Interval = Math.Max(5, cfg.IntervalSec) * 1000;
                wallpaperTimer.Start();
            }
            Log.Write("换图间隔 -> " + canon + "（" + cfg.IntervalSec + " 秒）");
        }
        cfg.Save();
        UpdateInfo();
    }

    // ================= 切换方式 =================

    void OnModeRandom(object s, EventArgs e) { SetOrderMode(true, cfg.OrderByTime); }
    void OnModeTime(object s, EventArgs e) { SetOrderMode(false, true); }
    void OnModeSeq(object s, EventArgs e) { SetOrderMode(false, false); }

    void SetOrderMode(bool toShuffle, bool byTime)
    {
        if (cfg.Shuffle == toShuffle && (toShuffle || cfg.OrderByTime == byTime)) { UpdateInfo(); return; }
        cfg.Shuffle = toShuffle;
        cfg.OrderByTime = byTime;
        Rescan();   // 换了排序规则，列表要重排
        // 从当前这张的下一张开始，而不是从头
        int idx = files.FindIndex(f => string.Equals(f, current, StringComparison.OrdinalIgnoreCase));
        count = idx >= 0 ? idx + 1 : 0;
        cfg.Save();
        UpdateInfo();
        Log.Write("切换方式 -> " + (toShuffle ? "自由（随机）" : (byTime ? "顺序（按导入时间）" : "顺序（按文件名）")));
        if (!Paused) NextWallpaper();   // 暂停轮播时只重排，不换图
    }

    // ================= 桌面图标 =================

    void OnWatchTick(object s, EventArgs e)
    {
        if (!cfg.DblClick || busy) { lastDown = false; return; }

        short st = Native.GetAsyncKeyState(0x01);   // VK_LBUTTON
        bool down = (st & 0x8000) != 0;
        // 0x0001 =「上次调用以来按下过」：快速双击整个落在两次轮询之间时，只看“此刻按着”会漏掉
        bool pressedSinceLastPoll = (st & 0x0001) != 0;
        if (!down && !pressedSinceLastPoll) { lastDown = false; return; }
        if (down && lastDown) return;                // 按住不放，只算按下那一次
        lastDown = down;

        Native.POINT pt;
        if (!Native.GetCursorPos(out pt)) return;

        Log.Debug(string.Format("点击 ({0},{1}) 类名链: {2} ｜根窗口: {3}", pt.X, pt.Y, DesktopIcons.ClassChain(pt), DesktopIcons.RootClass(pt)));

        // 只认根窗口是 Progman / WorkerW 才算桌面：资源管理器窗口里也有 SHELLDLL_DefView，会误触
        bool onDesktop = DesktopIcons.IsDesktop(pt);
        Log.Debug("算桌面=" + onDesktop.ToString());

        // 图标已经藏起来时不做“点在图标上”的判定——那时候屏幕上没图标，双击哪儿都该是恢复
        bool iconsHidden = DesktopIcons.HiddenNow() == 1;
        if (onDesktop && !iconsHidden && DesktopIcons.OnIcon(pt))
        {
            Log.Debug("点在图标上 → 忽略（不当成空白桌面）");
            lastClickTick = 0;
        }
        else if (onDesktop)
        {
            int now = Environment.TickCount;
            int dt = now - lastClickTick;
            bool sameSpot = Math.Abs(pt.X - lastPt.X) <= 8 && Math.Abs(pt.Y - lastPt.Y) <= 8;
            if (lastClickTick != 0 && dt >= MinDoubleClickMs && dt <= MaxDoubleClickMs && sameSpot)
            {
                lastClickTick = 0;
                Log.Debug("识别为桌面双击（间隔 " + dt + "ms）→ 触发切换");
                ToggleDesktopIcons("双击桌面");
            }
            else { lastClickTick = now; lastPt = pt; }
        }
        else lastClickTick = 0;
    }

    void ToggleDesktopIcons(string source)
    {
        if (busy) return;
        busy = true;
        try
        {
            int state = DesktopIcons.Toggle();
            if (state < 0) Log.Write("找不到桌面视图，本次没切换");
            else
            {
                weHidIcons = (state == 1);
                MarkIconsHidden(weHidIcons);
                Log.Write("桌面图标切换（" + source + "）→ 现在 " + (state == 1 ? "已隐藏" : "已显示"));
            }
        }
        finally { busy = false; }
    }

    static string IconFlagPath { get { return Path.Combine(AppConfig.Dir, "icons-hidden-by-us.flag"); } }

    /// 记一笔「图标是本程序藏的」：退出时只还原自己藏的，用户在系统设置里关掉的不动。
    /// 记在文件里，是因为程序被强杀后这个标记不能丢
    static void MarkIconsHidden(bool hidden)
    {
        try
        {
            if (hidden) File.WriteAllText(IconFlagPath, "1");
            else if (File.Exists(IconFlagPath)) File.Delete(IconFlagPath);
        }
        catch { }
    }

    void OnToggleDbl(object s, EventArgs e)
    {
        cfg.DblClick = !cfg.DblClick;
        dblItem.Checked = cfg.DblClick;
        dblItem.Text = Strings.T("dbl", Strings.OnOff(cfg.DblClick));
        cfg.Save();
        Log.Write("双击桌面隐藏图标 -> " + (cfg.DblClick ? "开" : "关"));
    }

    void OnToggleIconsNow(object s, EventArgs e) { ToggleDesktopIcons("托盘菜单"); }

    // ================= 开机自启 =================

    static bool AutoStartOn()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                if (k == null) return false;
                string v = k.GetValue(RunValueName) as string;
                return !string.IsNullOrEmpty(v);
            }
        }
        catch { return false; }
    }

    static void SetAutoStart(bool on, string exePath)
    {
        using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
        {
            if (k == null) return;
            if (on) k.SetValue(RunValueName, "\"" + exePath + "\"");
            else k.DeleteValue(RunValueName, false);
        }
    }

    void OnToggleAutoStart(object s, EventArgs e)
    {
        bool want = !AutoStartOn();
        try { SetAutoStart(want, Application.ExecutablePath); }
        catch (Exception ex)
        {
            Log.Write("设置开机自启失败: " + ex.Message);
            autoItem.Text = Strings.T("autostart", "?");
            return;
        }
        autoItem.Checked = want;
        autoItem.Text = Strings.T("autostart", Strings.OnOff(want));
        Log.Write("开机自启 -> " + (want ? "开（" + Application.ExecutablePath + "）" : "关"));
    }

    // ================= 任务栏外观 =================

    void OnSceneTick(object s, EventArgs e)
    {
        if (CheckQuitFlag()) return;
        taskbar.Apply(TaskbarStyle.DetectScene(), false);
        UpdateTbMenu();
        taskbar.Watch();
    }

    /// 安装/卸载时安装程序会放一个 quit.flag：看到就自己走正常的退出流程。
    /// 程序没有主窗口，taskkill 不带 /F 关不掉它；强杀又不会走 OnExit，任务栏和图标就还原不了
    bool CheckQuitFlag()
    {
        try
        {
            string flag = Path.Combine(AppConfig.Dir, "quit.flag");
            if (!File.Exists(flag)) return false;
            try { File.Delete(flag); } catch { }
            Log.Write("收到退出请求，正常退出");
            Shutdown();
            return true;
        }
        catch (Exception ex) { Log.Write("处理退出请求失败: " + ex.Message); return false; }
    }

    void OnTbStyleClick(object s, EventArgs e)
    {
        var mi = s as MenuItem;
        if (mi == null) return;
        int tag = (int)mi.Tag;
        int scene = tag / 10, style = tag % 10;
        if (scene < 0 || scene > 6 || style < 0 || style > 3) return;
        cfg.SceneStyle[scene] = style;
        cfg.Save();
        UpdateTbMenu();
        if (scene == taskbar.Scene) taskbar.Apply(scene, true);
        Log.Write("任务栏样式 " + AppConfig.SceneNames[scene] + " -> " + AppConfig.StyleNames[style]);
    }

    void OnTbColorClick(object s, EventArgs e)
    {
        var mi = s as MenuItem;
        if (mi == null) return;
        int scene = (int)mi.Tag;
        uint original = cfg.SceneColor[scene];
        uint picked;
        Action<uint> live = delegate(uint c)
        {
            cfg.SceneColor[scene] = c;
            if (scene == taskbar.Scene) taskbar.Apply(scene, true);   // 实时预览：拖动就生效
        };
        bool ok = ColorPickDialog.Pick(original, Strings.T("dlg.color.title", Strings.Scene(scene)), live, out picked);
        cfg.SceneColor[scene] = ok ? picked : original;
        if (scene == taskbar.Scene) taskbar.Apply(scene, true);
        cfg.Save();
        Log.Write("任务栏主题色 " + AppConfig.SceneNames[scene] + " -> 0x" + cfg.SceneColor[scene].ToString("X8") + (ok ? "" : "（取消，已恢复）"));
    }

    void OnTbLineClick(object s, EventArgs e)
    {
        cfg.Line = !cfg.Line;
        cfg.Save();
        UpdateTbMenu();
        taskbar.Apply(taskbar.Scene < 0 ? 0 : taskbar.Scene, true);
        Log.Write("任务栏细线 -> " + (cfg.Line ? "开" : "关"));
    }

    // ================= 恢复默认设置 =================

    /// 默认口径：不切换壁纸、开机自启关、顺序（按导入时间）、任务栏全还原、主题色清空、双击隐藏开、中文
    void OnResetDefaults(object s, EventArgs e)
    {
        cfg.ApplyDefaults();          // 配置口径统一在 AppConfig 里
        Strings.Lang = cfg.Lang;
        if (wallpaperTimer != null) wallpaperTimer.Stop();   // 不切换壁纸：定时器停掉，当前这张不动

        // 开机自启 -> 关（注册表删掉，不留空值）
        try
        {
            if (AutoStartOn()) SetAutoStart(false, Application.ExecutablePath);
        }
        catch (Exception ex) { Log.Write("恢复默认时关开机自启失败: " + ex.Message); }

        cfg.Save();

        // 排序规则变了要重排，并从当前这张的下一张接着走
        Rescan();
        int idx = files.FindIndex(f => string.Equals(f, current, StringComparison.OrdinalIgnoreCase));
        count = idx >= 0 ? idx + 1 : 0;

        taskbar.Apply(taskbar.Scene < 0 ? 0 : taskbar.Scene, true);
        BuildMenu();
        UpdateInfo();
        UpdateTbMenu();

        Log.Write("已恢复默认设置：不切换壁纸 / 开机自启关 / 顺序（按导入时间）/ 任务栏还原 / 主题色无 / 双击隐藏开 / 中文");
        tray.BalloonTipTitle = "TrayWall";
        tray.BalloonTipText = Strings.T("reset.done");
        tray.ShowBalloonTip(3000);
    }

    // ================= 退出 =================

    void OnExit(object s, EventArgs e) { Shutdown(); }

    /// 正常退出和「收到退出请求」都走这里：先还原桌面，再退
    void Shutdown()
    {
        if (wallpaperTimer != null) wallpaperTimer.Stop();
        if (watchTimer != null) watchTimer.Stop();
        if (sceneTimer != null) sceneTimer.Stop();
        if (liveTimer != null) liveTimer.Stop();
        if (live != null) { try { live.Stop(); } catch { } }

        // 只还原本程序藏起来的图标——用户在系统设置里自己关掉的不动
        try
        {
            bool ours = weHidIcons || File.Exists(IconFlagPath);
            if (ours && DesktopIcons.HiddenNow() == 1)
            {
                DesktopIcons.Toggle();
            }
        }
        catch (Exception ex) { Log.Write("退出前恢复图标失败: " + ex.Message); }

        // 退出时总是清掉标记，防止下次启动读到旧标记
        try { MarkIconsHidden(false); } catch { }

        try { taskbar.Restore(); }
        catch (Exception ex) { Log.Write("退出前还原任务栏失败: " + ex.Message); }

        tray.Visible = false;
        tray.Dispose();
        Log.Write("退出");
        Application.Exit();
    }

    // ================= 托盘图标 =================

    static Icon LoadAppIcon() { return AppIcon.LoadTray(); }
}
