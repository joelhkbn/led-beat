using LedBeat.Ui;

namespace LedBeat;

public sealed class PromptForm : Form
{
    private static readonly Color BgDark = Color.FromArgb(18, 20, 24);
    private static readonly Color PanelDark = Color.FromArgb(26, 30, 38);
    private static readonly Color TextMain = Color.FromArgb(236, 239, 244);

    private readonly TextBox _txt;
    public string Value => _txt.Text.Trim();

    private PromptForm(string title, string prompt, string initial)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(340, 118);
        BackColor = BgDark;
        ForeColor = TextMain;
        Font = Theme.MakeText(9.5f);

        var lbl = new Label
        {
            Text = prompt,
            Location = new Point(16, 14),
            Size = new Size(308, 20),
            ForeColor = TextMain
        };
        Controls.Add(lbl);

        _txt = new TextBox
        {
            Text = initial ?? "",
            Location = new Point(16, 40),
            Size = new Size(308, 26),
            BackColor = PanelDark,
            ForeColor = TextMain,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.MakeText(9.5f)
        };
        Controls.Add(_txt);

        var ok = new Button
        {
            Text = "Simpan",
            DialogResult = DialogResult.OK,
            Location = new Point(164, 78),
            Size = new Size(76, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = PanelDark,
            ForeColor = TextMain,
            Font = Theme.MakeSemibold(9f),
            UseVisualStyleBackColor = false
        };
        Controls.Add(ok);

        var cancel = new Button
        {
            Text = "Batal",
            DialogResult = DialogResult.Cancel,
            Location = new Point(248, 78),
            Size = new Size(76, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = PanelDark,
            ForeColor = TextMain,
            Font = Theme.MakeSemibold(9f),
            UseVisualStyleBackColor = false
        };
        Controls.Add(cancel);

        AcceptButton = ok;
        CancelButton = cancel;
        _txt.SelectAll();
        WindowChrome.ApplyDarkTitleBar(this);
    }

    public static string ShowDialog(IWin32Window owner, string title, string prompt, string initial)
    {
        using var form = new PromptForm(title, prompt, initial);
        if (DialogHelper.ShowDialog(form, owner) != DialogResult.OK) return null;
        return string.IsNullOrWhiteSpace(form.Value) ? null : form.Value;
    }
}
