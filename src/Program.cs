using System;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        // 单实例：重复点图标只留一个进程
        bool freshInstance;
        using (var mutex = new System.Threading.Mutex(true, "TrayWall_SingleInstance_v1", out freshInstance))
        {
            if (!freshInstance) return;
            GC.KeepAlive(mutex);
            Run();
        }
    }

    static void Run()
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

        Application.Run(new TrayApp(cfg));
    }
}
