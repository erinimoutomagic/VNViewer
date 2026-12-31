namespace SentenceFlow.Controls;

/// <summary>
/// The visual-novel style stage. Each new sentence joins the current paragraph as continuous prose.
/// Paragraphs keep accumulating on the page until it is about two thirds full; the next press then
/// clears the page and starts a fresh one. Nothing fades or slides: every sentence appears instantly,
/// and earlier lines never move.
/// </summary>
internal sealed partial class ReaderView : Control
{
    private enum Mode
    {
        Sentence,
        Completed
    }

    public const float MinFontDip = 26f;
    public const float MaxFontDip = 68f;
    public const float FontStepDip = 3f;
    private const float TopInsetDip = 88f;
    private const float BottomInsetDip = 74f;
    private const float ReaderColumnDip = 980f;

    private readonly ToolTip _tips = new() { InitialDelay = 450, ReshowDelay = 100, AutoPopDelay = 4000 };

    private readonly PillButton _sizeDown;
    private readonly PillButton _sizeUp;
    private readonly PillButton _editButton;
    private readonly PillButton _againButton;
    private readonly PillButton _completedEditButton;

    private ReadingDocument _doc = ReadingDocument.Empty;
    private Mode _mode = Mode.Sentence;
    private int _paragraphIndex;
    private int _sentenceIndex;
    private int _pageStart; // first paragraph of the page currently on screen
    private readonly List<int> _previousPages = new(); // page starts we advanced past, newest last
    private float _fontSizeDip = 40f;
    private bool _isFullscreen;

    private float _colX;
    private float _colW;
    private float _centerY;
    private float _topRowY;

    private Font? _sizeDownFont;
    private Font? _sizeUpFont;
    private Font? _editFont;
    private Font? _againFont;
    private Font? _completedEditFont;

    public ReaderView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        TabStop = false;
        AccessibleRole = AccessibleRole.Document;
        AccessibleName = "Sentence reader";

        _sizeDown = new PillButton("A-", ButtonKind.Quiet) { TabIndex = 0 };
        _sizeUp = new PillButton("A+", ButtonKind.Quiet) { TabIndex = 1 };
        _editButton = new PillButton("Edit text", ButtonKind.Quiet) { TabIndex = 2 };
        _againButton = new PillButton("Read again", ButtonKind.Primary) { TabIndex = 3 };
        _completedEditButton = new PillButton("Edit text", ButtonKind.Secondary) { TabIndex = 4 };

        _sizeDown.Click += (_, _) =>
        {
            FontSizeDip -= FontStepDip;
            FocusReader();
        };
        _sizeUp.Click += (_, _) =>
        {
            FontSizeDip += FontStepDip;
            FocusReader();
        };
        _editButton.Click += (_, _) => EditRequested?.Invoke(this, EventArgs.Empty);
        _againButton.Click += (_, _) =>
        {
            Restart();
            FocusReader();
        };
        _completedEditButton.Click += (_, _) => EditRequested?.Invoke(this, EventArgs.Empty);

        Controls.Add(_sizeDown);
        Controls.Add(_sizeUp);
        Controls.Add(_editButton);
        Controls.Add(_againButton);
        Controls.Add(_completedEditButton);

        _tips.SetToolTip(_sizeDown, "Smaller sentence text  (−)");
        _tips.SetToolTip(_sizeUp, "Larger sentence text  (+)");
        _tips.SetToolTip(_editButton, "Back to the editor");
        _tips.SetToolTip(_againButton, "Start this document again from the first sentence");
        _tips.SetToolTip(_completedEditButton, "Back to the editor");

