using LedBeat.Ui;

namespace LedBeat;

public sealed class PromptForm : Form
{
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
        BackColor = Theme.Charcoal;
        ForeColor = Theme.TextMain;
        Font = Theme.MakeText(9.5f);

        var lbl = new Label
        {
            Text = prompt,
            Location = new Point(16, 14),
            Size = new Size(308, 20),
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent
        };
        Controls.Add(lbl);

        _txt = new TextBox
        {
            Text = initial ?? "",
            Location = new Point(16, 40),
            Size = new Size(308, 26),
            BackColor = Theme.Surface,
            ForeColor = Theme.TextMain,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.MakeText(9.5f)
        };
        Controls.Add(_txt);

        var ok = new ThemedButton
        {
            Text = "Simpan",
            Style = ButtonStyle.Primary,
            Radius = 8f,
            Location = new Point(160, 78),
            Size = new Size(80, 28),
            Font = Theme.MakeSemibold(9f)
        };
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(ok);

        var cancel = new ThemedButton
        {
            Text = "Batal",
            Radius = 8f,
            Location = new Point(248, 78),
            Size = new Size(76, 28),
            Font = Theme.MakeSemibold(9f)
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(cancel);

        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                DialogResult = DialogResult.OK;
                Close();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                e.Handled = true;
            }
        };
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
