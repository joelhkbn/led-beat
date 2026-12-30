using LedBeat.Ui;

namespace LedBeat;

public sealed class PromptForm : Form
{
    private readonly TextBox _txt;
    private readonly List<(Control Control, Rectangle Logical)> _layout = new();
    public string Value => _txt.Text.Trim();

    private PromptForm(string title, string prompt, string initial)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Charcoal;
        ForeColor = Theme.TextMain;
        Font = Theme.MakeText(9.5f);

        AddAt(new Label
        {
            Text = prompt,
            ForeColor = Theme.TextMain,
            BackColor = Color.Transparent
        }, 16, 14, 308, 20);

        _txt = new TextBox
        {
            Text = initial ?? "",
            BackColor = Theme.Surface,
            ForeColor = Theme.TextMain,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.MakeText(9.5f)
        };
        AddAt(_txt, 16, 40, 308, 26);

        var ok = new ThemedButton
        {
            Text = "Simpan",
            Style = ButtonStyle.Primary,
            Radius = 8f,
            Font = Theme.MakeSemibold(9f)
        };
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        AddAt(ok, 160, 78, 80, 28);

        var cancel = new ThemedButton
        {
            Text = "Batal",
            Radius = 8f,
            Font = Theme.MakeSemibold(9f)
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AddAt(cancel, 248, 78, 76, 28);

        ApplyDpiLayout();
        DpiChanged += (_, _) => { ApplyDpiLayout(); Invalidate(true); };
        Load += (_, _) => ApplyDpiLayout();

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

    private void AddAt(Control control, int x, int y, int w, int h)
    {
        Controls.Add(control);
        _layout.Add((control, new Rectangle(x, y, w, h)));
    }

    private void ApplyDpiLayout()
    {
        ClientSize = Theme.Sz(this, 340, 118);
        foreach (var (control, r) in _layout)
            control.Bounds = Theme.R(this, r.X, r.Y, r.Width, r.Height);
    }

    public static string ShowDialog(IWin32Window owner, string title, string prompt, string initial)
    {
        using var form = new PromptForm(title, prompt, initial);
        if (DialogHelper.ShowDialog(form, owner) != DialogResult.OK) return null;
        return string.IsNullOrWhiteSpace(form.Value) ? null : form.Value;
    }
}
