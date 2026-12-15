using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// 渲染进程（独立 exe）：建一块挂在桌面层的窗口，让 libmpv 把视频画进去。
// 跟控制器用标准输入输出说话：一行一条命令，一行一条事件。
// 播放崩了只死这个进程，桌面图标和任务栏透明不受影响。
static class PlayerMain
{
    static PlayerHost host;

    [STAThread]
    static void Main()
    {
        // 别弹 .NET 那个「未经处理的异常」框：记到 player.log 里，程序尽量接着干
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
        {
            Log.Write("UI 线程异常: " + e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
        {
            Log.Write("未处理异常: " + e.ExceptionObject);
        };

        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Log.Init(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayWall", "player.log"));

        host = new PlayerHost();
        var reader = new Thread(ReadStdin) { IsBackground = true };
        reader.Start();
        Application.Run(host.Context);
    }

    static void ReadStdin()
    {
        try
        {
            string line;
            while ((line = Console.In.ReadLine()) != null) host.Enqueue(line);
        }
        catch { }
        host.Enqueue("quit");   // 控制器那边断了就自己收摊
    }
}

// 一块视频层：一个无边框窗口 + 一个 mpv 实例。透明度可以拉，拉完再关。
class Layer : Form
{
    public Mpv Mpv;
    public string Path;
    public bool Reported;      // 播完/出错只报一次

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr h, int idx);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr h, int idx, int v);

    const int GWL_EXSTYLE = -20;
    const int WS_EX_LAYERED = 0x80000;
    const uint LWA_ALPHA = 0x2;

    System.Windows.Forms.Timer ramp;
    int step, steps;
    bool fadeIn;
    Action onDone;

    public Layer(Rectangle bounds)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        BackColor = Color.Black;
        Opacity = 0;
    }

    protected override bool ShowWithoutActivation { get { return true; } }   // 它是壁纸，不抢焦点

    /// 自己改透明度：mpv 播完之后会把我们窗口上的分层样式弄掉，Form.Opacity 那条路就报「参数错误」。
    /// 这里每次先补回 WS_EX_LAYERED 再设 alpha，稳。
    void SetAlpha(double a)
    {
        if (!IsHandleCreated) return;
        IntPtr h = Handle;
        int ex = GetWindowLong(h, GWL_EXSTYLE);
        if ((ex & WS_EX_LAYERED) == 0) SetWindowLong(h, GWL_EXSTYLE, ex | WS_EX_LAYERED);
        byte v = (byte)Math.Round(Math.Max(0, Math.Min(1, a)) * 255);
        if (!SetLayeredWindowAttributes(h, 0, v, LWA_ALPHA))
            Log.Write("设透明度失败 alpha=" + v + " exstyle=0x" + ex.ToString("X"));
    }

    public void StartFadeIn(int ms, Action done) { Start(ms, true, done); }
    public void StartFadeOut(int ms, Action done) { Start(ms, false, done); }

    public void StopRamp() { if (ramp != null) ramp.Stop(); }

    /// 立刻把透明度设成给定值（不做渐变）
    public void SetAlphaNow(double a) { SetAlpha(a); }

    void Start(int ms, bool inward, Action done)
    {
        if (IsDisposed) return;
        fadeIn = inward;
        onDone = done;
        if (ms <= 0)
        {
            SetAlpha(inward ? 1.0 : 0.0);
            if (done != null) done();
            return;
        }
        steps = Math.Max(1, ms / 25);
        step = 0;
        if (ramp == null) { ramp = new System.Windows.Forms.Timer(); ramp.Interval = 25; ramp.Tick += OnRamp; }
        ramp.Start();
    }

    void OnRamp(object s, EventArgs e)
    {
        // 窗口已经关了/拆了，就别再动它——不然系统会报「参数错误」
        if (IsDisposed || !IsHandleCreated) { if (ramp != null) ramp.Stop(); return; }

        step++;
        double t = Math.Min(1.0, step / (double)steps);
        try { SetAlpha(fadeIn ? t : 1.0 - t); }
        catch (Exception ex)
        {
            // 改不了透明度就到此为止，别让这一层卡着
            ramp.Stop();
            Log.Write("淡入淡出中断(" + (fadeIn ? "淡入" : "淡出") + " 第" + step + "/" + steps + " 步 句柄="
                + (IsHandleCreated ? Handle.ToString() : "已销毁") + " 已释放=" + IsDisposed + "): " + ex.Message);
            if (onDone != null) onDone();
            return;
        }
        if (step < steps) return;
        ramp.Stop();
        if (onDone != null) onDone();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (ramp != null) { ramp.Dispose(); ramp = null; }
            if (Mpv != null) { Mpv.Dispose(); Mpv = null; }
        }
        base.Dispose(disposing);
    }
}

