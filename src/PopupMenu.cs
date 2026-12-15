using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// 自绘托盘菜单：圆角 16px，底色由 Theme 提供。数据还是原来的 MenuItem 树，画法换成自己的。
class PopupMenu : Form
{
    const int BASE_RADIUS = 16;   // 逻辑像素（96 DPI 口径），实际按屏幕 DPI 放大

    static List<PopupMenu> chain = new List<PopupMenu>();

    Menu.MenuItemCollection items;
    List<MenuItem> layout = new List<MenuItem>();
    List<Rectangle> bounds = new List<Rectangle>();
    int hoverIndex = -1;
    PopupMenu child;
    Timer subTimer;
    Font font;
    float scale = 1f;

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);

    static float GetScale()
    {
        try
        {
            IntPtr hdc = GetDC(IntPtr.Zero);
            int dpi = GetDeviceCaps(hdc, 88);   // LOGPIXELSX
            ReleaseDC(IntPtr.Zero, hdc);
            if (dpi > 0) return dpi / 96f;
        }
        catch { }
        return 1f;
    }

    int S(int v) { return (int)Math.Round(v * scale); }

    public static void ShowAt(Menu.MenuItemCollection items, Point screenPos)
    {
        var m = new PopupMenu(items);
        chain.Add(m);
        m.ShowAtCore(screenPos);
    }

    public PopupMenu(Menu.MenuItemCollection menuItems)
    {
        items = menuItems;
        scale = GetScale();
        font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Theme.Bg;
        BackColor = Theme.Bg;
        // 不开双缓冲的话，鼠标一动就整窗重画，圆角区域会闪
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        subTimer = new Timer();
        subTimer.Interval = 280;
        subTimer.Tick += (s, e) => { subTimer.Stop(); OpenSub(hoverIndex); };

        LayoutItems();
        FormClosed += (s, e) => { chain.Remove(this); };
    }

    void LayoutItems()
    {
        layout.Clear();
        bounds.Clear();
        int pad = S(10), itemH = S(32), sepH = S(9), left = S(34), right = S(36), side = S(6);
        int y = pad;
        int maxW = 0;
        foreach (MenuItem it in items)
        {
            layout.Add(it);
            bool sep = (it.Text == "-");
            int h = sep ? sepH : itemH;
            if (!sep)
            {
                int w = TextRenderer.MeasureText(it.Text, font).Width;
                if (w > maxW) maxW = w;
            }
            bounds.Add(new Rectangle(side, y, 0, h));
            y += h;
        }
        int width = maxW + left + right + S(16);
        int height = y + pad;
        for (int i = 0; i < bounds.Count; i++)
            bounds[i] = new Rectangle(side, bounds[i].Top, width - side * 2, bounds[i].Height);
        Size = new Size(width, height);
    }

    void ShowAtCore(Point screenPos)
    {
        int x = screenPos.X, y = screenPos.Y;
        Rectangle wa = Screen.FromPoint(screenPos).WorkingArea;
        if (x + Width > wa.Right) x = Math.Max(wa.Left, wa.Right - Width);
        if (y + Height > wa.Bottom) y = Math.Max(wa.Top, wa.Bottom - Height);
        Location = new Point(x, y);
        Show();
        Activate();
    }

    static GraphicsPath RoundedRect(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        int d = rad * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            using (var p = RoundedRect(new Rectangle(0, 0, Width, Height), S(BASE_RADIUS)))
                Region = new Region(p);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 背景整块都在 OnPaint 里画，这里不要擦——擦了就是闪一下
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), S(BASE_RADIUS)))
        using (var bg = new SolidBrush(Theme.Bg))
        using (var pen = new Pen(Theme.Line))
        {
            g.FillPath(bg, path);
            g.DrawPath(pen, path);
        }

        for (int i = 0; i < layout.Count; i++)
        {
            MenuItem it = layout[i];
            Rectangle r = bounds[i];
            if (it.Text == "-")
            {
                using (var p = new Pen(Theme.Line))
                    g.DrawLine(p, r.Left + S(10), r.Top + r.Height / 2, r.Right - S(10), r.Top + r.Height / 2);
                continue;
            }

            if (i == hoverIndex && it.Enabled)
            {
                using (var hb = new SolidBrush(Theme.Hover))
                using (var hp = RoundedRect(r, S(8)))
                    g.FillPath(hb, hp);
            }

            Color c = it.Enabled ? Theme.Text : Theme.Dim;
            TextRenderer.DrawText(g, it.Text, font,
                new Rectangle(r.Left + S(30), r.Top, r.Width - S(60), r.Height), c,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            if (it.Checked)
                TextRenderer.DrawText(g, it.RadioCheck ? "●" : "✓", font,
                    new Rectangle(r.Left + S(8), r.Top, S(24), r.Height), c, TextFormatFlags.VerticalCenter);

            if (it.MenuItems.Count > 0)
                TextRenderer.DrawText(g, "›", font,
                    new Rectangle(r.Right - S(26), r.Top, S(20), r.Height), c, TextFormatFlags.VerticalCenter);
        }
    }

    int HitTest(Point p, out bool isSeparator)
    {
        isSeparator = false;
        for (int i = 0; i < bounds.Count; i++)
        {
            Rectangle r = bounds[i];
            if (p.Y >= r.Top && p.Y < r.Bottom)
            {
                isSeparator = (layout[i].Text == "-");
                return i;
            }
        }
        return -1;
    }

    void OpenSub(int index)
    {
        if (index < 0 || index >= layout.Count) return;
        MenuItem it = layout[index];
        if (it.MenuItems.Count == 0 || !it.Enabled) return;
        CloseChild();
        child = new PopupMenu(it.MenuItems);
        chain.Add(child);
        child.ShowAtCore(new Point(Right - S(6), Top + bounds[index].Top - S(10) + S(4)));
    }

    void CloseChild()
    {
        if (child != null) { try { child.Close(); } catch { } child = null; }
    }

    public static void CloseAll()
    {
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            try { chain[i].Close(); } catch { }
        }
        chain.Clear();
    }

    static bool AnyFocused()
    {
        IntPtr fg = GetForegroundWindow();
        foreach (var m in chain)
            if (m.IsHandleCreated && m.Handle == fg) return true;
        return false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool sep;
        int idx = HitTest(e.Location, out sep);
        if (sep) return;                 // 压到分隔线上：保持原高亮，别来回重画
        if (idx == hoverIndex) return;
        hoverIndex = idx;
        Invalidate();
        subTimer.Stop();
        CloseChild();
        if (idx >= 0 && layout[idx].MenuItems.Count > 0) subTimer.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hoverIndex = -1;
        subTimer.Stop();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        bool sep;
        int idx = HitTest(e.Location, out sep);
        if (idx < 0 || sep) return;
        MenuItem it = layout[idx];
        if (!it.Enabled) return;
        if (it.MenuItems.Count > 0) { subTimer.Stop(); OpenSub(idx); return; }
        CloseAll();
        it.PerformClick();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        // 子菜单刚弹出时父窗口会失活，延后一点再判断焦点还在不在我们这条链上
        var t = new Timer();
        t.Interval = 150;
        t.Tick += (s, ev) =>
        {
            t.Stop();
            if (!IsDisposed && !AnyFocused()) CloseAll();
        };
        t.Start();
    }
}
