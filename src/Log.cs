using System;
using System.IO;
using System.Text;

// 日志带轮转：超过 1 MB 就把旧的挪成 log.txt.1，不会无限长大。
static class Log
{
    const long MaxBytes = 1024 * 1024;
    static string path;
    static int debugCount;
    static readonly object gate = new object();

    public static void Init(string p)
    {
        path = p;
        try { Directory.CreateDirectory(Path.GetDirectoryName(p)); } catch { }
    }

    public static void Write(string s) { Append(s); }

    // 调试行：每次启动最多 60 行，别把日志撑爆
    public static void Debug(string s)
    {
        if (debugCount++ > 60) return;
        Append("DBG " + s);
    }

    static void Append(string s)
    {
        if (path == null) return;
        lock (gate)
        {
            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > MaxBytes)
                {
                    string old = path + ".1";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(path, old);
                }
                File.AppendAllText(path,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
