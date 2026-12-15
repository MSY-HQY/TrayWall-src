using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static class Hsv
{
    public static Color ToColor(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = v - c;
        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        return Color.FromArgb(
            (int)Math.Round((r + m) * 255),
            (int)Math.Round((g + m) * 255),
            (int)Math.Round((b + m) * 255));
    }

    public static void FromColor(Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        v = max;
        s = max == 0 ? 0 : d / max;
        if (d == 0) h = 0;
        else if (max == r) h = 60 * (((g - b) / d) % 6);
        else if (max == g) h = 60 * (((b - r) / d) + 2);
        else h = 60 * (((r - g) / d) + 4);
        if (h < 0) h += 360;
    }
}

class CheckerPanel : Control
{
    public Color Overlay = Color.Transparent;

    public CheckerPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    public static void DrawChecker(Graphics g, Rectangle r)
    {
        using (var light = new SolidBrush(Color.FromArgb(255, 205, 205, 205)))
        using (var dark = new SolidBrush(Color.FromArgb(255, 255, 255, 255)))
        {
            g.FillRectangle(light, r);
            const int cell = 8;
            for (int y = r.Top; y < r.Bottom; y += cell)
                for (int x = r.Left; x < r.Right; x += cell)
                    if (((x - r.Left) / cell + (y - r.Top) / cell) % 2 == 1)
                        g.FillRectangle(dark, new Rectangle(x, y, cell, cell));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        DrawChecker(e.Graphics, ClientRectangle);
        using (var b = new SolidBrush(Overlay)) e.Graphics.FillRectangle(b, ClientRectangle);
        using (var p = new Pen(Color.FromArgb(255, 90, 90, 90))) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

class HueSquare : Control
{
    public double Hue, Sat;   // 0..360 / 0..1（上=饱和，下=白）
    Bitmap cache;
    public event EventHandler Changed;

    public HueSquare()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Cross;
    }

    void EnsureCache()
    {
        int w = Math.Max(2, Width), h = Math.Max(2, Height);
        if (cache != null && cache.Width == w && cache.Height == h) return;
        if (cache != null) cache.Dispose();
        cache = new Bitmap(w, h);
        for (int y = 0; y < h; y++)
        {
            double s = 1.0 - (double)y / (h - 1);
            for (int x = 0; x < w; x++)
                cache.SetPixel(x, y, Hsv.ToColor(360.0 * x / (w - 1), s, 1.0));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureCache();
        e.Graphics.DrawImage(cache, 0, 0);
        int mx = (int)(Hue / 360.0 * (Width - 1));
        int my = (int)((1.0 - Sat) * (Height - 1));
        using (var p = new Pen(Color.Black, 2)) e.Graphics.DrawEllipse(p, mx - 7, my - 7, 14, 14);
        using (var p = new Pen(Color.White, 1)) e.Graphics.DrawEllipse(p, mx - 6, my - 6, 12, 12);
    }

    void SetFromPoint(int x, int y)
    {
        Hue = Math.Max(0, Math.Min(360, 360.0 * x / Math.Max(1, Width - 1)));
        Sat = 1.0 - Math.Max(0, Math.Min(1, (double)y / Math.Max(1, Height - 1)));
        Invalidate();
        if (Changed != null) Changed(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); SetFromPoint(e.X, e.Y); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) SetFromPoint(e.X, e.Y); }
}

class VerticalBar : Control
{
    public double Value = 1.0;      // 上=1
    public Color TopColor = Color.White;
    public Color BottomColor = Color.Black;
    public bool Checker = false;     // 透明度条：底下垫棋盘格
    public event EventHandler Changed;

    public VerticalBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.SizeNS;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var r = ClientRectangle;
        if (Checker) CheckerPanel.DrawChecker(e.Graphics, r);
        using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, TopColor, BottomColor, System.Drawing.Drawing2D.LinearGradientMode.Vertical))
            e.Graphics.FillRectangle(br, r);
        int y = (int)((1.0 - Value) * (Height - 1));
        using (var p = new Pen(Color.Black, 2)) e.Graphics.DrawEllipse(p, 2, y - 7, Width - 5, 14);
        using (var p = new Pen(Color.White, 1)) e.Graphics.DrawEllipse(p, 3, y - 6, Width - 7, 12);
    }

    void SetFromPoint(int y)
    {
        Value = 1.0 - Math.Max(0, Math.Min(1, (double)y / Math.Max(1, Height - 1)));
        Invalidate();
        if (Changed != null) Changed(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); SetFromPoint(e.Y); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) SetFromPoint(e.Y); }
}

class ColorPickDialog : Form
{
    HueSquare square;
    VerticalBar valueBar, alphaBar;
    CheckerPanel preview;
    TextBox hex;
    uint result;
    uint original;
    Action<uint> live;
    bool accepted = false;
    bool updating = false;
    static List<uint> recent = new List<uint>();

    public static bool Pick(uint current, string title, Action<uint> liveCallback, out uint picked)
    {
        var d = new ColorPickDialog(current, title, liveCallback);
        d.ShowDialog();
        picked = d.accepted ? d.result : current;
        return d.accepted;
    }

