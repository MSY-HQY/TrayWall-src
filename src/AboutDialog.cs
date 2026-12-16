using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// 关于页：「关于：」单独一行，下面是灰字信息块（不是按钮），
// 再往下「使用说明」和「检查更新」各占一行，最底下是「更新」+「取消」。
// 没查到更新之前「更新」一直是灰的，查到了才变黑可点。
class AboutDialog : Form
{
    public const string Author = "MSY-HQY";
    public const string CoCreator = "HQY-MSY";
    public const string Email = "2145717500@qq.com";
    public const string Version = "V1.0.3";

    // —— 仓库已经建好，这几项填上了 ——
    public const string License = "GPL-3.0";
    public const string Homepage = "https://github.com/MSY-HQY/TrayWall";
    public const string SourceRepo = "https://github.com/MSY-HQY/TrayWall-src";

    /// 更新源：GitHub Releases 的最新发行接口。
    public static string UpdateFeed = "https://api.github.com/repos/MSY-HQY/TrayWall/releases/latest";

    string releaseUrl;      // 检查更新时拿到的发行页地址

    const int W = 400, H = 300;      // 逻辑像素（96 DPI 口径），下面按屏幕 DPI 放大
    const int PAD = 16, BTN_W = 120, BTN_H = 30, LINE_H = 18;

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int idx);

    readonly Button updateBtn;
    readonly Label status;
    readonly Action openGuide;
    readonly float scale;

    int S(int v) { return (int)Math.Round(v * scale); }

    public AboutDialog(Action openGuide)
    {
        this.openGuide = openGuide;
        scale = GetScale();

        Text = Strings.T("about");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Bg;
        ClientSize = new Size(S(W), S(H));
        try { Icon = AppIcon.LoadWindow(); } catch { }

        int pad = S(PAD), btnW = S(BTN_W), btnH = S(BTN_H);
        int rightX = S(W) - pad - btnW;

        var font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

        // 「关于：」独占一行，和下面的信息块一样用灰字
        var title = new Label();
        title.AutoSize = false;
        title.ForeColor = Theme.Dim;
        title.Font = font;
        title.Bounds = new Rectangle(pad, pad, S(W) - pad * 2, S(22));
        title.Text = Strings.T("about.title");

        // 灰字信息块：作者 / 共创 / 邮箱 / 版本 + 三个留好的空位（没填就显示「待定」）
        string tbd = Strings.T("about.tbd");
        var info = new Label();
        info.AutoSize = false;
        info.ForeColor = Theme.Dim;
        info.Font = font;
        info.Bounds = new Rectangle(pad, pad + S(26), S(W) - pad * 2, S(LINE_H * 7));
        info.Text = string.Join(Environment.NewLine, new[] {
            Strings.T("about.author", Author),
            Strings.T("about.co", CoCreator),
            Strings.T("about.mail", Email),
            Strings.T("about.version", Version),
            Strings.T("about.license", License.Length > 0 ? License : tbd),
            Strings.T("about.home", Homepage.Length > 0 ? Homepage : tbd),
            Strings.T("about.source", SourceRepo.Length > 0 ? SourceRepo : tbd),
        });

        int y = pad + S(26) + S(LINE_H * 7) + S(10);

        var guide = new Button();
        guide.Text = Strings.T("about.guide");
        guide.Font = font;
        guide.TabStop = false;                       // 不给焦点，就不会有那个蓝框
        guide.Bounds = new Rectangle(pad, y, btnW, btnH);
        guide.Click += (s, e) => { if (this.openGuide != null) this.openGuide(); };

        y += btnH + S(6);

        var check = new Button();
        check.Text = Strings.T("about.check");
        check.Font = font;
        check.TabStop = false;
        check.Bounds = new Rectangle(pad, y, btnW, btnH);
        check.Click += (s, e) => DoCheck();

        status = new Label();
        status.AutoSize = false;
        status.ForeColor = Theme.Dim;
        status.Font = font;
        status.Bounds = new Rectangle(pad + btnW + S(12), y, S(W) - pad * 2 - btnW - S(12), btnH);
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.Text = "";

        int by = S(H) - pad - btnH;

        updateBtn = new Button();
        updateBtn.Text = Strings.T("about.update");
        updateBtn.Font = font;
        updateBtn.TabStop = false;
        updateBtn.Bounds = new Rectangle(pad, by, btnW, btnH);
        updateBtn.Enabled = false;      // 没查到更新之前一直是灰的
        updateBtn.Click += (s, e) =>
        {
            string u = releaseUrl ?? "https://github.com/MSY-HQY/TrayWall/releases";
            Log.Write("点了「更新」，打开发行页: " + u);
            try { System.Diagnostics.Process.Start(u); }
            catch (Exception ex) { Log.Write("打开发行页失败: " + ex.Message); }
        };

        var cancel = new Button();
        cancel.Text = Strings.T("dlg.cancel");
        cancel.Font = font;
        cancel.TabStop = false;
        cancel.DialogResult = DialogResult.Cancel;
        cancel.Bounds = new Rectangle(rightX, by, btnW, btnH);

        Controls.Add(title);
        Controls.Add(info);
        Controls.Add(guide);
        Controls.Add(check);
        Controls.Add(status);
        Controls.Add(updateBtn);
        Controls.Add(cancel);

        CancelButton = cancel;
    }

    // 窗口出来之后谁也别拿焦点：按钮一有焦点就套一圈蓝框，看着像默认按钮
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ActiveControl = null;
    }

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

    void DoCheck()
    {
        updateBtn.Enabled = false;   // 每次重查都先退回灰色
        if (string.IsNullOrEmpty(UpdateFeed))
        {
            status.Text = Strings.T("about.nosrc");
            Log.Write("检查更新：没有配置更新源");
            return;
        }
        status.Text = Strings.T("about.checking");

        // 网络请求不堵界面：后台线程去查，回来再把结果显示出来
        var t = new System.Threading.Thread(delegate()
        {
            string tag, url, err;
            int r = FetchLatest(out tag, out url, out err);
            if (r == 2)
            {
                Log.Write("检查更新：仓库里还没有发布版本");
                SetStatus(Strings.T("about.norelease"));
                return;
            }
            if (r != 0)
            {
                Log.Write("检查更新失败: " + err);
                SetStatus(Strings.T("about.checkfail"));
                return;
            }
            Log.Write("检查更新：最新版本 " + tag + "，当前 " + Version);
            if (!IsNewer(tag, Version))
            {
                SetStatus(Strings.T("about.uptodate"));
                return;
            }
            releaseUrl = url;
            SetStatus(Strings.T("about.newver", tag));
            EnableUpdate(true);
        });
        t.IsBackground = true;
        t.Start();
    }

    void SetStatus(string s)
    {
        if (IsDisposed) return;
        try { BeginInvoke((MethodInvoker)delegate { status.Text = s; }); } catch { }
    }

    void EnableUpdate(bool on)
    {
        if (IsDisposed) return;
        try { BeginInvoke((MethodInvoker)delegate { updateBtn.Enabled = on; }); } catch { }
    }

    /// 拉最新发行版。没用到 JSON 库：返回里就取 tag_name 和 html_url 两个字段。
    /// 返回 0 = 拿到；1 = 网络或解析出错；2 = 仓库里还没有发行版（404）
    static int FetchLatest(out string tag, out string url, out string err)
    {
        tag = null; url = null; err = null;
        try
        {
            // .NET Framework 默认只肯用老 TLS，GitHub 只收 1.2 以上——不放开就会报「未能创建 SSL/TLS 安全通道」
            try
            {
                System.Net.ServicePointManager.SecurityProtocol =
                    (System.Net.SecurityProtocolType)3072 |   // Tls12
                    (System.Net.SecurityProtocolType)768 |    // Tls11
                    (System.Net.SecurityProtocolType)192;     // Tls
            }
            catch { }

            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(UpdateFeed);
            req.UserAgent = "TrayWall";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            using (var resp = (System.Net.HttpWebResponse)req.GetResponse())
            using (var sr = new System.IO.StreamReader(resp.GetResponseStream(), System.Text.Encoding.UTF8))
            {
                string json = sr.ReadToEnd();
                var mt = System.Text.RegularExpressions.Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                var mu = System.Text.RegularExpressions.Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+)\"");
                if (!mt.Success) { err = "返回里没有 tag_name"; return 1; }
                tag = mt.Groups[1].Value;
                url = mu.Success ? mu.Groups[1].Value : "https://github.com/MSY-HQY/TrayWall/releases";
                return 0;
            }
        }
        catch (System.Net.WebException we)
        {
            var resp = we.Response as System.Net.HttpWebResponse;
            if (resp != null && (int)resp.StatusCode == 404) { err = "404"; return 2; }
            err = we.Message;
            return 1;
        }
        catch (Exception e) { err = e.Message; return 1; }
    }

    /// 比完整版本号；版本号看不懂就不乱提示「有更新」。
    /// 没写的段按 0 补齐再比：1.0 和 1.0.0 是同一个版本，但 1.0.1 比 1.0 新
    static bool IsNewer(string tag, string cur)
    {
        string a = (tag ?? "").TrimStart('v', 'V');
        string b = (cur ?? "").TrimStart('v', 'V');
        // 这个类里有个叫 Version 的字符串常量，会把 System.Version 挡住，所以写全名
        System.Version va, vb;
        if (System.Version.TryParse(a, out va) && System.Version.TryParse(b, out vb))
            return Pad(va) > Pad(vb);
        return false;
    }

    static System.Version Pad(System.Version v)
    {
        return new System.Version(v.Major < 0 ? 0 : v.Major, v.Minor < 0 ? 0 : v.Minor,
                                 v.Build < 0 ? 0 : v.Build, v.Revision < 0 ? 0 : v.Revision);
    }
}
