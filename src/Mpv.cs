using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// libmpv（libmpv-2.dll）的最小封装：建实例、下选项、放文件、暂停、收事件。
// 画面画进我们自己给的窗口（wid），这样窗口挂到桌面层的活儿是我们自己做。
class Mpv : IDisposable
{
    const string Dll = "libmpv-2.dll";

    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern IntPtr mpv_create();
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern int mpv_initialize(IntPtr ctx);
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern void mpv_terminate_destroy(IntPtr ctx);
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern int mpv_command(IntPtr ctx, IntPtr args);
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern int mpv_set_option_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern int mpv_set_property_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern IntPtr mpv_get_property_string(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern void mpv_free(IntPtr p);
    [DllImport(Dll, CharSet = CharSet.Ansi)]
    static extern IntPtr mpv_wait_event(IntPtr ctx, double timeout);

    [StructLayout(LayoutKind.Sequential)]
    struct MpvEvent { public int event_id; public int error; public ulong reply_userdata; public IntPtr data; }

    [StructLayout(LayoutKind.Sequential)]
    struct MpvEventEndFile { public int reason; public int error; public long playlist_entry_id; public int playlist_insert_id; public int playlist_insert_num_entries; }

    const int MPV_EVENT_SHUTDOWN = 1;
    const int MPV_EVENT_END_FILE = 7;
    const int END_FILE_REASON_EOF = 0;
    const int END_FILE_REASON_ERROR = 4;

    IntPtr ctx;
    Thread pump;
    volatile bool dead;
    // 重播之后要等播放位置真的回到开头（time-pos < 1.0）才允许再记「播完了」，
    // 否则 mpv 还没执行 seek，pos 还停在片尾，会多报一次 nearend/ended → 宿主再重播一次 → 画面跳回开头。
    volatile bool awaitingRestart;
    bool rewindSeen = true;             // 第一次播放不需要等「回到开头」
    DateTime restartAt = DateTime.MinValue;
    // ctx 归谁用、什么时候销毁，全靠这把锁：别的线程只在锁里读 ctx，销毁只由 Pump 线程自己做。
    // （以前是 Dispose 在 UI 线程直接 mpv_terminate_destroy，Pump 线程还卡在 mpv_wait_event(ctx) 上，
    //   ctx 释放后它接着读 → AccessViolation，整个渲染进程死掉，底下静态壁纸就闪一下。）
    readonly object ctxLock = new object();

    public bool Ended { get; private set; }    // 播完了（正常播到结尾）
    public bool Failed { get; private set; }   // 出错打不开
    public string LastError { get; private set; }

    public Mpv(IntPtr hwnd, string fit)
    {
        ctx = mpv_create();
        if (ctx == IntPtr.Zero) { Failed = true; LastError = "mpv_create 返回空"; return; }

        Set("wid", hwnd.ToString());
        Set("vo", "gpu");
        Set("hwdec", "auto-safe");     // 显卡硬解，核显也扛得住
        Set("ao", "null");             // 壁纸不出声
        Set("osc", "no");
        Set("osd-level", "0");
        Set("input-default-bindings", "no");
        Set("input-vo-keyboard", "no");
        Set("keep-open", "always");     // 播完停在最后一帧，不要黑一下
        Set("stop-screensaver", "no");  // 壁纸是背景，别按住系统不让熄屏（mpv 默认 yes，会挂 ES_DISPLAY_REQUIRED）
        Set("idle", "yes");
        Set("force-window", "yes");
        ApplyFit(fit);

        int r = mpv_initialize(ctx);
        if (r < 0) { Failed = true; LastError = "mpv_initialize 失败 " + r; return; }

        pump = new Thread(Pump) { IsBackground = true };
        pump.Start();
    }

    void ApplyFit(string fit)
    {
        switch (fit)
        {
            case "stretch": Set("keepaspect", "no"); break;                      // 拉伸：不管比例
            case "center":  Set("video-unscaled", "yes"); Set("video-scale", "1"); break;  // 居中：原始大小
            case "fit":     Set("keepaspect", "yes"); Set("panscan", "0"); break;         // 适应：完整显示
            default:        Set("keepaspect", "yes"); Set("panscan", "1"); break;         // 填充：铺满裁边
        }
    }

    void Set(string name, string value)
    {
        lock (ctxLock)
        {
            if (ctx == IntPtr.Zero) return;
            int r = mpv_set_option_string(ctx, name, value);
            if (r < 0) Log.Write("mpv 选项 " + name + "=" + value + " 失败: " + r);
        }
    }

    void SetProp(string name, string value)
    {
        lock (ctxLock)
        {
            if (ctx == IntPtr.Zero) return;
            mpv_set_property_string(ctx, name, value);
        }
    }

    public void Load(string path) { Command("loadfile", path); }
    public void SetPaused(bool paused) { SetProp("pause", paused ? "yes" : "no"); }
    public void SetVolume(int v) { SetProp("volume", v.ToString()); }

    /// 同一个文件从头再播。不重新 loadfile（那会有一瞬间没画面），直接 seek 回开头——
    /// keep-open=always 时文件还开着，seek 完马上出第一帧。
    public void Restart()
    {
        Ended = false;
        awaitingRestart = true;
        rewindSeen = false;
        restartAt = DateTime.Now;
        Command("seek", "0", "absolute");
        SetProp("pause", "no");
    }

    /// 读一个属性（time-pos / pause / idle-active…），读不到返回空串
    public string Get(string name)
    {
        lock (ctxLock)
        {
            if (ctx == IntPtr.Zero) return "";
            IntPtr p = mpv_get_property_string(ctx, name);
            if (p == IntPtr.Zero) return "";
            try
            {
                int len = 0;
                while (Marshal.ReadByte(p, len) != 0) len++;
                byte[] buf = new byte[len];
                Marshal.Copy(p, buf, 0, len);
                return Encoding.UTF8.GetString(buf);
            }
            finally { mpv_free(p); }
        }
    }

    /// 用数组下命令，避免中文路径里带引号/空格被拆坏
    int Command(params string[] args)
    {
        lock (ctxLock)
        {
            if (ctx == IntPtr.Zero) return -1;
            IntPtr arr = Marshal.AllocHGlobal(IntPtr.Size * (args.Length + 1));
            var ptrs = new IntPtr[args.Length];
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    byte[] b = Encoding.UTF8.GetBytes(args[i] + "\0");
                    ptrs[i] = Marshal.AllocHGlobal(b.Length);
                    Marshal.Copy(b, 0, ptrs[i], b.Length);
                    Marshal.WriteIntPtr(arr, i * IntPtr.Size, ptrs[i]);
                }
                Marshal.WriteIntPtr(arr, args.Length * IntPtr.Size, IntPtr.Zero);
                return mpv_command(ctx, arr);
            }
            finally
            {
                for (int i = 0; i < ptrs.Length; i++) if (ptrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(ptrs[i]);
                Marshal.FreeHGlobal(arr);
            }
        }
    }

