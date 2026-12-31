using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SentenceFlow.Controls;

internal sealed class ReadingStartedEventArgs : EventArgs
{
    public ReadingStartedEventArgs(ReadingDocument document, string label)
    {
        Document = document;
        Label = label;
    }

    public ReadingDocument Document { get; }
    public string Label { get; }
}

/// <summary>The paste-and-start screen: a large card holding the text box, actions and live counts.</summary>
internal sealed class EditorView : Control
{
    private readonly CaretTextBox _textBox;
    private readonly Label _placeholder;
    private readonly PillButton _startButton;
    private readonly PillButton _pasteButton;
    private readonly PillButton _libraryButton;
    private readonly PillButton _openButton;
    private readonly System.Windows.Forms.Timer _countsTimer;
    private readonly System.Windows.Forms.Timer _statusTimer;

    private RectangleF _cardRect;
    private RectangleF _textRect;
    private float _colX;
    private float _colW;
    private float _headerTop;
    private float _headlineTop;
    private float _subtitleTop;
    private float _footerY;

    private string _countsText = "0 words  ·  0 sentences  ·  0 paragraphs";
    private string _documentLabel = string.Empty;
    private bool _suppressTextChanged;

    private string _statusText = string.Empty;
    private bool _statusIsError;

    private Font? _textBoxFont;
    private Font? _placeholderFont;
    private Font? _startFont;
    private Font? _pasteFont;
    private Font? _libraryFont;
    private Font? _openFont;

    public EditorView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;

        _textBox = new CaretTextBox
        {
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = false,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            MaxLength = 0,
            WordWrap = true,
            BackColor = Theme.CardSurface,
            ForeColor = Theme.TextPrimary,
            ShortcutsEnabled = true,
            HideSelection = false,
            TabIndex = 0
        };
        _textBox.TextChanged += TextBox_TextChanged;
        _textBox.GotFocus += (_, _) => Invalidate();
        _textBox.LostFocus += (_, _) => Invalidate();
        _textBox.KeyDown += TextBox_KeyDown;

        _placeholder = new Label
        {
            AutoSize = false,
            BackColor = Color.Transparent,
            ForeColor = Theme.TextMuted,
            UseMnemonic = false,
            TabStop = false,
            Cursor = Cursors.IBeam,
            Text = "Paste or type your text here…\r\n\r\n" +
                   "Leave a blank line between paragraphs. If there are no blank lines, each line becomes its own paragraph.\r\n\r\n" +
                   "Tip: you can also drop a .txt file anywhere on this card."
        };
        _placeholder.MouseDown += (_, _) => _textBox.Focus();

        _startButton = new PillButton("Start reading  →", ButtonKind.Primary) { TabIndex = 1 };
        _pasteButton = new PillButton("Paste from clipboard", ButtonKind.Secondary) { TabIndex = 2 };
        _libraryButton = new PillButton("Library", ButtonKind.Quiet) { TabIndex = 3 };
        _openButton = new PillButton("Open .txt", ButtonKind.Quiet) { TabIndex = 4 };

        _startButton.Click += (_, _) => TryStart();
        _pasteButton.Click += (_, _) => PasteFromClipboard();
        _libraryButton.Click += (_, _) => LibraryRequested?.Invoke(this, EventArgs.Empty);
        _openButton.Click += (_, _) => OpenFileDialogAndLoad();

        _countsTimer = new System.Windows.Forms.Timer { Interval = 170 };
        _countsTimer.Tick += (_, _) =>
        {
            _countsTimer.Stop();
            RefreshCounts();
        };

