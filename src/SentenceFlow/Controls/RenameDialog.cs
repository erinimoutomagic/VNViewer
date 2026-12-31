using System.Drawing.Drawing2D;

namespace SentenceFlow.Controls;

/// <summary>
/// A small borderless modal that asks for a new name for a saved text. It follows the active
/// theme, starts with the current name selected, and closes on Enter (rename) or Esc (cancel).
/// </summary>
internal sealed class RenameDialog : Form
{
    private const float DialogWidthDip = 456f;
    private const float DialogHeightDip = 218f;

    private readonly TextBox _textBox;
    private readonly PillButton _cancelButton;
    private readonly PillButton _acceptButton;

    private Font? _inputFont;
    private Font? _cancelFont;
    private Font? _acceptFont;
    private float _scale = 1f;

    public RenameDialog(string currentTitle)
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        Text = "Rename text";
        AccessibleName = "Rename text";
        AccessibleRole = AccessibleRole.Dialog;

        _textBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            MaxLength = Library.RenameLimit,
            BackColor = Theme.CardSurface,
            ForeColor = Theme.TextPrimary,
            Text = currentTitle,
            AccessibleName = "New name",
            TabIndex = 0
        };

        _cancelButton = new PillButton("Cancel", ButtonKind.Quiet) { TabIndex = 1 };
        _acceptButton = new PillButton("Rename", ButtonKind.Primary) { TabIndex = 2 };

        _cancelButton.Click += (_, _) => Cancel();
        _acceptButton.Click += (_, _) => Accept();
        _textBox.TextChanged += (_, _) => UpdateAcceptState();
        _textBox.GotFocus += (_, _) => Invalidate();
        _textBox.LostFocus += (_, _) => Invalidate();

        Controls.Add(_textBox);
        Controls.Add(_cancelButton);
        Controls.Add(_acceptButton);

        UpdateAcceptState();
    }

    /// <summary>The cleaned name the user accepted; only meaningful when the dialog returned OK.</summary>
    public string TitleText { get; private set; } = string.Empty;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        float s = (Owner?.DeviceDpi ?? DeviceDpi) / 96f;
        _scale = s;
        int width = (int)Math.Round(DialogWidthDip * s);
        int height = (int)Math.Round(DialogHeightDip * s);
        ClientSize = new Size(width, height);

        using (var shape = Theme.RoundedRect(new RectangleF(0, 0, width, height), 18f * s))
        {
            Region? old = Region;
            Region = new Region(shape);
            old?.Dispose();
        }

        _inputFont = Theme.Ui(16f * s);
        _cancelFont = Theme.UiSemibold(13f * s);
        _acceptFont = Theme.UiSemibold(13f * s);
        _textBox.BackColor = CardFill;
        _textBox.ForeColor = Theme.TextPrimary;
        _textBox.Font = _inputFont;
        _cancelButton.Font = _cancelFont;
        _acceptButton.Font = _acceptFont;

        RectangleF card = InputCardRect(s);
        int boxH = _textBox.PreferredHeight;
        _textBox.Bounds = new Rectangle(
            (int)Math.Round(card.X + 14f * s),
            (int)Math.Round(card.Y + (card.Height - boxH) / 2f),
            (int)Math.Round(card.Width - 28f * s),
            boxH);

        int buttonH = (int)Math.Round(40f * s);
        int acceptW = PillButton.MeasureWidth(_acceptButton.Text, _acceptFont, 20f * s);
        int cancelW = PillButton.MeasureWidth(_cancelButton.Text, _cancelFont, 18f * s);
        int buttonY = height - (int)Math.Round(26f * s) - buttonH;
        int acceptX = width - (int)Math.Round(32f * s) - acceptW;
        int cancelX = acceptX - (int)Math.Round(10f * s) - cancelW;
        _acceptButton.Bounds = new Rectangle(acceptX, buttonY, acceptW, buttonH);
        _cancelButton.Bounds = new Rectangle(cancelX, buttonY, cancelW, buttonH);

        if (Owner != null)
        {
            Location = new Point(
                Owner.Left + (Owner.Width - width) / 2,
                Owner.Top + (Owner.Height - height) / 2);
        }
        else
        {
            Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, width, height);
            Location = new Point(work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2);
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _textBox.Focus();
        _textBox.SelectAll();
    }

    private float UiScale => _scale;

    private static Color CardFill => Theme.Current == ThemeMode.Light ? Color.White : Theme.CardSurface;

    private RectangleF InputCardRect(float s) => new(
        32f * s,
        82f * s,
        ClientSize.Width - 64f * s,
        44f * s);

    private void UpdateAcceptState()
    {
        bool hasName = Library.CleanTitle(_textBox.Text).Length > 0;
        if (_acceptButton.Enabled != hasName)
        {
            _acceptButton.Enabled = hasName;
        }
    }

    private void Accept()
    {
        string title = Library.CleanTitle(_textBox.Text);
        if (title.Length == 0)
        {
            _textBox.Focus();
            return;
        }

        TitleText = title;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void Cancel()
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Cancel();
            return true;
        }
        if (keyData == Keys.Enter)
        {
            Accept();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Theme.Prepare(g);
        g.Clear(Theme.Bg);

        float s = UiScale;
        using (var border = new Pen(Theme.Border, Math.Max(1f, 1.2f * s)))
        using (var outline = Theme.RoundedRect(new RectangleF(0.75f * s, 0.75f * s,
                   Math.Max(0f, Width - 1.5f * s), Math.Max(0f, Height - 1.5f * s)), 17.5f * s))
        {
            g.DrawPath(border, outline);
        }

        using (var overlineFont = Theme.UiSemibold(10.5f * s))
        {
            Theme.DrawSpaced(g, "RENAME TEXT", overlineFont, Theme.Accent, 32f * s, 26f * s, 1.8f * s);
        }

        using (var labelFont = Theme.UiSemibold(12.5f * s))
        {
            Theme.DrawString(g, "New name", labelFont, Theme.TextMuted,
                new RectangleF(33f * s, 58f * s, 300f * s, 22f * s),
                new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center });
        }

        RectangleF card = InputCardRect(s);
        Theme.FillRounded(g, card, 11f * s, CardFill);
        Theme.DrawRounded(g, RectangleF.Inflate(card, -0.75f * s, -0.75f * s), 10.5f * s,
            _textBox.Focused ? Theme.BorderStrong : Theme.Border, Math.Max(1f, 1.2f * s));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inputFont?.Dispose();
            _cancelFont?.Dispose();
            _acceptFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
