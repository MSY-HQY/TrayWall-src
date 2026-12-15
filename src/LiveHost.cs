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

        reader = new Thread(ReadEvents) { IsBackground = true };
        reader.Start();
        Log.Write("渲染进程已启动 pid=" + p.Id);
        return true;
    }

    void ReadEvents()
    {
        try
        {
            string line;
            while ((line = p.StandardOutput.ReadLine()) != null)
            {
                if (line.StartsWith("ended ")) { string f = line.Substring(6); if (Ended != null) Ended(f); }
                else if (line.StartsWith("nearend ")) { string f = line.Substring(8); if (NearEnd != null) NearEnd(f); }
                else if (line.StartsWith("error ")) { string m = line.Substring(6); Log.Write("渲染进程报错: " + m); if (Failed != null) Failed(m); }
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