    public ColorPickDialog(uint current, string title, Action<uint> liveCallback)
    {
        original = current;
        result = current;
        live = liveCallback;

        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(392, 460);
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Bg;
        Icon = AppIcon.LoadWindow();   // 任务栏上那个按钮得是 TrayWall 的图标，不是系统默认的蓝窗口

        valueBar = new VerticalBar();
        valueBar.SetBounds(16, 16, 24, 220);

        square = new HueSquare();
        square.SetBounds(48, 16, 288, 220);

        alphaBar = new VerticalBar();
        alphaBar.Checker = true;
        alphaBar.SetBounds(344, 16, 24, 220);

        preview = new CheckerPanel();
        preview.SetBounds(16, 248, 352, 36);

        var hexLabel = new Label();
        hexLabel.Text = "0xAARRGGBB";
        hexLabel.SetBounds(16, 296, 132, 20);      // 110 放不下 11 个字符，会被截成「0xAARRGG」

        hex = new TextBox();
        hex.SetBounds(154, 292, 150, 24);
        hex.BorderStyle = BorderStyle.FixedSingle;
        hex.KeyDown += OnHexKey;

        var recentLabel = new Label();
        recentLabel.Text = Strings.T("dlg.color.recent");
        recentLabel.SetBounds(16, 330, 200, 20);
        BuildRecentRow();

        var ok = new Button();
        ok.Text = Strings.T("dlg.ok");
        ok.DialogResult = DialogResult.OK;
        ok.SetBounds(176, 416, 90, 30);
        ok.Click += (s, e) => { accepted = true; Remember(result); };

        var cancel = new Button();
        cancel.Text = Strings.T("dlg.cancel");
        cancel.DialogResult = DialogResult.Cancel;
        cancel.SetBounds(276, 416, 90, 30);

        Controls.Add(valueBar);
        Controls.Add(square);
        Controls.Add(alphaBar);
        Controls.Add(preview);
        Controls.Add(hexLabel);
        Controls.Add(hex);
        Controls.Add(recentLabel);
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        square.Changed += (s, e) => Refresh(true);
        valueBar.Changed += (s, e) => Refresh(true);
        alphaBar.Changed += (s, e) => Refresh(true);

        FormClosing += (s, e) =>
        {
            if (!accepted && live != null) live(original);   // 取消：把任务栏恢复原色
        };

        LoadFromArgb(current);
        Refresh(false);
    }

    static void Remember(uint argb)
    {
        recent.Remove(argb);
        recent.Insert(0, argb);
        while (recent.Count > 8) recent.RemoveAt(recent.Count - 1);
    }

    void BuildRecentRow()
    {
        uint[] seed = { 0x00000000, 0x80202020, 0xFF202020, 0xFFFFFFFF, 0xFF000000, 0x66FFFFFF, 0xFF0078D4, 0x33FFFFFF };
        for (int i = 0; i < 8; i++)
        {
            uint argb = i < recent.Count ? recent[i] : seed[i];
            var sw = new CheckerPanel();
            sw.SetBounds(16 + i * 44, 352, 40, 26);
            sw.Overlay = Color.FromArgb((int)((argb >> 24) & 0xFF), (int)((argb >> 16) & 0xFF), (int)((argb >> 8) & 0xFF), (int)(argb & 0xFF));
            sw.Tag = argb;
            sw.Cursor = Cursors.Hand;
            sw.Click += (s, e) =>
            {
                var ctl = s as CheckerPanel;
                if (ctl == null) return;
                LoadFromArgb((uint)ctl.Tag);
                Refresh(true);
            };
            Controls.Add(sw);
        }
    }

    void LoadFromArgb(uint argb)
    {
        double h, s, v;
        Hsv.FromColor(Color.FromArgb((int)((argb >> 16) & 0xFF), (int)((argb >> 8) & 0xFF), (int)(argb & 0xFF)), out h, out s, out v);
        square.Hue = h;
        square.Sat = s;
        valueBar.Value = v;
        alphaBar.Value = ((argb >> 24) & 0xFF) / 255.0;
    }

    void Refresh(bool push)
    {
        if (updating) return;
        updating = true;
        Color c = Hsv.ToColor(square.Hue, square.Sat, valueBar.Value);
        int a = (int)Math.Round(alphaBar.Value * 255);
        result = ((uint)a << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | (uint)c.B;

        valueBar.TopColor = Hsv.ToColor(square.Hue, square.Sat, 1.0);
        valueBar.BottomColor = Color.Black;
        alphaBar.TopColor = Color.FromArgb(255, c.R, c.G, c.B);
        alphaBar.BottomColor = Color.FromArgb(0, c.R, c.G, c.B);
        preview.Overlay = Color.FromArgb(a, c.R, c.G, c.B);
        hex.Text = "0x" + result.ToString("X8");

        square.Invalidate();
        valueBar.Invalidate();
        alphaBar.Invalidate();
        preview.Invalidate();

        if (push && live != null) live(result);
        updating = false;
    }

    void OnHexKey(object s, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter) return;
        e.SuppressKeyPress = true;
        string t = hex.Text.Trim().Replace("0x", "").Replace("0X", "").Replace("#", "");
        uint v;
        if (uint.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out v))
        {
            LoadFromArgb(v);
            Refresh(true);
        }
        else
        {
            hex.Text = "0x" + result.ToString("X8");
        }
    }
}
