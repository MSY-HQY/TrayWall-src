using System;
using System.Drawing;
using System.Windows.Forms;

// 桌面层：把窗口挂到图标层下面那个 WorkerW 上。
// 挂上去以后，桌面图标保持不透明、点击照常穿过，窗口只在壁纸那一层。
static class DesktopLayer
{
    delegate bool EnumProc(IntPtr h, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_SHOWWINDOW = 0x0040;
    static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

    static IntPtr cached = IntPtr.Zero;

    /// 找图标层下面那个 WorkerW；拿不到返回 IntPtr.Zero（调用方要能退回「不挂」的做法）
    public static IntPtr FindWorkerW()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return IntPtr.Zero;

        // 新版 Win11：壁纸层就是 Progman 的 WorkerW 子窗口，排在 DefView（图标层）下面。
        // 这台机器实测就是这个结构，Progman 下面直接挂着 DefView 和一个可见的 WorkerW。
        IntPtr child = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        if (child != IntPtr.Zero && IsWindowVisible(child)) return child;

        // 旧结构：先让 explorer 生成 WorkerW，再找图标层后面那个顶层 WorkerW
        SendMessage(progman, 0x052C, new IntPtr(0xD), new IntPtr(0x1));

        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                found = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);   // 有图标层的那个窗口的下一个兄弟
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// 当前桌面层还活着吗（explorer 重启后旧的 WorkerW 会失效）
    public static bool Alive()
    {
        return cached != IntPtr.Zero && IsWindow(cached);
    }

    /// 把窗口挂到桌面层，铺满给定矩形。成功返回 true。
    public static bool Attach(IntPtr hwnd, Rectangle bounds)
    {
        if (cached == IntPtr.Zero || !IsWindow(cached)) cached = FindWorkerW();
        if (cached == IntPtr.Zero) return false;

        SetParent(hwnd, cached);
        SetWindowPos(hwnd, HWND_BOTTOM, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            SWP_NOACTIVATE | SWP_SHOWWINDOW);
        return true;
    }

    /// explorer 重启后重新挂一次
    public static bool Reattach(IntPtr hwnd, Rectangle bounds)
    {
        cached = IntPtr.Zero;
        return Attach(hwnd, bounds);
    }
}
