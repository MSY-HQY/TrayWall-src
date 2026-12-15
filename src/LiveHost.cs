using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

// 控制器这边：起停渲染进程、给它下命令、收它的事件。
class LiveHost : IDisposable
{
    Process p;
    Thread reader;

    public event Action<string> Ended;    // 一个视频播完了
    public event Action<string> NearEnd;  // 快播完了，已经开始淡出，让控制器把下一个送来
    public event Action<string> Failed;   // 渲染进程报错
    public event Action<string> BadFile;  // 渲染进程明确点名：是这个文件播不了

    public bool Running { get { return p != null && !p.HasExited; } }
    public int Pid { get { return p != null ? p.Id : 0; } }

    public static string PlayerPath
    {
        get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TrayWall.Player.exe"); }
    }

    public bool Start()
    {
        if (Running) return true;
        if (!File.Exists(PlayerPath)) { Log.Write("渲染进程不在: " + PlayerPath); return false; }

        var psi = new ProcessStartInfo(PlayerPath);
        psi.UseShellExecute = false;
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = true;
        psi.CreateNoWindow = true;
        psi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;

        try { p = Process.Start(psi); }
        catch (Exception e) { Log.Write("起渲染进程失败: " + e.Message); p = null; return false; }

        reader = new Thread(delegate() { ReadEvents(p); }) { IsBackground = true };
        reader.Start();
        Log.Write("渲染进程已启动 pid=" + p.Id);
        return true;
    }

    /// 读事件用的是传进来的这个进程对象，不是字段 p：
    /// 崩溃重启时旧的读线程可能还没退出，字段 p 已经换成新进程，两个线程会抢同一条流
    void ReadEvents(Process proc)
    {
        try
        {
            string line;
            while ((line = proc.StandardOutput.ReadLine()) != null)
            {
                if (line.StartsWith("ended ")) { string f = line.Substring(6); if (Ended != null) Ended(f); }
                else if (line.StartsWith("nearend ")) { string f = line.Substring(8); if (NearEnd != null) NearEnd(f); }
                else if (line.StartsWith("error ")) { string m = line.Substring(6); Log.Write("渲染进程报错: " + m); if (Failed != null) Failed(m); }
                else if (line.StartsWith("badfile ")) { string f = line.Substring(8).Trim(); Log.Write("渲染进程点名坏文件: " + f); if (BadFile != null) BadFile(f); }
                else Log.Write("渲染进程: " + line);
            }
        }
        catch { }
        Log.Write("渲染进程输出结束");
    }

    public void Send(string cmd)
    {
        try
        {
            if (!Running) return;
            p.StandardInput.WriteLine(cmd);
            p.StandardInput.Flush();
        }
        catch { }
    }

    public void Play(string path) { Send("play " + path); }
    public void Pause() { Send("pause"); }
    public void Resume() { Send("resume"); }
    public void Reattach() { Send("reattach"); }

    public void Stop()
    {
        if (p == null) return;
        try
        {
            Send("quit");
            if (!p.WaitForExit(1500)) p.Kill();
        }
        catch { }
        try { p.Dispose(); } catch { }
        p = null;
    }

    public void Dispose() { Stop(); }
}
