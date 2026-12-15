using System;
using System.Drawing;
using System.Windows.Forms;

// 添加壁纸资源：网址 + 名称。格式不对就地提示，不弹 MessageBox。
class SourceDialog : Form
{
    TextBox urlBox, nameBox;
    Label err;

    public string Url { get; private set; }
    public string SiteName { get; private set; }   // 不能叫 Name，那是 Form 的成员

    public SourceDialog()
    {
        Text = Strings.T("dlg.res.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = ColorTranslator.FromHtml("#FAFAF7");
        Icon = AppIcon.LoadWindow();
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(18);
        MinimumSize = new Size(420, 0);

        var panel = new TableLayoutPanel();
        panel.ColumnCount = 1;
        panel.AutoSize = true;
        panel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        panel.Dock = DockStyle.Fill;

        var urlLabel = new Label();
        urlLabel.Text = Strings.T("dlg.res.url");
        urlLabel.AutoSize = true;
        urlLabel.Margin = new Padding(0, 0, 0, 4);

        urlBox = new TextBox();
        urlBox.Dock = DockStyle.Fill;
        urlBox.Margin = new Padding(0, 0, 0, 10);
        urlBox.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);

        var nameLabel = new Label();
        nameLabel.Text = Strings.T("dlg.res.name");
        nameLabel.AutoSize = true;
        nameLabel.Margin = new Padding(0, 0, 0, 4);

        nameBox = new TextBox();
        nameBox.Dock = DockStyle.Fill;
        nameBox.Margin = new Padding(0, 0, 0, 6);
        nameBox.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);

        err = new Label();
        err.Text = Strings.T("dlg.res.err");
        err.AutoSize = true;
        err.ForeColor = Color.FromArgb(255, 192, 57, 43);
        err.Margin = new Padding(0, 0, 0, 10);
        err.Visible = false;

        var buttons = new FlowLayoutPanel();
        buttons.FlowDirection = FlowDirection.RightToLeft;
        buttons.AutoSize = true;
        buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        buttons.Dock = DockStyle.Fill;
        buttons.Margin = new Padding(0);

        var cancel = new Button();
        cancel.Text = Strings.T("dlg.cancel");
        cancel.DialogResult = DialogResult.Cancel;
        cancel.AutoSize = true;
        cancel.Margin = new Padding(8, 0, 0, 0);

        var ok = new Button();
        ok.Text = Strings.T("dlg.ok");
        ok.AutoSize = true;
        ok.Click += OnOk;

        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        panel.Controls.Add(urlLabel, 0, 0);
        panel.Controls.Add(urlBox, 0, 1);
        panel.Controls.Add(nameLabel, 0, 2);
        panel.Controls.Add(nameBox, 0, 3);
        panel.Controls.Add(err, 0, 4);
        panel.Controls.Add(buttons, 0, 5);
        Controls.Add(panel);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    void OnOk(object s, EventArgs e)
    {
        string url = urlBox.Text.Trim();
        string name = nameBox.Text.Trim();
        if (url.Length == 0 || name.Length == 0) { err.Visible = true; return; }   // 不关对话框

        // 没写协议就补 https://，省得他每次都要敲
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            url = "https://" + url;

        Url = url;
        SiteName = name;
        DialogResult = DialogResult.OK;
    }
}
