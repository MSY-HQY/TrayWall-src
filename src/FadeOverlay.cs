using System;
using System.Drawing;
using System.Windows.Forms;

// 换图过渡：把新壁纸画在一块叠层上，叠层挂在图标层下面，透明度从 0 拉到 1，
// 拉满之后才真正把系统壁纸换掉——所以看不出跳变，桌面图标全程在上面不动。
class FadeOverlay : Form
{
    readonly Action onDone;
    readonly Timer ramp;
    int step;
    bool cancelled;
    const int Steps = 40;          // 40 步 × 25ms = 1 秒

    public FadeOverlay(string imagePath, Rectangle bounds, Action done)
    {
        onDone = done;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        BackColor = Color.Black;
        Opacity = 0;
        BackgroundImage = RenderWallpaper(imagePath, bounds.Size);
        BackgroundImageLayout = ImageLayout.None;   // 已经按系统壁纸样式画好了

        ramp = new Timer();
        ramp.Interval = 25;
        ramp.Tick += OnRamp;
    }

    // 不抢焦点：它是壁纸，不是窗口
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!DesktopLayer.Attach(Handle, Bounds))
        {
            // 拿不到桌面层就退化成直接换，不卡在这儿
            if (!cancelled) onDone();
            Close();
            return;
        }
        ramp.Start();
    }

    /// 淡入还没播完就又换图：停表关窗，并且不再回调 onDone——
    /// 不然叠层结束时会拿旧图把刚换上的新图盖回去
    public void Cancel()
    {
        cancelled = true;
        ramp.Stop();
        Close();
    }

    void OnRamp(object s, EventArgs e)
    {
        if (cancelled) return;
        step++;
        Opacity = Math.Min(1.0, step / (double)Steps);
        if (step < Steps) return;

        ramp.Stop();
        onDone();   // 叠层已经 100% 是新图了，这时候换系统壁纸看不出跳变
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ramp.Dispose();
            if (BackgroundImage != null) BackgroundImage.Dispose();
        }
        base.Dispose(disposing);
    }

    // ===== 按系统当前的壁纸样式把图画成屏幕大小 =====

    enum Fit { Fill, Fit, Stretch, Center, Tile }

    static Fit CurrentFit()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
            {
                if (k == null) return Fit.Fill;
                string style = k.GetValue("WallpaperStyle") as string ?? "10";
                string tile = k.GetValue("TileWallpaper") as string ?? "0";
                if (style == "10") return Fit.Fill;
                if (style == "6") return Fit.Fit;
                if (style == "2") return Fit.Stretch;
                if (tile == "1") return Fit.Tile;
                return Fit.Center;
            }
        }
        catch { return Fit.Fill; }
    }

    public static Bitmap RenderWallpaper(string path, Size size)
    {
        var bmp = new Bitmap(size.Width, size.Height);
        try
        {
            using (var g = Graphics.FromImage(bmp))
            using (var img = Image.FromFile(path))
            {
                g.Clear(Color.Black);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                Fit fit = CurrentFit();
                int iw = img.Width, ih = img.Height;

                if (fit == Fit.Tile)
                {
                    for (int y = 0; y < size.Height; y += ih)
                        for (int x = 0; x < size.Width; x += iw)
                            g.DrawImage(img, x, y, iw, ih);
                    return bmp;
                }

                double scale;
                if (fit == Fit.Fill) scale = Math.Max((double)size.Width / iw, (double)size.Height / ih);
                else if (fit == Fit.Fit) scale = Math.Min((double)size.Width / iw, (double)size.Height / ih);
                else if (fit == Fit.Stretch) scale = 0;   // 拉伸单独画
                else scale = 1.0;                          // 居中不缩放

                if (fit == Fit.Stretch)
                {
                    g.DrawImage(img, new Rectangle(0, 0, size.Width, size.Height));
                    return bmp;
                }

                int dw = (int)Math.Round(iw * scale), dh = (int)Math.Round(ih * scale);
                g.DrawImage(img, (size.Width - dw) / 2, (size.Height - dh) / 2, dw, dh);
            }
        }
        catch { /* 画不出来就是黑底，调用方会在换壁纸后关掉 */ }
        return bmp;
    }
}
