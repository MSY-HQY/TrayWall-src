using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// 程序图标：托盘、对话框的任务栏按钮都用同一个 icon.ico。
// 对话框不设的话，任务栏上会顶一个系统默认的蓝色窗口图标，看着像别的程序。
static class AppIcon
{
    static MemoryStream keepTray;
    static MemoryStream keepWindow;

    static Icon Load(ref MemoryStream keep, Size size)
    {
        try
        {
            string ico = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            if (File.Exists(ico))
            {
                keep = new MemoryStream(File.ReadAllBytes(ico));   // 这条流得留着，不然图标句柄会失效
                return new Icon(keep, size);
            }
        }
        catch { }
        return SystemIcons.Application;
    }

    /// 托盘图标：小尺寸
    public static Icon LoadTray() { return Load(ref keepTray, SystemInformation.SmallIconSize); }

    /// 对话框图标：按系统默认尺寸给，任务栏自己挑最合适的那一帧
    public static Icon LoadWindow() { return Load(ref keepWindow, SystemInformation.IconSize); }
}
