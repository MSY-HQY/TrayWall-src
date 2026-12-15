using System;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // 单实例：重复点图标只留一个进程
        bool freshInstance;
        using (var mutex = new System.Threading.Mutex(true, "TrayWall_SingleInstance_v1", out freshInstance))
        {
            if (!freshInstance) return;
            GC.KeepAlive(mutex);
            Run(args);
        }
    }

    static void Run(string[] args)
    {
        // 必须开 DPI 感知：不开的话坐标会被当逻辑坐标，命中判定全错
        try { Native.SetProcessDPIAware(); } catch { }

        Application.EnableVisualStyles();

        Log.Init(AppConfig.LogPath);

        // 别弹 .NET 那个「未经处理的异常」框：记进日志，程序尽量接着干
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
        {
            Log.Write("UI 线程异常: " + e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
        {
            Log.Write("未处理异常: " + e.ExceptionObject);
        };

        var cfg = AppConfig.Load();

        // 命令行开关（自查用，平时用托盘菜单）：
        //   --mode=random|order      切换方式
        //   --folder=D:\图片        换壁纸文件夹
        //   --dblclick=on|off        双击桌面隐藏图标
        //   --interval=10m           换图间隔
        //   --toggle-icons           只切一次桌面图标就退出
        //   --probe=1407,601         打印这一点的类名链和命中的图标序号
        bool cliOnly = false;
        foreach (string a in args)
        {
            string s = a.Trim();
            if (s.StartsWith("--mode=", StringComparison.OrdinalIgnoreCase))
            {
                string v = s.Substring(7).Trim().ToLowerInvariant();
                if (v == "random" || v == "自由") { cfg.Shuffle = true; cliOnly = true; }
                else if (v == "order" || v == "顺序") { cfg.Shuffle = false; cliOnly = true; }
            }
            else if (s.StartsWith("--folder=", StringComparison.OrdinalIgnoreCase))
            {
                string v = s.Substring(9).Trim().Trim('"');
                if (v.Length > 0) { cfg.Folder = v; cliOnly = true; }
            }
            else if (s.StartsWith("--dblclick=", StringComparison.OrdinalIgnoreCase))
            {
                string v = s.Substring(11).Trim().ToLowerInvariant();
                cfg.DblClick = !(v == "off" || v == "0" || v == "false" || v == "no" || v == "关");
                cliOnly = true;
            }
            else if (s.StartsWith("--interval=", StringComparison.OrdinalIgnoreCase))
            {
                string canon = Wallpaper.ParseInterval(s.Substring(11));
                if (canon != null) { cfg.IntervalSec = Wallpaper.ToSeconds(canon); cliOnly = true; }
                else Console.WriteLine("interval 格式不对，写法：45s / 10m / 2h / 1d");
            }
            else if (s.Equals("--toggle-icons", StringComparison.OrdinalIgnoreCase))
            {
                int state = DesktopIcons.Toggle();
                Console.WriteLine(state < 0 ? "FAIL 找不到桌面视图" : "OK HideIcons=" + state);
                return;
            }
            else if (s.StartsWith("--probe=", StringComparison.OrdinalIgnoreCase))
            {
                string[] xy = s.Substring(8).Split(',');
                int px, py;
                if (xy.Length == 2 && int.TryParse(xy[0], out px) && int.TryParse(xy[1], out py))
                {
                    var pt = new Native.POINT();
                    pt.X = px; pt.Y = py;
                    string chain = DesktopIcons.ClassChain(pt);
                    Console.WriteLine("  类名链: " + (chain.Length == 0 ? "(空 —— 坐标没找到窗口，多半是 DPI 问题)" : chain));
                    IntPtr lv = DesktopIcons.FindListViewUnder(pt);
                    int idx = lv == IntPtr.Zero ? -1 : DesktopIcons.HitTestIconIndex(lv, pt);
                    Console.WriteLine("  点 ({0},{1})  根窗口={2}  命中图标序号={3}", px, py, DesktopIcons.RootClass(pt), idx);
                    return;
                }
            }
        }

        if (cliOnly)
        {
            cfg.Save();
            Console.WriteLine("配置已更新: folder=" + cfg.Folder + " interval=" + Wallpaper.Canonical(cfg.IntervalSec)
                + " shuffle=" + (cfg.Shuffle ? "1" : "0") + " dblclick=" + (cfg.DblClick ? "1" : "0"));
            return;
        }

        Application.Run(new TrayApp(cfg));
    }
}
