using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LedBeat.Ui;

public sealed class DarkColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Color.FromArgb(20, 21, 24);
    public override Color ImageMarginGradientBegin => Color.FromArgb(20, 21, 24);
    public override Color ImageMarginGradientMiddle => Color.FromArgb(20, 21, 24);
    public override Color ImageMarginGradientEnd => Color.FromArgb(20, 21, 24);
    public override Color MenuBorder => Color.FromArgb(90, Theme.FieldBorder);
    public override Color MenuItemBorder => Color.FromArgb(150, Theme.Gold);
    public override Color MenuItemSelected => Color.FromArgb(46, Theme.Gold);
    public override Color MenuItemSelectedGradientBegin => Color.FromArgb(46, Theme.Gold);
    public override Color MenuItemSelectedGradientEnd => Color.FromArgb(46, Theme.Gold);
    public override Color MenuItemPressedGradientBegin => Color.FromArgb(34, Theme.Gold);
    public override Color MenuItemPressedGradientEnd => Color.FromArgb(34, Theme.Gold);
}

public sealed class ThemedComboBox : Control
{
    private readonly List<object> _items = new();
    private int _selectedIndex = -1;
    private bool _hover;

    public IconType LeadingIcon { get; set; } = IconType.None;
    public event EventHandler SelectedIndexChanged;

    public ThemedComboBox()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.MakeText(10.2f);
        Size = Theme.Sz(this, 200, 36);
    }

    public int Count => _items.Count;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int idx = value;
            if (idx < -1) idx = -1;
            if (idx >= _items.Count) idx = _items.Count - 1;
            if (_selectedIndex == idx) return;
            _selectedIndex = idx;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object SelectedItem
    {
        get => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
        set
        {
            int idx = value == null ? -1 : _items.IndexOf(value);
            SelectedIndex = idx;
        }
    }

    public void ClearItems()
    {
        _items.Clear();
        _selectedIndex = -1;
        Invalidate();
    }

    public void AddItem(object item)
    {
        _items.Add(item);
        Invalidate();
    }

    public void AddItems(params object[] items)
    {
        _items.AddRange(items);
        Invalidate();
    }

    public void SelectByName(string text)
    {
        int idx = _items.FindIndex(i => string.Equals(i?.ToString(), text, StringComparison.Ordinal));
        SelectedIndex = idx;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Theme.ScaleOf(this);
        float radius = 10f * s;
        var rect = new RectangleF(0.5f * s, 0.5f * s, Width - 1.5f * s, Height - 1.5f * s);

        bool active = _hover || Focused;
        Color borderColor = !Enabled
            ? Color.FromArgb(45, Theme.FieldBorder)
            : active ? Color.FromArgb(210, Theme.Gold) : Theme.FieldBorder;

        using (var fill = new LinearGradientBrush(rect,
                   Color.FromArgb(Enabled ? 245 : 170, 25, 26, 30),
                   Color.FromArgb(Enabled ? 245 : 170, 17, 18, 21),
                   90f))
        {
            Theme.FillRound(g, rect, radius, fill);
        }
        Theme.DrawRound(g, rect, radius, borderColor, (active ? 1.4f : 1.1f) * s);

        float textX = 15f * s;
        if (LeadingIcon != IconType.None)
        {
            Theme.DrawIcon(g, LeadingIcon,
                new RectangleF(14f * s, Height / 2f - 8f * s, 16f * s, 16f * s),
                Enabled ? Color.FromArgb(215, Theme.TextMain) : Theme.TextMuted, 1.7f * s);
            textX = 40f * s;
        }

        string text = SelectedItem?.ToString() ?? "";
        using var textBrush = new SolidBrush(Enabled ? Theme.TextMain : Theme.TextMuted);
        var textRect = new RectangleF(textX, 0, Width - textX - 32f * s, Height);
        var sf = new StringFormat
        {
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        g.DrawString(text, Font, textBrush, textRect, sf);

        Theme.DrawIcon(g, IconType.ChevronDown,
            new RectangleF(Width - 26f * s, Height / 2f - 7f * s, 14f * s, 14f * s),
            Enabled ? Theme.TextDim : Theme.TextMuted, 1.8f * s);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();
        ShowDropDown();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled || _items.Count == 0) return;
        int next = _selectedIndex + (e.Delta > 0 ? -1 : 1);
        if (next < 0) next = _items.Count - 1;
        if (next >= _items.Count) next = 0;
        SelectedIndex = next;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled || _items.Count == 0) return;
        if (e.KeyCode == Keys.Down)
        {
            SelectedIndex = Math.Min(_items.Count - 1, _selectedIndex + 1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            SelectedIndex = Math.Max(0, _selectedIndex - 1);
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            ShowDropDown();
            e.Handled = true;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    private void ShowDropDown()
    {
        if (_items.Count == 0) return;
        int itemW = Math.Max(Width, Theme.Si(this, 150));
        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColorTable()) { RoundedEdges = false },
            BackColor = Theme.Surface,
            ForeColor = Theme.TextMain,
            ShowImageMargin = false,
            Padding = new Padding(Theme.Si(this, 4)),
            Font = Font,
            MinimumSize = new Size(Math.Max(Width, Theme.Si(this, 160)), 0)
        };

        for (int i = 0; i < _items.Count; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem(_items[i]?.ToString() ?? "")
            {
                AutoSize = false,
                Height = Theme.Si(this, 30),
                Width = itemW - Theme.Si(this, 10),
                ForeColor = Theme.TextMain,
                BackColor = i == _selectedIndex ? Color.FromArgb(46, Theme.Gold) : Color.Transparent,
                Font = i == _selectedIndex ? Theme.MakeSemibold(Math.Max(9f, Font.SizeInPoints)) : Theme.MakeText(Math.Max(9f, Font.SizeInPoints)),
                Padding = new Padding(Theme.Si(this, 6), 0, Theme.Si(this, 6), 0)
            };
            item.Click += (_, _) => SelectedIndex = index;
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) =>
        {
            Invalidate();
            if (IsHandleCreated && !IsDisposed)
            {
                try { BeginInvoke(new Action(() => menu.Dispose())); } catch { }
            }
        };
        menu.Show(this, new Point(0, Height + Theme.Si(this, 4)));
    }
}