        LayoutChildren();
        SyncVisualState();
    }

    public event EventHandler? EditRequested;
    public event EventHandler? FontSizeChanged;

    /// <summary>Raised whenever the resting place in the document changes, so it can be saved.</summary>
    public event Action<ReadingPosition>? PositionChanged;

    public float FontSizeDip
    {
        get => _fontSizeDip;
        set
        {
            float next = Math.Clamp(MathF.Round(value), MinFontDip, MaxFontDip);
            if (Math.Abs(next - _fontSizeDip) < 0.01f)
            {
                return;
            }

            _fontSizeDip = next;
            FontSizeChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }

    public bool IsFullscreen
    {
        get => _isFullscreen;
        set
        {
            if (_isFullscreen != value)
            {
                _isFullscreen = value;
                SyncVisualState();
                Invalidate();
            }
        }
    }

    /// <summary>
    /// Opens a document. A saved place is restored as-is: the paragraph is shown with exactly the
    /// sentences that had been revealed. A finished text starts over from its first sentence.
    /// </summary>
    public void StartDocument(ReadingDocument document, ReadingPosition resume = default)
    {
        _doc = document;
        _mode = Mode.Sentence;
        _paragraphIndex = 0;
        _sentenceIndex = 0;
        _pageStart = 0;
        _previousPages.Clear();

        if (!document.IsEmpty && resume.HasProgress && !resume.Completed)
        {
            if (resume.SentencesDone > 0)
            {
                // The total sentences read is independent of how paragraphs are laid out, so it
                // still finds the right sentence if a long paragraph has since been flowed into
                // several page-sized paragraphs.
                (_paragraphIndex, _sentenceIndex) = document.LocateSentence(resume.SentencesDone - 1);
            }
            else
            {
                _paragraphIndex = Math.Clamp(resume.ParagraphIndex, 0, document.Paragraphs.Count - 1);
                _sentenceIndex = Math.Clamp(resume.SentenceIndex, 0,
                    document.Paragraphs[_paragraphIndex].Sentences.Count - 1);
            }

            // Reopen the same page that was on screen when the place was saved, so the paragraphs
            // sharing it stay visible. If the window or type size changed so it no longer fits,
            // fall back to the latest paragraphs that do.
            _pageStart = _paragraphIndex;
            if ((resume.PageStart >= 0 || _paragraphIndex > 0) && IsHandleCreated && Width > 0 && Height > 0)
            {
                using Graphics g = CreateGraphics();
                float s = DeviceDpi / 96f;
                bool savedPageFits = resume.PageStart >= 0 && resume.PageStart <= _paragraphIndex &&
                    PageHeightAt(g, resume.PageStart, _paragraphIndex, _fontSizeDip * s, TextWidthPx(s)) <=
                    AvailableHeightPx(s) + 0.01f;
                if (savedPageFits)
                {
                    _pageStart = resume.PageStart;
                }
                else if (_paragraphIndex > 0)
                {
                    _pageStart = FindPageStartBackwards(g, _paragraphIndex, s);
                }
            }
        }

        AfterChange();
    }

    private ReadingPosition CurrentPosition()
    {
        if (_doc.IsEmpty)
        {
            return ReadingPosition.Start;
        }

        if (_mode == Mode.Completed)
        {
            int lastParagraph = _doc.Paragraphs.Count - 1;
            return new ReadingPosition(lastParagraph, _doc.Paragraphs[lastParagraph].Sentences.Count - 1,
                _doc.TotalSentences, true);
        }

        return new ReadingPosition(_paragraphIndex, _sentenceIndex, CompletedSentenceCount(), false, _pageStart);
    }

    /// <summary>Number of sentences revealed so far, including the current one (or every sentence at the end).</summary>
    private int CompletedSentenceCount()
    {
        if (_doc.IsEmpty)
        {
            return 0;
        }

        if (_mode == Mode.Completed)
        {
            return _doc.TotalSentences;
        }

        return _doc.SentencesBeforeParagraph(_paragraphIndex) +
               Math.Min(_sentenceIndex + 1, _doc.Paragraphs[_paragraphIndex].Sentences.Count);
    }

    private void RaisePositionChanged()
    {
        PositionChanged?.Invoke(CurrentPosition());
    }

    public void FocusReader()
    {
        if (CanFocus && !Focused)
        {
            Focus();
        }
    }

    /// <summary>Re-reads the active palette after the user switches between the White and Grey themes.</summary>
    public void ApplyTheme()
    {
        BackColor = Theme.Bg;
        Invalidate();
    }

    public void Restart()
    {
        if (_doc.IsEmpty)
        {
            return;
        }

        _mode = Mode.Sentence;
        _paragraphIndex = 0;
        _sentenceIndex = 0;
        _pageStart = 0;
        _previousPages.Clear();
        AfterChange();
    }

    public void Advance()
    {
        if (_doc.IsEmpty || _mode == Mode.Completed)
        {
            return;
        }

        Paragraph paragraph = _doc.Paragraphs[_paragraphIndex];
        if (_sentenceIndex + 1 < paragraph.Sentences.Count)
        {
            // Sentences accumulate: the earlier ones stay exactly where they are and the new one appears whole.
            _sentenceIndex++;
        }
        else if (_paragraphIndex + 1 < _doc.Paragraphs.Count)
        {
            int next = _paragraphIndex + 1;
            if (!CanAppendToPage(next))
            {
                // The page has filled up: clear it and open the next paragraph on a fresh page.
                _previousPages.Add(_pageStart);
                _pageStart = next;
            }
            _paragraphIndex = next;
            _sentenceIndex = 0;
        }
        else
        {
            _mode = Mode.Completed;
        }

        AfterChange();
    }

    public void Previous()
    {
        if (_doc.IsEmpty)
        {
            return;
        }

        if (_mode == Mode.Completed)
        {
            _mode = Mode.Sentence;
            _paragraphIndex = _doc.Paragraphs.Count - 1;
            _sentenceIndex = _doc.Paragraphs[_paragraphIndex].Sentences.Count - 1;
        }
        else if (_sentenceIndex > 0)
        {
            _sentenceIndex--;
        }
        else if (_paragraphIndex > 0)
        {
            int previous = _paragraphIndex - 1;
            if (previous < _pageStart)
            {
                // Step back onto the page that came before this one.
                _pageStart = TakePreviousPageStart(previous);
            }
            _paragraphIndex = previous;
            _sentenceIndex = _doc.Paragraphs[previous].Sentences.Count - 1;
        }
        else
        {
            return;
        }

        AfterChange();
    }

    private void AfterChange()
    {
        SyncVisualState();
        UpdateAccessibleDescription();
        Invalidate();
        RaisePositionChanged();
    }

    private bool FocusedOnChildButton()
    {
        foreach (Control child in Controls)
        {
            if (child.Focused)
            {
                return true;
            }
        }
        return false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Let a keyboard-focused button receive Space/Enter itself.
        if (FocusedOnChildButton() && keyData is Keys.Space or Keys.Enter)
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Space:
            case Keys.Enter:
            case Keys.Right:
            case Keys.Down:
            case Keys.PageDown:
                Advance();
                return true;
            case Keys.Left:
            case Keys.Back:
            case Keys.Up:
            case Keys.PageUp:
                Previous();
                return true;
            case Keys.Add:
            case Keys.Oemplus:
                FontSizeDip += FontStepDip;
                return true;
            case Keys.Subtract:
            case Keys.OemMinus:
                FontSizeDip -= FontStepDip;
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            FocusReader();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left)
        {
            Advance();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta > 0)
        {
            Previous();
        }
        else if (e.Delta < 0)
        {
            Advance();
        }
    }

    private void SyncVisualState()
    {
        bool completed = _mode == Mode.Completed;

        // Full screen is for reading only: the font size / edit buttons and the hint row disappear.
        bool showPageChrome = !completed && !_isFullscreen;

        _sizeDown.Visible = showPageChrome;
        _sizeUp.Visible = showPageChrome;
        _editButton.Visible = showPageChrome;
        _againButton.Visible = completed;
        _completedEditButton.Visible = completed;

        Cursor = completed ? Cursors.Default : Cursors.Hand;
    }

    private void UpdateAccessibleDescription()
    {
        if (_doc.IsEmpty)
        {
            AccessibleDescription = "No document loaded.";
            return;
        }

        AccessibleDescription = _mode == Mode.Sentence
            ? $"Paragraph {_paragraphIndex + 1} of {_doc.Paragraphs.Count}, " +
              $"sentence {_sentenceIndex + 1} of {_doc.Paragraphs[_paragraphIndex].Sentences.Count}: " +
              _doc.Paragraphs[_paragraphIndex].Sentences[_sentenceIndex]
            : $"End of document. {_doc.Paragraphs.Count} paragraphs and {_doc.TotalSentences} sentences.";
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        LayoutChildren();
        Invalidate();
    }

    private void LayoutChildren()
    {
        if (_sizeDown == null)
        {
            return;
        }

        float s = DeviceDpi / 96f;
        float width = Width;
        float height = Height;

        float margin = Math.Max(56f * s, Math.Min(84f * s, width * 0.06f));
        _colW = Math.Max(180f * s, Math.Min(width - margin * 2f, ReaderColumnDip * s));
        _colX = (width - _colW) / 2f;
        _centerY = (TopInsetDip * s + height - BottomInsetDip * s) / 2f;
        _topRowY = 24f * s;

        float chipH = 34f * s;
        ReplaceFont(_sizeDown, ref _sizeDownFont, Theme.Ui(13f * s));
        ReplaceFont(_sizeUp, ref _sizeUpFont, Theme.Ui(13f * s));
        ReplaceFont(_editButton, ref _editFont, Theme.Ui(12.5f * s));
        ReplaceFont(_againButton, ref _againFont, Theme.UiSemibold(14.5f * s));
        ReplaceFont(_completedEditButton, ref _completedEditFont, Theme.UiSemibold(14.5f * s));

        int chipSmallW = (int)Math.Round(40f * s);
        int editW = PillButton.MeasureWidth(_editButton.Text, _editButton.Font, 16f * s);
        float gap = 7f * s;
        float groupW = chipSmallW * 2 + editW + gap * 2 + 4f * s;
        float groupX = _colX + _colW - groupW;
        int chipY = (int)Math.Round(_topRowY);
        int chipHInt = (int)Math.Round(chipH);

        _sizeDown.Bounds = new Rectangle((int)Math.Round(groupX), chipY, chipSmallW, chipHInt);
        _sizeUp.Bounds = new Rectangle((int)Math.Round(groupX + chipSmallW + gap), chipY, chipSmallW, chipHInt);
        _editButton.Bounds = new Rectangle((int)Math.Round(groupX + (chipSmallW + gap) * 2f + 4f * s), chipY, editW, chipHInt);

        float buttonH = 46f * s;
        int againW = PillButton.MeasureWidth(_againButton.Text, _againButton.Font, 24f * s);
        int edit2W = PillButton.MeasureWidth(_completedEditButton.Text, _completedEditButton.Font, 24f * s);
        float buttonGap = 12f * s;
        float buttonsW = againW + edit2W + buttonGap;
        float buttonsX = (width - buttonsW) / 2f;
        float buttonsY = _centerY + 62f * s;
        _againButton.Bounds = new Rectangle((int)Math.Round(buttonsX), (int)Math.Round(buttonsY), againW, (int)Math.Round(buttonH));
        _completedEditButton.Bounds = new Rectangle((int)Math.Round(buttonsX + againW + buttonGap), (int)Math.Round(buttonsY), edit2W, (int)Math.Round(buttonH));
    }

    private static void ReplaceFont(Control control, ref Font? slot, Font next)
    {
        slot = next;
        control.Font = next;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tips.Dispose();
            _sizeDownFont?.Dispose();
            _sizeUpFont?.Dispose();
            _editFont?.Dispose();
            _againFont?.Dispose();
            _completedEditFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