class PlayerHost
{
    public readonly ApplicationContext Context = new ApplicationContext();

    readonly Queue<string> cmds = new Queue<string>();
    readonly object gate = new object();
    readonly System.Windows.Forms.Timer pump;

    string fit = "fill";
    int fadeMs = 1000;
    bool paused;

    Layer current;                              // 正在显示的层
    Layer incoming;                             // 正在加载、等第一帧的下一层
    DateTime incomingSince;
    double incomingFirstPos = -1;               // 新层出第一帧时的播放位置：用来等它多播几帧再换
    bool awaitRewind;                           // 重播后要等播放位置真的回到开头，才允许再报 nearend / ended
    DateTime awaitRewindSince;
    readonly List<Layer> dying = new List<Layer>();   // 正在淡出的旧层

    public PlayerHost()
    {
        pump = new System.Windows.Forms.Timer();
        pump.Interval = 60;
        pump.Tick += OnPump;
        pump.Start();
        Emit("ready");
    }

    public void Enqueue(string line) { lock (gate) cmds.Enqueue(line); }

    static void Emit(string s)
    {
        try { Console.Out.WriteLine(s); Console.Out.Flush(); }
        catch { }
        Log.Write("事件: " + s);   // 排障用：事件也落一份到 player.log
    }

    void OnPump(object s, EventArgs e)
    {
        while (true)
        {
            string c;
            lock (gate) { if (cmds.Count == 0) break; c = cmds.Dequeue(); }
            try { Handle(c); }
            catch (Exception ex) { Emit("error " + ex.Message); if (c != null && c.StartsWith("play ") && c.Length > 5) Emit("badfile " + c.Substring(5)); }
        }

        // 快播完了：提前一点通知控制器把下一个送来（旧层先不退，等新层准备好了再退）
        if (current != null && current.Mpv != null && !current.Reported && incoming == null)
        {
            if (awaitRewind)
            {
                double pv;
                string ps = current.Mpv.Get("time-pos");
                if ((double.TryParse(ps, out pv) && pv < 1.0) ||
                    (DateTime.Now - awaitRewindSince).TotalSeconds > 5) awaitRewind = false;
            }
            if (!awaitRewind)
            {
                double dur, pos;
                if (double.TryParse(current.Mpv.Get("duration"), out dur) && dur > 0 &&
                    double.TryParse(current.Mpv.Get("time-pos"), out pos) &&
                    pos >= dur - fadeMs / 1000.0 - 0.6)
                {
                    current.Reported = true;   // 这层交给 nearend 接手，不再报 ended
                    Emit("nearend " + current.Path);
                }
            }
        }

        // 新层出第一帧还不够：再多等它播几帧（0.12 秒左右），避开首帧解码那一下抖动，
        // 然后先在旧层底下铺满、再让旧层淡出——底下的静态壁纸一帧都不会露出来
        if (incoming != null && incoming.Mpv != null)
        {
            double v;
            string pos = incoming.Mpv.Get("time-pos");
            bool started = double.TryParse(pos, out v) && v > 0;
            bool timedOut = (DateTime.Now - incomingSince).TotalSeconds > 3;   // 等不到也认了，别卡住
            if (!started && timedOut) started = true;

            bool steady = false;
            if (started)
            {
                if (incomingFirstPos < 0) incomingFirstPos = v;
                steady = (v - incomingFirstPos) >= 0.12 || timedOut;
            }

            if (steady)
            {
                var fresh = incoming;
                incoming = null;

                if (current != null || dying.Count > 0)
                {
                    fresh.SetAlphaNow(1.0);          // 铺满，被上面的旧层盖着，看不见
                    if (current != null)
                    {
                        var old = current;
                        current = null;
                        dying.Add(old);
                        old.StartFadeOut(fadeMs, delegate { Kill(old); dying.Remove(old); });
                    }
                    current = fresh;
                }
                else
                {
                    current = fresh;                 // 场上没有别的层：正常淡入
                    fresh.StartFadeIn(fadeMs, null);
                }
                Emit("fading " + fresh.Path);
            }
        }

        // 兜底：nearend 没接手的（比如时长读不到）播完/出错才报
        if (current != null && current.Mpv != null && !current.Reported && !awaitRewind)
        {
            if (current.Mpv.Failed) { current.Reported = true; Emit("error " + current.Mpv.LastError); Emit("badfile " + current.Path); }
            else if (current.Mpv.Ended) { current.Reported = true; Emit("ended " + current.Path); }
        }

        // explorer 重启后桌面层会换，窗口得重新挂
        if (!DesktopLayer.Alive() && (current != null || incoming != null || dying.Count > 0))
        {
            foreach (var l in AllLayers()) DesktopLayer.Reattach(l.Handle, l.Bounds);
            Emit("reattached");
        }
    }

