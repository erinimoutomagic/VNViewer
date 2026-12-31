using System.Drawing.Drawing2D;

namespace SentenceFlow.Controls;

/// <summary>
/// The saved-texts screen: a list of extracts and books kept on this PC. Each row shows the title,
/// how far the reading place has come and a slim progress line. Clicking a row continues reading
/// from that place; the Rename and Remove pills sit at the right of each row.
/// </summary>
internal sealed class LibraryView : Control
{
    private enum RowAction
    {
        None,
        Rename,
        Remove
    }

    private const float RowHeightDip = 76f;
    private const float RowGapDip = 10f;
    private const float ActionHeightDip = 30f;
    private const float RenameWidthDip = 78f;
    private const float RemoveWidthDip = 74f;
    private const float ActionGapDip = 8f;
    private const float RowInsetDip = 16f;

    private readonly PillButton _backButton;
    private IReadOnlyList<LibraryEntry> _entries = Array.Empty<LibraryEntry>();

    private float _scroll;
    private int _hoverRow = -1;
    private RowAction _hoverAction = RowAction.None;
    private int _pressedRow = -1;
    private RowAction _pressedAction = RowAction.None;

    private float _colX;
    private float _colW;
    private float _headerTop;
    private float _headlineTop;
    private float _subtitleTop;
    private float _listTop;
    private float _listBottom;
    private float _footerY;

    private Font? _backFont;

    public LibraryView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        TabStop = false;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Saved texts";

