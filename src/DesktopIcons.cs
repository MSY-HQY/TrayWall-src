using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

// 桌面图标：找桌面视图、切换显示/隐藏、判断鼠标是不是落在图标上。
static class DesktopIcons
{
    public const uint WM_COMMAND = 0x0111;
    public const uint CMD_TOGGLE = 0x7402;   // 资源管理器「显示桌面图标」的切换命令

    const uint PROCESS_VM_OPERATION = 0x0008, PROCESS_VM_READ = 0x0010, PROCESS_VM_WRITE = 0x0020;
    const uint MEM_COMMIT_RESERVE = 0x1000 | 0x2000, PAGE_READWRITE = 0x04, MEM_RELEASE = 0x8000;
    const uint LVM_HITTEST = 0x1012;

    public static IntPtr FindShellView()
    {
        IntPtr progman = Native.FindWindow("Progman", null);
        IntPtr view = Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (view != IntPtr.Zero) return view;
        IntPtr w = IntPtr.Zero;
        while ((w = Native.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
        {
            view = Native.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero) return view;
        }
        return IntPtr.Zero;
    }

    /// 1 = 图标已隐藏，0 = 显示，-1 = 读不到
    public static int HiddenNow()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
            {
                if (k == null) return -1;
                object v = k.GetValue("HideIcons");
                return v == null ? 0 : Convert.ToInt32(v);
            }
        }
        catch { return -1; }
    }

    /// 发切换命令并等它生效。返回切换后的状态（1 隐藏 / 0 显示），-1 = 找不到桌面视图
    public static int Toggle()
    {
        IntPtr view = FindShellView();
        if (view == IntPtr.Zero) return -1;
        Native.SendMessage(view, WM_COMMAND, (IntPtr)CMD_TOGGLE, IntPtr.Zero);
        System.Threading.Thread.Sleep(120);
        return HiddenNow();
    }

    /// 从这一点往上找桌面图标的 ListView；没有就返回 Zero
    public static IntPtr FindListViewUnder(Native.POINT p)
    {
        IntPtr h = Native.WindowFromPoint(p);
        for (int i = 0; i < 4 && h != IntPtr.Zero; i++)
        {
            var sb = new StringBuilder(256);
            Native.GetClassName(h, sb, sb.Capacity);
            if (sb.ToString() == "SysListView32") return h;
            h = Native.GetParent(h);
        }
        return IntPtr.Zero;
    }

    /// 问桌面的 ListView「这一下命中了第几个图标」。-2 = 测不了（打不开进程），按空白处理
    public static int HitTestIconIndex(IntPtr listView, Native.POINT screenPt)
    {
        Native.POINT client = screenPt;
        Native.ScreenToClient(listView, ref client);
        uint pid;
        Native.GetWindowThreadProcessId(listView, out pid);
        IntPtr hProc = Native.OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
        if (hProc == IntPtr.Zero) return -2;

        int size = Marshal.SizeOf(typeof(Native.LVHITTESTINFO));
        IntPtr mem = Native.VirtualAllocEx(hProc, IntPtr.Zero, (uint)size, MEM_COMMIT_RESERVE, PAGE_READWRITE);
        try
        {
            if (mem == IntPtr.Zero) return -2;
            var info = new Native.LVHITTESTINFO();
            info.pt = client;
            byte[] buf = new byte[size];
            IntPtr tmp = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(info, tmp, false);
            Marshal.Copy(tmp, buf, 0, size);
            Marshal.FreeHGlobal(tmp);

            IntPtr dummy;
            Native.WriteProcessMemory(hProc, mem, buf, (uint)size, out dummy);
            Native.SendMessage(listView, LVM_HITTEST, IntPtr.Zero, mem);
            byte[] back = new byte[size];
            Native.ReadProcessMemory(hProc, mem, back, (uint)size, out dummy);
            return BitConverter.ToInt32(back, 12);   // iItem 在偏移 12（pt 8 + flags 4）
        }
        finally
        {
            if (mem != IntPtr.Zero) Native.VirtualFreeEx(hProc, mem, 0, MEM_RELEASE);
            Native.CloseHandle(hProc);
        }
    }

    public static bool OnIcon(Native.POINT p)
    {
        IntPtr listView = FindListViewUnder(p);
        if (listView == IntPtr.Zero) return false;   // 没有图标层 → 算空白
        return HitTestIconIndex(listView, p) >= 0;
    }

    public static string ClassChain(Native.POINT p)
    {
        var sbOut = new StringBuilder();
        IntPtr h = Native.WindowFromPoint(p);
        for (int i = 0; i < 5 && h != IntPtr.Zero; i++)
        {
            var sb = new StringBuilder(256);
            Native.GetClassName(h, sb, sb.Capacity);
            if (i > 0) sbOut.Append(" < ");
            sbOut.Append(sb.ToString());
            h = Native.GetParent(h);
        }
        return sbOut.ToString();
    }

    /// 一路 GetParent 到顶层，返回顶层窗口类名。
    /// 桌面 = "Progman" 或 "WorkerW"；资源管理器窗口 = "CabinetWClass"（里面也有 SHELLDLL_DefView，别被骗）
    public static string RootClass(Native.POINT p)
    {
        IntPtr h = Native.WindowFromPoint(p);
        if (h == IntPtr.Zero) return "";
        for (int i = 0; i < 10; i++)
        {
            IntPtr parent = Native.GetParent(h);
            if (parent == IntPtr.Zero) break;
            h = parent;
        }
        var sb = new StringBuilder(256);
        Native.GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    /// 这个点是不是落在桌面图标上（桌面的 ListView 铺满整屏，只能问它命中了第几个图标）
    public static bool IsDesktop(Native.POINT p)
    {
        string root = RootClass(p);
        return root == "Progman" || root == "WorkerW";
    }
}