    IEnumerable<Layer> AllLayers()
    {
        if (current != null) yield return current;
        if (incoming != null) yield return incoming;
        foreach (var l in dying) yield return l;
    }

    static void Kill(Layer l)
    {
        try { l.StopRamp(); l.Close(); l.Dispose(); } catch { }
    }

    void Handle(string line)
    {
        if (line == null || line.Length == 0) return;
        string cmd = line, arg = "";
        int sp = line.IndexOf(' ');
        if (sp > 0) { cmd = line.Substring(0, sp); arg = line.Substring(sp + 1); }

        switch (cmd)
        {
            case "play": if (arg.Length > 0) Play(arg); break;
            case "pause":
                paused = true;
                EachMpv(delegate(Mpv m) { m.SetPaused(true); });
                Emit("paused");
                break;
            case "resume":
                paused = false;
                EachMpv(delegate(Mpv m) { m.SetPaused(false); });
                Emit("resumed");
                break;
            case "stop": StopAll(); Emit("stopped"); break;
            case "reattach":
                foreach (var l in AllLayers()) DesktopLayer.Reattach(l.Handle, l.Bounds);
                Emit("reattached");
                break;
            case "fade": { int v; if (int.TryParse(arg, out v) && v >= 0 && v <= 5000) { fadeMs = v; Log.Write("过渡时长 -> " + fadeMs + "ms" + (fadeMs == 0 ? "（无效果，直接切）" : "")); } break; }
            case "fit": if (arg.Length > 0) fit = arg; break;
            case "ping": Emit("pong"); break;
            case "status":
                foreach (var l in AllLayers())
                {
                    if (l.Mpv == null) continue;
                    Emit("status " + l.Path + " pos=" + l.Mpv.Get("time-pos") + " dur=" + l.Mpv.Get("duration")
                        + " pause=" + l.Mpv.Get("pause") + " idle=" + l.Mpv.Get("idle-active")
                        + " eof=" + l.Mpv.Get("eof-reached"));
                }
                break;
            case "quit": StopAll(); Context.ExitThread(); break;
        }
    }

    void EachMpv(Action<Mpv> act)
    {
        foreach (var l in AllLayers())
        {
            if (l == null || l.Mpv == null) continue;
            try { act(l.Mpv); } catch { }
        }
    }

    void Play(string path)
    {
        if (!File.Exists(path)) { Emit("error 文件不存在: " + path); Emit("badfile " + path); return; }

        // 同一个文件重播：不新建层、不新建 mpv，让当前这个实例从头再播。
        // 这一层一直是不透明的，所以底下那张静态壁纸不可能露出来。
        if (incoming == null && current != null && current.Mpv != null && !current.Mpv.Failed &&
            string.Equals(current.Path, path, StringComparison.OrdinalIgnoreCase))
        {
            current.Reported = false;          // 下一轮播完还要再报一次，不然不会触发下一次重播
            current.Mpv.Restart();
            if (paused) current.Mpv.SetPaused(true);
            awaitRewind = true;                // seek 要一点时间才生效，期间 pos 还停在片尾，别再报一次
            awaitRewindSince = DateTime.Now;
            incomingSince = DateTime.Now;
            Emit("started " + path);
            return;
        }

        var layer = new Layer(Screen.PrimaryScreen.Bounds);
        layer.Path = path;
        layer.Show();
        if (!DesktopLayer.Attach(layer.Handle, layer.Bounds))
        {
            Kill(layer);
            Emit("error 挂桌面层失败");
            return;
        }

        layer.Mpv = new Mpv(layer.Handle, fit);
        if (layer.Mpv.Failed)
        {
            string err = layer.Mpv.LastError;
            Kill(layer);
            Emit("error " + err);
            Emit("badfile " + path);
            return;
        }
        layer.Mpv.Load(path);
        if (paused) layer.Mpv.SetPaused(true);

        Emit("started " + path);

        // 上一个还没上场就被顶掉了
        if (incoming != null) Kill(incoming);
        incoming = layer;
        incomingSince = DateTime.Now;
        incomingFirstPos = -1;
    }

    void StopAll()
    {
        foreach (var l in AllLayers()) Kill(l);
        current = null;
        incoming = null;
        dying.Clear();
    }
}