        _backButton = new PillButton("Go to editor", ButtonKind.Quiet);
        _backButton.Click += (_, _) => BackRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_backButton);

        LayoutChildren();
    }

    public event EventHandler? BackRequested;
    public event Action<LibraryEntry>? OpenRequested;
    public event Action<LibraryEntry>? RenameRequested;
    public event Action<LibraryEntry>? RemoveRequested;

    public void SetEntries(IReadOnlyList<LibraryEntry> entries)
    {
        _entries = entries;
        ResetPointer();
        _scroll = Math.Clamp(_scroll, 0f, MaxScroll(DpiScale));
        Invalidate();
    }

    public void ResetScroll()
    {
        _scroll = 0f;
        ResetPointer();
        Invalidate();
    }

    private void ResetPointer()
    {
        _hoverRow = -1;
        _hoverAction = RowAction.None;
        _pressedRow = -1;
        _pressedAction = RowAction.None;
        Cursor = Cursors.Default;
    }

    public void ApplyTheme()
    {
        BackColor = Theme.Bg;
        Invalidate(true);
    }

    public void FocusLibrary()
    {
        if (CanFocus && !Focused)
        {
            Focus();
        }
    }

    private float DpiScale => DeviceDpi / 96f;

    private static float RowStep(float s) => (RowHeightDip + RowGapDip) * s;

    private float ContentHeight(float s) =>
        _entries.Count == 0 ? 0f : _entries.Count * RowHeightDip * s + (_entries.Count - 1) * RowGapDip * s;

    private float MaxScroll(float s)
    {
        float listHeight = Math.Max(0f, _listBottom - _listTop);
        return Math.Max(0f, ContentHeight(s) - listHeight);
    }

    private RectangleF RowRect(int index, float s) => new(
        _colX,
        _listTop + index * RowStep(s) - _scroll,
        _colW,
        RowHeightDip * s);

    private static RectangleF RemoveRect(RectangleF row, float s)
    {
        float w = RemoveWidthDip * s;
        float h = ActionHeightDip * s;
        return new RectangleF(row.Right - RowInsetDip * s - w, row.Y + (row.Height - h) / 2f, w, h);
    }

    private static RectangleF RenameRect(RectangleF row, float s)
    {
        RectangleF remove = RemoveRect(row, s);
        float w = RenameWidthDip * s;
        return new RectangleF(remove.X - (ActionGapDip + RenameWidthDip) * s, remove.Y, w, remove.Height);
    }

    private int RowAt(Point p, out RowAction action)
    {
        action = RowAction.None;
        float s = DpiScale;
        if (p.Y < _listTop || p.Y > _listBottom || _entries.Count == 0)
        {
            return -1;
        }

        for (int i = 0; i < _entries.Count; i++)
        {
            RectangleF row = RowRect(i, s);
            if (row.Contains(p.X, p.Y))
            {
                if (RemoveRect(row, s).Contains(p.X, p.Y))
                {
                    action = RowAction.Remove;
                }
                else if (RenameRect(row, s).Contains(p.X, p.Y))
                {
                    action = RowAction.Rename;
                }
                return i;
            }
        }
        return -1;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
        _scroll = Math.Clamp(_scroll, 0f, MaxScroll(DpiScale));
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        LayoutChildren();
        _scroll = Math.Clamp(_scroll, 0f, MaxScroll(DpiScale));
        Invalidate();
    }

    private void LayoutChildren()
    {
        if (_backButton == null)
        {
            return;
        }

        float s = DpiScale;
        float margin = Math.Max(28f * s, Math.Min(76f * s, Width * 0.055f));
        _colW = Math.Max(200f * s, Math.Min(Width - margin * 2f, 1080f * s));
        _colX = (Width - _colW) / 2f;

        _headerTop = 28f * s;
        _headlineTop = _headerTop + 22f * s;
        _subtitleTop = _headlineTop + 50f * s;
        _listTop = _headerTop + 124f * s;

        float footerHeight = 20f * s;
        float footerMargin = 14f * s;
        _footerY = Height - footerMargin - footerHeight;
        _listBottom = _footerY - 12f * s;

        ReplaceFont(_backButton, ref _backFont, Theme.UiSemibold(13.5f * s));
        int backW = PillButton.MeasureWidth(_backButton.Text, _backButton.Font, 18f * s);
        int backH = (int)Math.Round(34f * s);
        _backButton.Bounds = new Rectangle(
            (int)Math.Round(_colX + _colW) - backW,
            (int)Math.Round(_headerTop - 7f * s),
            backW,
            backH);
    }

    private static void ReplaceFont(Control control, ref Font? slot, Font next)
    {
        slot = next;
        control.Font = next;
    }

    // ---------- Mouse ----------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int row = RowAt(e.Location, out RowAction action);
        if (row != _hoverRow || action != _hoverAction)
        {
            _hoverRow = row;
            _hoverAction = action;
            Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverRow != -1 || _hoverAction != RowAction.None)
        {
            _hoverRow = -1;
            _hoverAction = RowAction.None;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        Focus();
        int row = RowAt(e.Location, out RowAction action);
        _pressedRow = row;
        _pressedAction = row >= 0 ? action : RowAction.None;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        int pressed = _pressedRow;
        RowAction pressedAction = _pressedAction;
        _pressedRow = -1;
        _pressedAction = RowAction.None;
        Invalidate();

        if (pressed < 0 || pressed >= _entries.Count)
        {
            return;
        }

        int row = RowAt(e.Location, out RowAction action);
        if (row != pressed || action != pressedAction)
        {
            return;
        }

        LibraryEntry entry = _entries[pressed];
        switch (pressedAction)
        {
            case RowAction.Remove:
                RemoveRequested?.Invoke(entry);
                break;
            case RowAction.Rename:
                RenameRequested?.Invoke(entry);
                break;
            default:
                OpenRequested?.Invoke(entry);
                break;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        float s = DpiScale;
        float max = MaxScroll(s);
        if (max <= 0f)
        {
            return;
        }

        float next = Math.Clamp(_scroll - Math.Sign(e.Delta) * RowStep(s) * 2f, 0f, max);
        if (Math.Abs(next - _scroll) > 0.01f)
        {
            _scroll = next;
            int row = RowAt(PointToClient(MousePosition), out RowAction action);
            _hoverRow = row;
            _hoverAction = row >= 0 ? action : RowAction.None;
            Invalidate();
        }
    }

    // ---------- Painting ----------

    private static string MetaFor(LibraryEntry entry)
    {
        string paragraphs = $"{entry.Paragraphs:N0} {(entry.Paragraphs == 1 ? "paragraph" : "paragraphs")}";
        string sentences = $"{entry.Sentences:N0} {(entry.Sentences == 1 ? "sentence" : "sentences")}";

        if (entry.Completed)
        {
            return $"Finished  \u00b7  {paragraphs}  \u00b7  {sentences}";
        }
        if (!entry.Position.HasProgress)
        {
            return $"Not started  \u00b7  {paragraphs}  \u00b7  {sentences}";
        }

        int done = Math.Clamp(entry.SentencesDone, 0, Math.Max(0, entry.Sentences));
        return $"Paragraph {entry.ParagraphIndex + 1} of {entry.Paragraphs}  \u00b7  " +
               $"{done:N0} of {sentences} read";
    }

    private static float ProgressFor(LibraryEntry entry)
    {
        if (entry.Completed)
        {
            return 1f;
        }
        if (entry.Sentences <= 0)
        {
            return 0f;
        }
        return Math.Clamp(entry.SentencesDone / (float)entry.Sentences, 0f, 1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        Graphics g = e.Graphics;
        Theme.Prepare(g);
        float s = DpiScale;
        Theme.PaintBackdrop(g, Width, Height, s, reading: false);

        // Header block mirrors the editor so switching between the two screens feels like one place.
        using (var overlineFont = Theme.UiSemibold(11f * s))
        {
            Theme.DrawSpaced(g, "LIBRARY", overlineFont, Theme.Accent, _colX, _headerTop, 2.1f * s);
        }

        using (var headlineFont = Theme.Serif(38f * s))
        {
            Theme.DrawString(g, "Pick up where you left off.", headlineFont, Theme.TextPrimary,
                new RectangleF(_colX - 2f * s, _headlineTop, _colW + 4f * s, 56f * s), NoWrapNear());
        }

        using (var subtitleFont = Theme.Ui(15.5f * s))
        {
            Theme.DrawString(g, "Your texts and books are saved on this PC, with the last sentence you read.",
                subtitleFont, Theme.TextSecondary,
                new RectangleF(_colX, _subtitleTop, _colW - 130f * s, 26f * s), NoWrapNoTrim());
        }

        if (_entries.Count == 0)
        {
            PaintEmpty(g, s);
        }
        else
        {
            PaintRows(g, s);
            PaintScrollbar(g, s);
        }

        PaintFooter(g, s);
    }

    private void PaintEmpty(Graphics g, float s)
    {
        float cx = Width / 2f;
        float cy = (_listTop + _listBottom) / 2f;

        using (var overlineFont = Theme.UiSemibold(11f * s))
        {
            DrawSpacedCentered(g, "NOTHING SAVED YET", overlineFont, Theme.Accent, cx, cy - 54f * s, 2.2f * s);
        }

        using (var headlineFont = Theme.Serif(31f * s))
        {
            DrawCentered(g, "Your library is ready when you are.", headlineFont, Theme.TextPrimary,
                cx, cy - 8f * s, 52f * s, _colW);
        }

        using (var hintFont = Theme.Ui(14.5f * s))
        {
            DrawCentered(g, "Paste or open a text, then press Start reading. It will be kept here with your place.",
                hintFont, Theme.TextMuted, cx, cy + 40f * s, 28f * s, _colW);
        }
    }

    private void PaintRows(Graphics g, float s)
    {
        bool mono = Theme.Current == ThemeMode.Light;
        float listHeight = Math.Max(0f, _listBottom - _listTop);
        Theme.FillRounded(g, new RectangleF(_colX, _listTop, _colW, listHeight),
            14f * s, mono ? Color.White : Theme.Alpha(Theme.TextMuted, 0.045f));
        if (mono)
        {
            // White mode has no grey wash, so the list well is drawn as a plain black outline.
            Theme.DrawRounded(g, new RectangleF(_colX + 0.75f * s, _listTop + 0.75f * s,
                Math.Max(0f, _colW - 1.5f * s), Math.Max(0f, listHeight - 1.5f * s)),
                13.5f * s, Theme.Border, Math.Max(1f, 1.25f * s));
        }

        GraphicsState state = g.Save();
        g.SetClip(new RectangleF(0f, _listTop - 2f * s, Width, Math.Max(0f, _listBottom - _listTop) + 4f * s));

        using var noWrap = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter
        };

        float padX = 22f * s;
        float textRightReserve = (RowInsetDip + RemoveWidthDip + ActionGapDip + RenameWidthDip) * s + 14f * s;

        for (int i = 0; i < _entries.Count; i++)
        {
            LibraryEntry entry = _entries[i];
            RectangleF row = RowRect(i, s);
            if (row.Bottom < _listTop - 4f * s || row.Y > _listBottom + 4f * s)
            {
                continue;
            }

            bool hot = i == _hoverRow;
            RowAction hotAction = hot ? _hoverAction : RowAction.None;
            bool rowPressed = i == _pressedRow && _pressedAction == RowAction.None;
            bool rowHot = hot && hotAction == RowAction.None;

            Color fill = rowPressed ? Theme.SurfacePressed : rowHot ? Theme.SurfaceHover : Theme.CardSurface;
            Color border = rowHot || rowPressed ? Theme.BorderStrong : Theme.Border;
            Theme.FillRounded(g, row, 14f * s, fill);
            float borderW = mono && (hot || rowPressed) ? 2.2f * s : 1.25f * s;
            Theme.DrawRounded(g, RectangleF.Inflate(row, -0.75f * s, -0.75f * s), 13.5f * s, border,
                Math.Max(1f, borderW));

            // Title and the line describing the saved place.
            float textLeft = row.X + padX;
            float textWidth = Math.Max(40f * s, row.Width - padX - textRightReserve);
            using (var titleFont = Theme.UiSemibold(15.5f * s))
            {
                Theme.DrawString(g, entry.Title, titleFont, Theme.TextPrimary,
                    new RectangleF(textLeft, row.Y + 11f * s, textWidth, 26f * s), noWrap);
            }

            using (var metaFont = Theme.Ui(12.5f * s))
            {
                Theme.DrawString(g, MetaFor(entry), metaFont, Theme.TextMuted,
                    new RectangleF(textLeft, row.Y + 36f * s, textWidth, 20f * s), noWrap);
            }

            // Slim reading-progress line along the foot of the card.
            float barH = 3.2f * s;
            float barY = row.Bottom - 12f * s;
            float barW = Math.Max(10f * s, row.Width - padX * 2f);
            var trackRect = new RectangleF(textLeft, barY, barW, barH);
            Theme.FillRounded(g, trackRect, barH / 2f, Theme.ProgressTrack);
            if (mono)
            {
                Theme.DrawRounded(g, RectangleF.Inflate(trackRect, -0.5f * s, -0.5f * s), barH / 2f,
                    Theme.Border, Math.Max(1f, 1f * s));
            }
            float fraction = ProgressFor(entry);
            if (fraction > 0.004f)
            {
                Theme.FillRounded(g, new RectangleF(textLeft, barY, Math.Max(barH, barW * fraction), barH),
                    barH / 2f, Theme.Highlight);
            }

            // Rename and Remove pills.
            PaintActionPill(g, RenameRect(row, s), "Rename", mono, s,
                hot && hotAction == RowAction.Rename,
                i == _pressedRow && _pressedAction == RowAction.Rename,
                danger: false);
            PaintActionPill(g, RemoveRect(row, s), "Remove", mono, s,
                hot && hotAction == RowAction.Remove,
                i == _pressedRow && _pressedAction == RowAction.Remove,
                danger: true);
        }

        g.Restore(state);
    }

    private static void PaintActionPill(Graphics g, RectangleF rect, string label, bool mono, float s,
        bool hot, bool pressed, bool danger)
    {
        if (mono)
        {
            if (pressed)
            {
                Theme.FillRounded(g, rect, rect.Height / 2f, Color.Black);
            }
            if (hot || pressed)
            {
                Theme.DrawRounded(g, RectangleF.Inflate(rect, -0.5f * s, -0.5f * s),
                    rect.Height / 2f, Theme.Border, Math.Max(1f, 1f * s));
            }
        }
        else if (hot || pressed)
        {
            Theme.FillRounded(g, rect, rect.Height / 2f,
                pressed ? Theme.SurfacePressed : Theme.SurfaceHover);
        }

        using var font = Theme.UiSemibold(12f * s);
        using var format = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        Color color = mono && pressed ? Color.White
            : danger && (hot || pressed) ? Theme.Danger
            : hot || pressed ? Theme.TextPrimary
            : Theme.TextMuted;
        Theme.DrawString(g, label, font, color,
            new RectangleF(rect.X, rect.Y - 0.5f * s, rect.Width, rect.Height), format);
    }

    private void PaintScrollbar(Graphics g, float s)
    {
        float listHeight = Math.Max(0f, _listBottom - _listTop);
        float content = ContentHeight(s);
        float max = Math.Max(0f, content - listHeight);
        if (max <= 0.5f || listHeight <= 0f)
        {
            return;
        }

        float w = 4f * s;
        float x = _colX + _colW + 7f * s;
        float thumbH = Math.Max(30f * s, listHeight * listHeight / content);
        float thumbY = _listTop + (listHeight - thumbH) * Math.Clamp(_scroll / max, 0f, 1f);
        Color thumbColor = Theme.Current == ThemeMode.Light
            ? Theme.Highlight
            : Theme.Alpha(Theme.TextPrimary, 0.34f);
        Theme.FillRounded(g, new RectangleF(x, thumbY, w, thumbH), w / 2f, thumbColor);
    }

    private void PaintFooter(Graphics g, float s)
    {
        using var footerFont = Theme.Ui(12.5f * s);
        Theme.DrawString(g, "Click a saved text to continue where you left off.", footerFont, Theme.TextFaint,
            new RectangleF(_colX, _footerY, _colW * 0.7f, 22f * s), NoWrapNearMid());
        Theme.DrawString(g, "Rename a text to give it your own name.", footerFont, Theme.TextFaint,
            new RectangleF(_colX, _footerY, _colW, 22f * s), NoWrapFarMid());
    }

    private static StringFormat NoWrapNear() => new(StringFormatFlags.NoWrap)
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Near,
        Trimming = StringTrimming.None
    };

    private static StringFormat NoWrapNoTrim() => new(StringFormatFlags.NoWrap)
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.None
    };

    private static StringFormat NoWrapNearMid() => new(StringFormatFlags.NoWrap)
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter
    };

    private static StringFormat NoWrapFarMid() => new(StringFormatFlags.NoWrap)
    {
        Alignment = StringAlignment.Far,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter
    };

    private static void DrawCentered(Graphics g, string text, Font font, Color color, float centerX, float centerY,
        float bandHeight, float maxWidth)
    {
        using var format = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter
        };
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush,
            new RectangleF(centerX - maxWidth / 2f, centerY - bandHeight / 2f, maxWidth, bandHeight), format);
    }

    private static void DrawSpacedCentered(Graphics g, string text, Font font, Color color, float centerX,
        float centerY, float tracking)
    {
        float width = Theme.MeasureSpaced(g, text, font, tracking);
        float x = centerX - width / 2f;
        float y = centerY - font.GetHeight(g) / 2f;
        Theme.DrawSpaced(g, text, font, color, x, y, tracking);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _backFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
