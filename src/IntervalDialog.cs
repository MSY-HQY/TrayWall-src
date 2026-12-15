using System;
using System.Drawing;
using System.Windows.Forms;

// 自定义换图间隔：格式不对就地提示，不再弹 MessageBox。
class IntervalDialog : Form
{
    TextBox box;
    Label err;

    /// 确定时才赋值；格式不对时对话框不关
    public string CanonicalValue { get; private set; }

    public IntervalDialog(string current)
    {
        Text = Strings.T("dlg.interval.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = ColorTranslator.FromHtml("#FAFAF7");
        Icon = AppIcon.LoadWindow();   // 标题栏左上角也用 TrayWall 的图标
        AutoSize = true;                 // 尺寸跟着内容走（以前写死像素，200% 缩放下字被挤掉半截）
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(18);

        var panel = new TableLayoutPanel();
        panel.ColumnCount = 1;
        panel.AutoSize = true;
        panel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        panel.Dock = DockStyle.Fill;

        var tip = new Label();
        tip.Text = Strings.T("dlg.interval.tip");
        tip.AutoSize = true;
        tip.Margin = new Padding(0, 0, 0, 10);

        box = new TextBox();
        box.Text = current;
        box.Dock = DockStyle.Fill;
        box.Margin = new Padding(0, 0, 0, 6);
        box.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular, GraphicsUnit.Point);
        box.ForeColor = SystemColors.WindowText;
        // 聚焦时全选，方便直接替换；失焦如果为空且非首次聚焦，恢复默认提示
        bool _focused = false;
        box.GotFocus += (s, e) =>
        {
            if (!_focused) { box.SelectAll(); _focused = true; }
        };
        box.LostFocus += (s, e) =>
        {
            if (string.IsNullOrWhiteSpace(box.Text)) { box.Text = current; box.ForeColor = SystemColors.GrayText; _focused = false; }
            else { _focused = false; }
        };
        // 初始状态：如果是默认值，显示淡灰色
        if (string.IsNullOrEmpty(current) || current == "5m") { box.ForeColor = SystemColors.GrayText; _focused = false; }
        box.TextChanged += (s, e) => { if (err != null) err.Visible = false; if (box.ForeColor == SystemColors.GrayText) box.ForeColor = SystemColors.WindowText; };

        err = new Label();
        err.Text = Strings.T("dlg.interval.err");
        err.AutoSize = true;
        err.ForeColor = Color.FromArgb(255, 192, 57, 43);
        err.Margin = new Padding(0, 0, 0, 10);
        err.Visible = false;

        var buttons = new FlowLayoutPanel();
        buttons.FlowDirection = FlowDirection.RightToLeft;   // 先加的在右边 → 取消在右、确定在左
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
        ok.Margin = new Padding(8, 0, 0, 0);
        ok.Click += (s, e) =>
        {
            string canon = Wallpaper.ParseInterval(box.Text);
            if (canon == null) { err.Visible = true; return; }   // 不关对话框
            CanonicalValue = canon;
            DialogResult = DialogResult.OK;
        };

        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        panel.Controls.Add(tip, 0, 0);
        panel.Controls.Add(box, 0, 1);
        panel.Controls.Add(err, 0, 2);
        panel.Controls.Add(buttons, 0, 3);
        Controls.Add(panel);

        AcceptButton = ok;
        CancelButton = cancel;
    }
}
