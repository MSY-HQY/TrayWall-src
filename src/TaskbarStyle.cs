using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// 任务栏外观：七场景判定、把样式写给注入件、注入、以及 explorer 重启后的自愈。
class TaskbarStyle
{
    readonly AppConfig cfg;
    readonly string tapDir;
    readonly string tapDll;
    readonly string injectExe;
    readonly string stylePath;
    readonly string alivePath;

    public int Scene = -1;
    int lastAppliedStyle = -1;
    bool injecting;
    DateTime nextInjectAllowed = DateTime.MinValue;
    DateTime lastWatch = DateTime.MinValue;

    public TaskbarStyle(AppConfig config)
    {
        cfg = config;
        tapDir = AppConfig.TapDir;
        tapDll = Path.Combine(tapDir, "tw_tap.dll");
        injectExe = Path.Combine(tapDir, "tw_inject.exe");
        stylePath = Path.Combine(tapDir, "tw_style.txt");
        alivePath = Path.Combine(tapDir, "tw_tap.alive");
        EnsureTapFiles();
    }

    // 注入件和注入工具放在 %AppData%\TrayWall\tw\，程序装到 Program Files 也能写
    void EnsureTapFiles()
    {
        try
        {
            Directory.CreateDirectory(tapDir);
            string srcDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tw");
            CopyIfDifferent(Path.Combine(srcDir, "tw_tap.dll"), tapDll);
            CopyIfDifferent(Path.Combine(srcDir, "tw_inject.exe"), injectExe);
        }
        catch (Exception e) { Log.Write("准备注入件失败: " + e.Message); }
    }

    static void CopyIfDifferent(string src, string dst)
    {
        if (!File.Exists(src)) return;
        if (File.Exists(dst) && SameFile(src, dst)) return;
        File.Copy(src, dst, true);
    }

    /// 只比长度会漏掉「大小碰巧一样」的新版本——换 DLL 时两边字节数一样就不替换，
    /// 修复就白做了。所以逐字节比一遍（注入件才两百多 KB，代价可以忽略）
    static bool SameFile(string a, string b)
    {
        try
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            using (var sa = File.OpenRead(a))
            using (var sb = File.OpenRead(b))
            {
                var ba = new byte[8192];
                var bb = new byte[8192];
                int na;
                while ((na = sa.Read(ba, 0, ba.Length)) > 0)
                {
                    int nb = sb.Read(bb, 0, bb.Length);
                    if (na != nb) return false;
                    for (int i = 0; i < na; i++) if (ba[i] != bb[i]) return false;
                }
                return true;
            }
        }
        catch { return false; }
    }

    public void Write(int style, uint argb, int line)
    {
        try
        {
            Directory.CreateDirectory(tapDir);
            File.WriteAllText(stylePath,
                "style=" + style + "\r\ncolor=0x" + argb.ToString("X8") + "\r\nline=" + line + "\r\n",
                new System.Text.UTF8Encoding(false));
        }
        catch (Exception e) { Log.Write("写任务栏样式失败: " + e.Message); }
    }

    public void Apply(int scene, bool force)
    {
        if (scene < 0 || scene > 6) scene = 0;
        if (!force && scene == Scene) return;
        Scene = scene;
        int style = cfg.SceneStyle[scene];
        uint color = cfg.SceneColor[scene];
        if (style == 1) color = (color & 0x00FFFFFF) | 0xFF000000;   // 不透明：alpha 拉满
        Write(style, color, cfg.Line ? 1 : 0);
        if (style != lastAppliedStyle)
        {
            lastAppliedStyle = style;
            Log.Write("任务栏场景 -> " + AppConfig.SceneNames[scene] + "（" + AppConfig.StyleNames[style] + "）");
        }
    }

    /// 退出前还原：注入件每 500ms 读一次样式文件
    public void Restore()
    {
        Write(0, 0x00000000, 1);
        System.Threading.Thread.Sleep(700);
    }

    public static int DetectScene()
    {
        try
        {
            Native.SYSTEM_POWER_STATUS sp;
            if (Native.GetSystemPowerStatus(out sp) && sp.SystemStatusFlag == 1) return 6;

            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return 0;
            var sb = new System.Text.StringBuilder(256);
            Native.GetClassName(fg, sb, 256);
            string cls = sb.ToString();
            sb.Length = 0;
            Native.GetWindowText(fg, sb, 256);
            string title = sb.ToString();

            if (cls == "MultitaskingViewFrame" || title == "Task View" || title == "任务视图") return 5;
            if (cls == "Windows.UI.Core.CoreWindow")
                return (title.IndexOf("Search", StringComparison.OrdinalIgnoreCase) >= 0 || title.Contains("搜索")) ? 4 : 3;
            if (cls == "SearchHost") return 4;
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return 0;

            Native.RECT r;
            if (!Native.GetWindowRect(fg, out r)) return 1;
            Rectangle wa = Screen.FromHandle(fg).WorkingArea;
            bool covers = r.Left <= wa.Left + 2 && r.Top <= wa.Top + 2 && r.Right >= wa.Right - 2 && r.Bottom >= wa.Bottom - 2;
            return covers ? 2 : 1;
        }
        catch { return 1; }
    }

    // 注入交给子进程 tw_inject.exe：进程内自己钩两次都失败过，子进程三次全成
    public void Inject()
    {
        if (!File.Exists(injectExe)) { Log.Write("缺少注入工具：" + injectExe); return; }
        try
        {
            if (File.Exists(alivePath) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(alivePath)).TotalSeconds <= 10)
            {
                Log.Write("注入件还在 explorer 里跑着，跳过注入");
                return;
            }
        }
        catch { }

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(injectExe, "\"" + tapDll + "\"");
                psi.WorkingDirectory = tapDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                var p = System.Diagnostics.Process.Start(psi);
                p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(40000))
                {
                    try { p.Kill(); } catch { }
                    Log.Write("注入工具超时（第 " + attempt + " 次）");
                }
                else
                {
                    Log.Write("注入工具退出码=" + p.ExitCode + "（第 " + attempt + " 次）");
                    if (p.ExitCode == 0) return;
                }
            }
            catch (Exception ex) { Log.Write("注入工具异常: " + ex.Message); }
            System.Threading.Thread.Sleep(2000);
        }
        Log.Write("注入三次都没成功");
    }

    /// 心跳看门狗：注入件每 2 秒写一次 tw_tap.alive，超过 10 秒没更新就重新注入
    /// （explorer 重启后 DLL 没了，靠这个自己补上）
    public void Watch()
    {
        try
        {
            if (injecting) return;
            DateTime now = DateTime.UtcNow;
            if (now < nextInjectAllowed) return;
            if ((now - lastWatch).TotalSeconds < 5) return;
            lastWatch = now;

            DateTime hb = File.Exists(alivePath) ? File.GetLastWriteTimeUtc(alivePath) : DateTime.MinValue;
            if ((now - hb).TotalSeconds <= 10) return;

            Log.Write("注入件心跳超时，重新注入");
            injecting = true;
            nextInjectAllowed = now.AddSeconds(30);
            var th = new System.Threading.Thread(delegate() { try { Inject(); } finally { injecting = false; } });
            th.IsBackground = true;
            th.Start();
        }
        catch { }
    }

    public void InjectAsync()
    {
        injecting = true;
        nextInjectAllowed = DateTime.UtcNow.AddSeconds(30);
        var th = new System.Threading.Thread(delegate() { try { Inject(); } finally { injecting = false; } });
        th.IsBackground = true;
        th.Start();
    }
}