        _statusTimer = new System.Windows.Forms.Timer();
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            _statusText = string.Empty;
            Invalidate();
        };

        Controls.Add(_textBox);
        Controls.Add(_placeholder);
        Controls.Add(_startButton);
        Controls.Add(_pasteButton);
        Controls.Add(_libraryButton);
        Controls.Add(_openButton);
        _placeholder.BringToFront();

        WireDrop(this);
        WireDrop(_textBox);
        WireDrop(_placeholder);

        UpdateActionState();
        LayoutChildren();
        ApplyTheme();
    }

    /// <summary>Applies the active palette, including the native text box colors, and repaints.</summary>
    public void ApplyTheme()
    {
        BackColor = Theme.Bg;
        _textBox.BackColor = Theme.CardSurface;
        _textBox.ForeColor = Theme.TextPrimary;
        _placeholder.ForeColor = Theme.TextMuted;
        Invalidate(true);
    }

    public event EventHandler<ReadingStartedEventArgs>? StartRequested;
    public event EventHandler? LibraryRequested;
    public event EventHandler? StateChanged;

    /// <summary>Local library used to label the start button "Continue reading" when a place is saved.</summary>
    public Library? Library { get; set; }

    public string? LastDirectory { get; set; }

    /// <summary>Short label for the title bar: loaded document name, "Pasted text", or "Focus reader".</summary>
    public string TitleLabel
    {
        get
        {
            if (_documentLabel.Length > 0)
            {
                return _documentLabel;
            }
            return HasContent ? "Pasted text" : "Focus reader";
        }
    }

    public bool HasContent => !string.IsNullOrWhiteSpace(_textBox.Text);

    /// <summary>Label for reading: the loaded document name, or the opening words of pasted text.</summary>
    public string SuggestedTitle =>
        _documentLabel.Length > 0 ? _documentLabel : Library.DeriveTitle(_textBox.Text);

    /// <summary>Re-checks the start button after a reading place was saved, removed or resumed.</summary>
    public void RefreshLibraryState()
    {
        UpdateActionState();
        Invalidate();
    }

    /// <summary>Keeps the editor's document name in step when that text is renamed in the library.</summary>
    public void SyncLibraryTitle(string entryId, string title)
    {
        if (_textBox.TextLength == 0 ||
            !string.Equals(SentenceFlow.Library.ComputeId(_textBox.Text), entryId, StringComparison.Ordinal))
        {
            return;
        }

        string clean = SentenceFlow.Library.CleanTitle(title);
        if (clean.Length == 0 || string.Equals(_documentLabel, clean, StringComparison.Ordinal))
        {
            return;
        }

        _documentLabel = clean;
        StateChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    public new string Text
    {
        get => _textBox.Text;
        set => LoadDocument(value, string.Empty);
    }

    public string DocumentLabel => _documentLabel;

    public void FocusEditor()
    {
        if (!_textBox.Focused)
        {
            _textBox.Focus();
        }
    }

    public void StartFromKeyboard() => TryStart();

    public void LoadDocument(string? text, string label)
    {
        _countsTimer.Stop();
        _suppressTextChanged = true;
        try
        {
            _textBox.Text = NormalizeNewlines(text ?? string.Empty);
            _textBox.SelectionStart = 0;
            _textBox.SelectionLength = 0;
        }
        finally
        {
            _suppressTextChanged = false;
        }

        _documentLabel = (label ?? string.Empty).Trim();
        AfterContentChanged(immediateCounts: true);
    }

    public void LoadFile(string path)
    {
        try
        {
            string content = TextFile.Read(path);
            LoadDocument(content, Path.GetFileName(path));
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                LastDirectory = folder;
            }
            SetStatus($"Opened {Path.GetFileName(path)}  ·  {_countsText}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or ArgumentException or NotSupportedException)
        {
            SetStatus(ex.Message, isError: true, durationMs: 5500);
        }
    }

    private void TextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.A)
        {
            _textBox.SelectAll();
            e.SuppressKeyPress = true;
        }
    }

    private void TextBox_TextChanged(object? sender, EventArgs e)
    {
        if (_suppressTextChanged)
        {
            return;
        }

        // Once the reader edits a loaded document it is simply "Pasted text" again.
        _documentLabel = string.Empty;
        AfterContentChanged(immediateCounts: false);
    }

    private void AfterContentChanged(bool immediateCounts)
    {
        UpdatePlaceholder();
        UpdateActionState();

        _countsTimer.Stop();
        if (immediateCounts)
        {
            RefreshCounts();
        }
        else
        {
            _countsTimer.Start();
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private void UpdateActionState()
    {
        bool hasText = !string.IsNullOrWhiteSpace(_textBox.Text);
        ReadingPosition? saved = hasText ? Library?.SavedPosition(_textBox.Text) : null;
        string label = saved is { Completed: true } ? "Read again  \u2192"
            : saved is { HasProgress: true } ? "Continue reading  \u2192"
            : "Start reading  \u2192";
        bool relayout = false;

        if (_startButton.Enabled != hasText)
        {
            _startButton.Enabled = hasText;
        }
        if (_startButton.Text != label)
        {
            _startButton.Text = label;
            relayout = true;
        }
        if (relayout && _startButton.Parent != null)
        {
            LayoutChildren();
        }
    }

    private void UpdatePlaceholder()
    {
        // Set the desired visibility directly: reading Control.Visible is unreliable while the editor
        // is hidden (it reports false then even if the placeholder would otherwise be shown), and text
        // loaded before the form is shown would otherwise leave the placeholder covering the text box.
        bool empty = _textBox.TextLength == 0;
        _placeholder.Visible = empty;
        if (empty)
        {
            _placeholder.BringToFront();
        }
    }

    private void RefreshCounts()
    {
        ReadingDocument doc = TextSegmenter.Parse(_textBox.Text);
        int words = doc.TotalWords;
        int sentences = doc.TotalSentences;
        int paragraphs = doc.Paragraphs.Count;
        _countsText = $"{words:N0} {(words == 1 ? "word" : "words")}  ·  " +
                      $"{sentences:N0} {(sentences == 1 ? "sentence" : "sentences")}  ·  " +
                      $"{paragraphs:N0} {(paragraphs == 1 ? "paragraph" : "paragraphs")}";
        Invalidate();
    }

    private void TryStart()
    {
        ReadingDocument doc = TextSegmenter.Parse(_textBox.Text);
        if (doc.IsEmpty)
        {
            SetStatus("Add some text before starting.", isError: true);
            _textBox.Focus();
            return;
        }

        StartRequested?.Invoke(this, new ReadingStartedEventArgs(doc, SuggestedTitle));
    }

    private void PasteFromClipboard()
    {
        try
        {
            if (!Clipboard.ContainsText())
            {
                SetStatus("Your clipboard has no text to paste.", isError: true);
                return;
            }

            string clip = Clipboard.GetText();
            if (string.IsNullOrEmpty(clip))
            {
                SetStatus("Your clipboard has no text to paste.", isError: true);
                return;
            }

            _textBox.Focus();
            if (_textBox.TextLength > 0 && _textBox.SelectionLength == 0)
            {
                // The button appends when nothing is selected; Ctrl+V still inserts at the caret.
                _textBox.SelectionStart = _textBox.TextLength;
            }
            _textBox.SelectedText = NormalizeNewlines(clip);
            SetStatus($"Pasted {clip.Length:N0} characters from the clipboard.");
        }
        catch (ExternalException)
        {
            SetStatus("The clipboard is busy. Try again in a moment.", isError: true);
        }
    }

    /// <summary>
    /// Gives every line break the Windows CRLF form. The native edit control only draws a new line for
    /// CRLF, so files or clipboard text that use plain LF would otherwise run all paragraphs together.
    /// </summary>
    private static string NormalizeNewlines(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
    }

    private void OpenFileDialogAndLoad()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open a text file",
            Filter = "Text files (*.txt; *.md; *.text)|*.txt;*.md;*.text|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
            RestoreDirectory = false
        };

        if (!string.IsNullOrEmpty(LastDirectory) && Directory.Exists(LastDirectory))
        {
            dialog.InitialDirectory = LastDirectory;
        }

        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
        {
            LoadFile(dialog.FileName);
        }
    }

    private void SetStatus(string message, bool isError = false, int durationMs = 4200)
    {
        _statusText = message;
        _statusIsError = isError;
        _statusTimer.Stop();
        _statusTimer.Interval = durationMs;
        _statusTimer.Start();
        Invalidate();
    }

    // ---------- Drag and drop ----------

    private void WireDrop(Control target)
    {
        target.AllowDrop = true;
        target.DragEnter += DropTarget_DragEnter;
        target.DragDrop += DropTarget_DragDrop;
    }

    private void DropTarget_DragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            e.Effect = files is { Length: > 0 } && File.Exists(files[0])
                ? DragDropEffects.Copy
                : DragDropEffects.None;
        }
        else
        {
            e.Effect = DragDropEffects.None;
        }
    }

    private void DropTarget_DragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) != true)
        {
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            LoadFile(files[0]);
        }
    }

    // ---------- Layout and painting ----------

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
        if (_textBox == null)
        {
            return;
        }

        float s = DeviceDpi / 96f;
        float margin = Math.Max(28f * s, Math.Min(76f * s, Width * 0.055f));
        _colW = Math.Max(200f * s, Math.Min(Width - margin * 2f, 1080f * s));
        _colX = (Width - _colW) / 2f;

        _headerTop = 28f * s;
        _headlineTop = _headerTop + 22f * s;
        _subtitleTop = _headlineTop + 50f * s;
        float cardTop = _headerTop + 124f * s;

        float footerHeight = 20f * s;
        float footerMargin = 14f * s;
        _footerY = Height - footerMargin - footerHeight;
        float buttonHeight = 46f * s;
        float buttonY = _footerY - 14f * s - buttonHeight;
        float cardBottom = buttonY - 16f * s;
        float cardHeight = Math.Max(130f * s, cardBottom - cardTop);
        _cardRect = new RectangleF(_colX, cardTop, _colW, cardHeight);

        float pad = 24f * s;
        _textRect = new RectangleF(
            _cardRect.X + pad,
            _cardRect.Y + 61f * s,
            _cardRect.Width - pad * 2f,
            Math.Max(40f * s, _cardRect.Bottom - (_cardRect.Y + 61f * s) - 20f * s));

        ReplaceFont(_textBox, ref _textBoxFont, Theme.Ui(17f * s));
        // Leave a left-hand strip inside the card so the blinking typing caret has room beside the
        // placeholder; the placeholder starts at the same x as typed text.
        int caretStrip = (int)Math.Round(14f * s);
        _textBox.Bounds = new Rectangle(
            (int)Math.Round(_textRect.X) + caretStrip,
            (int)Math.Round(_textRect.Y),
            Math.Max(0, (int)Math.Round(_textRect.Width) - caretStrip),
            (int)Math.Round(_textRect.Height));
        _textBox.BackColor = Theme.CardSurface;

        ReplaceFont(_placeholder, ref _placeholderFont, Theme.Ui(16.5f * s));
        // The placeholder sits above the text box, so start it just clear of the blinking caret's
        // strip; otherwise the label would hide the caret whenever the box is empty.
        int caretPx = Math.Max(2, (int)Math.Round(2f * s));
        int placeholderInset = caretPx + 2;
        _placeholder.Bounds = new Rectangle(
            _textBox.Left + placeholderInset,
            (int)Math.Round(_textRect.Y - 1f * s),
            Math.Max(0, _textBox.Width - placeholderInset),
            _textBox.Height);

        ReplaceFont(_startButton, ref _startFont, Theme.UiSemibold(14.5f * s));
        ReplaceFont(_pasteButton, ref _pasteFont, Theme.UiSemibold(14.5f * s));
        ReplaceFont(_libraryButton, ref _libraryFont, Theme.UiSemibold(13.5f * s));
        ReplaceFont(_openButton, ref _openFont, Theme.UiSemibold(13.5f * s));

        int startW = PillButton.MeasureWidth(_startButton.Text, _startButton.Font, 23f * s);
        int pasteW = PillButton.MeasureWidth(_pasteButton.Text, _pasteButton.Font, 21f * s);
        int libraryW = PillButton.MeasureWidth(_libraryButton.Text, _libraryButton.Font, 18f * s);
        int openW = PillButton.MeasureWidth(_openButton.Text, _openButton.Font, 18f * s);

        int minGap = (int)Math.Round(10f * s);
        int available = Math.Max(0, (int)Math.Round(_colW) - startW - pasteW - libraryW - openW - minGap * 3);
        if (available < 0)
        {
            // Extremely narrow windows: shrink padding-based widths proportionally.
            float squeeze = (float)((int)Math.Round(_colW) - minGap * 3) / (startW + pasteW + libraryW + openW);
            startW = (int)(startW * squeeze);
            pasteW = (int)(pasteW * squeeze);
            libraryW = (int)(libraryW * squeeze);
            openW = (int)(openW * squeeze);
        }

        int startX = (int)Math.Round(_colX);
        int rowY = (int)Math.Round(buttonY);
        int rowH = (int)Math.Round(buttonHeight);
        int openX = (int)Math.Round(_colX + _colW) - openW;
        int libraryX = openX - (int)Math.Round(8f * s) - libraryW;
        int pasteX = startX + startW + (int)Math.Round(10f * s);

        _startButton.Bounds = new Rectangle(startX, rowY, startW, rowH);
        _pasteButton.Bounds = new Rectangle(pasteX, rowY, pasteW, rowH);
        _libraryButton.Bounds = new Rectangle(libraryX, rowY, libraryW, rowH);
        _openButton.Bounds = new Rectangle(openX, rowY, openW, rowH);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Theme.Prepare(g);
        float s = DeviceDpi / 96f;

        Theme.PaintBackdrop(g, Width, Height, s, reading: false);

        // Header block.
        using (var overlineFont = Theme.UiSemibold(11f * s))
        {
            Theme.DrawSpaced(g, "SENTENCE READER", overlineFont, Theme.Accent, _colX, _headerTop, 2.1f * s);
        }

        using (var headlineFont = Theme.Serif(38f * s))
        {
            Theme.DrawString(g, "Paste something worth reading.", headlineFont, Theme.TextPrimary,
                new RectangleF(_colX - 2f * s, _headlineTop, _colW + 4f * s, 56f * s), NoWrapNear());
        }

        using (var subtitleFont = Theme.Ui(15.5f * s))
        {
            Theme.DrawString(g, "One new sentence per click. Paragraphs gather on the page until it is about two thirds full.",
                subtitleFont, Theme.TextSecondary,
                new RectangleF(_colX, _subtitleTop, _colW, 26f * s), NoWrapEllipsis());
        }

        // Card and its focus halo.
        bool focused = _textBox.Focused;
        if (focused)
        {
            var halo = RectangleF.Inflate(_cardRect, 3f * s, 3f * s);
            Theme.DrawRounded(g, halo, 19f * s, Theme.FocusHalo, 3f * s);
        }

        Theme.FillRounded(g, _cardRect, 16f * s, Theme.CardSurface);
        Theme.DrawRounded(g, RectangleF.Inflate(_cardRect, -0.75f * s, -0.75f * s), 16f * s,
            focused ? Theme.FocusBorder : Theme.Border, 1.25f * s);

        float pad = 24f * s;
        using (var labelFont = Theme.UiSemibold(13f * s))
        {
            Theme.DrawString(g, "Your text", labelFont, Theme.TextSecondary,
                new RectangleF(_cardRect.X + pad, _cardRect.Y + 15f * s, 220f * s, 26f * s),
                NoWrapNear(StringAlignment.Center));
        }

        using (var countFont = Theme.Ui(12.5f * s))
        {
            Theme.DrawString(g, _countsText, countFont, Theme.TextMuted,
                new RectangleF(_cardRect.X + pad, _cardRect.Y + 15f * s, _cardRect.Width - pad * 2f, 26f * s),
                NoWrapFar(StringAlignment.Center));
        }

        using (var dividerPen = new Pen(Theme.Border, Math.Max(1f, 1f * s)))
        {
            float dividerY = _cardRect.Y + 49f * s;
            g.DrawLine(dividerPen, _cardRect.X + pad, dividerY, _cardRect.Right - pad, dividerY);
        }

        // Footer hints / status.
        using (var footerFont = Theme.Ui(12.5f * s))
        {
            Theme.DrawString(g, "Tip: separate paragraphs with a blank line.", footerFont, Theme.TextFaint,
                new RectangleF(_colX, _footerY, _colW * 0.6f, 22f * s),
                NoWrapNear(StringAlignment.Center));

            if (_statusText.Length > 0)
            {
                Color statusColor = _statusIsError ? Theme.Danger : Theme.StatusOk;
                Theme.DrawString(g, _statusText, footerFont, statusColor,
                    new RectangleF(_colX + _colW * 0.35f, _footerY, _colW * 0.65f, 22f * s),
                    NoWrapFar(StringAlignment.Center));
            }
            else
            {
                Theme.DrawString(g, "Ctrl + Enter  ·  Start reading", footerFont, Theme.TextFaint,
                    new RectangleF(_colX, _footerY, _colW, 22f * s),
                    NoWrapFar(StringAlignment.Center));
            }
        }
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
            _countsTimer.Dispose();
            _statusTimer.Dispose();
            _textBoxFont?.Dispose();
            _placeholderFont?.Dispose();
            _startFont?.Dispose();
            _pasteFont?.Dispose();
            _libraryFont?.Dispose();
            _openFont?.Dispose();
        }
        base.Dispose(disposing);
    }

    private static StringFormat NoWrapNear()
    {
        return new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Near,
            Trimming = StringTrimming.None
        };
    }

    private static StringFormat NoWrapEllipsis()
    {
        return new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter
        };
    }

    private static StringFormat NoWrapNear(StringAlignment lineAlignment)
    {
        return new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = lineAlignment,
            Trimming = StringTrimming.None
        };
    }

    private static StringFormat NoWrapFar(StringAlignment lineAlignment)
    {
        return new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Far,
            LineAlignment = lineAlignment,
            Trimming = StringTrimming.EllipsisCharacter
        };
    }
}