    void Pump()
    {
        while (!dead)
        {
            IntPtr c;
            lock (ctxLock) { c = ctx; }
            if (c == IntPtr.Zero) break;

            IntPtr p = mpv_wait_event(c, 0.25);
            if (p == IntPtr.Zero) continue;
            var ev = (MpvEvent)Marshal.PtrToStructure(p, typeof(MpvEvent));
            if (ev.event_id == MPV_EVENT_SHUTDOWN) break;
            if (ev.event_id == MPV_EVENT_END_FILE && ev.data != IntPtr.Zero)
            {
                var ef = (MpvEventEndFile)Marshal.PtrToStructure(ev.data, typeof(MpvEventEndFile));
                if (ef.reason == END_FILE_REASON_ERROR) { Failed = true; LastError = "播放出错 " + ef.error; }
            }

            // keep-open=always 时播完不会关文件，改读 eof-reached 判断「播到头了」
            if (awaitingRestart)
            {
                double pv;
                string ps = Get("time-pos");
                if (double.TryParse(ps, out pv) && pv < 1.0) { rewindSeen = true; awaitingRestart = false; }
                else if ((DateTime.Now - restartAt).TotalSeconds > 5) { rewindSeen = true; awaitingRestart = false; }   // 兜底：别卡死
            }
            if (!Ended && !awaitingRestart && rewindSeen && Get("eof-reached") == "yes") Ended = true;
        }

        // 收尾只在本线程做：先把 ctx 置零（别的线程从此再也拿不到它），再销毁。
        // 谁也不可能在销毁之后再碰它——这一条就是以前崩溃的根。
        IntPtr dying;
        lock (ctxLock) { dying = ctx; ctx = IntPtr.Zero; }
        if (dying != IntPtr.Zero)
        {
            try { mpv_terminate_destroy(dying); } catch { }
        }
    }

    public void Dispose()
    {
        dead = true;
        Thread t = pump;
        pump = null;
        if (t != null)
        {
            // 不自己销毁，等 Pump 自己退出（它最多再等一个 wait_event 超时，0.25 秒）
            try
            {
                if (!t.Join(3000)) Log.Write("mpv Pump 线程 3 秒没退，不等它了");
            }
            catch { }
            return;
        }

        // 初始化就失败、没起过 Pump：这里自己收
        IntPtr c;
        lock (ctxLock) { c = ctx; ctx = IntPtr.Zero; }
        if (c != IntPtr.Zero)
        {
            try { mpv_terminate_destroy(c); } catch { }
        }
    }
}
