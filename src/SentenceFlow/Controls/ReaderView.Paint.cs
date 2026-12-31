using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;

namespace SentenceFlow.Controls;

internal sealed partial class ReaderView
{
    private readonly record struct TextUnit(string Text, bool SpaceBefore);

    private readonly record struct WrappedLine(string Text, int Start);

    private readonly record struct PlacedParagraph(int Index, float Top, string Family, List<WrappedLine> Lines);

    private sealed class PageLayout
    {
        public float Size;
        public float LineStep;
        public float TotalHeight;
        public List<PlacedParagraph> Paragraphs = new();
    }

    // A page keeps taking paragraphs until it is about two thirds full; the next paragraph then
    // clears the page and starts a fresh one.
    private const float PageFillRatio = 2f / 3f;

    // Extra space between paragraphs sharing a page, in ems of the page's fitted type size.
    private const float ParagraphGapEm = 0.85f;

    // Layout of the page on screen, cached so revealing a sentence only redraws the new text. The fitted
    // type size and wrapped lines depend on the whole paragraphs, never on how much is revealed.
    private ReadingDocument? _pageLayoutDocument;
    private int _pageLayoutStart = -1;
    private int _pageLayoutLast = -1;
    private float _pageLayoutDesired = -1f;
    private float _pageLayoutWidth = -1f;
    private float _pageLayoutHeight = -1f;
    private float _pageLayoutFloor = -1f;
    private PageLayout? _pageLayout;

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        Graphics g = e.Graphics;
        Theme.Prepare(g);
        g.Clear(Theme.Bg);

        float s = DeviceDpi / 96f;
        if (_doc.IsEmpty)
        {
            return;
        }

        PaintTop(g, s);
        PaintForeground(g, s);
        PaintHints(g, s);
    }

    // ---------- Top row: small progress bars (whole text, plus chapters when stated) ----------

    private void PaintTop(Graphics g, float s)
    {
        PaintProgressBars(g, s);
    }

    private float TextProgress()
    {
        int total = Math.Max(1, _doc.TotalSentences);
        return Math.Clamp(CompletedSentenceCount() / (float)total, 0f, 1f);
    }

    private (int Index, float Fraction) ChapterProgress()
    {
        int chapterIndex = _doc.ChapterIndexForParagraph(_paragraphIndex);
        if (chapterIndex < 0 || _doc.TotalChapters <= 0)
        {
            return (-1, 0f);
        }

        int chapterSentences = Math.Max(1, _doc.SentencesInChapter(chapterIndex));
        int revealedInChapter = CompletedSentenceCount() - _doc.FirstSentenceIndexInChapter(chapterIndex);
        float withinChapter = Math.Clamp(revealedInChapter / (float)chapterSentences, 0f, 1f);
        float fraction = Math.Clamp((chapterIndex + withinChapter) / _doc.TotalChapters, 0f, 1f);
        return (chapterIndex, fraction);
    }

    private void PaintProgressBars(Graphics g, float s)
    {
        float barW = 220f * s;
        float barH = 5f * s;
        float blockGap = 28f * s;

        // In full screen the bars move into the top-left corner of the screen; in a window they sit
        // above the reading column.
        float left = _isFullscreen ? 30f * s : _colX;
        float blockTop = _isFullscreen ? 22f * s : _topRowY + 6f * s;
        float barTop = blockTop + 19f * s;

        float text = TextProgress();
        PaintBarBlock(g, s, left, blockTop, barW, barH, barTop,
            $"TEXT  {Math.Round(text * 100f)}%", text);

        if (_doc.HasChapters)
        {
            (int index, float fraction) = ChapterProgress();
            string label = index >= 0
                ? $"CHAPTER {index + 1} OF {_doc.TotalChapters}  {Math.Round(fraction * 100f)}%"
                : $"CHAPTERS  {_doc.TotalChapters}";
            PaintBarBlock(g, s, left + barW + blockGap, blockTop, barW, barH, barTop, label, fraction);
        }
    }

    private static void PaintBarBlock(Graphics g, float s, float x, float blockTop, float width, float barH,
        float barTop, string label, float fraction)
    {
        using var font = Theme.UiSemibold(10.2f * s);
        Theme.DrawSpaced(g, label, font, Theme.TextMuted, x + 0.5f * s, blockTop, 1.35f * s);

        var track = new RectangleF(x, barTop, width, barH);
        Theme.FillRounded(g, track, barH / 2f, Theme.ProgressTrack);
        if (Theme.Current == ThemeMode.Light)
        {
            // The White palette has no grey track, so a thin black outline shows the empty part.
            Theme.DrawRounded(g, RectangleF.Inflate(track, -0.5f * s, -0.5f * s), barH / 2f,
                Theme.Border, Math.Max(1f, 1f * s));
        }
        fraction = Math.Clamp(fraction, 0f, 1f);
        if (fraction > 0.002f)
        {
            float fillW = Math.Min(width, Math.Max(barH, width * fraction));
            Theme.FillRounded(g, new RectangleF(x, barTop, fillW, barH), barH / 2f, Theme.Highlight);
        }
    }

    private void PaintForeground(Graphics g, float s)
    {
        if (_mode == Mode.Sentence)
        {
            PaintSentence(g, s);
        }
        else
        {
            PaintCompleted(g, s);
        }
    }

    // ---------- Reading page ----------

    private float BodyTopPx(float s) => (_isFullscreen ? 82f : TopInsetDip + 24f) * s;

    private float BodyBottomPx(float s) => Height - (_isFullscreen ? 46f : BottomInsetDip + 8f) * s;

    private float AvailableHeightPx(float s) => Math.Max(80f * s, BodyBottomPx(s) - BodyTopPx(s));

    private float TextXPx(float s) => _colX + 20f * s;

    private float TextWidthPx(float s) => Math.Max(140f * s, _colW - 20f * s);

    private string ParagraphText(int paragraphIndex)
    {
        Paragraph paragraph = _doc.Paragraphs[paragraphIndex];
        return paragraph.Sentences.Count == 1
            ? paragraph.Sentences[0]
            : string.Join(" ", paragraph.Sentences);
    }

    private int RevealedLength(int paragraphIndex)
    {
        Paragraph paragraph = _doc.Paragraphs[paragraphIndex];
        int shown = _sentenceIndex + 1;
        int length = 0;
        for (int i = 0; i < shown; i++)
        {
            if (i > 0)
            {
                length++;
            }
            length += paragraph.Sentences[i].Length;
        }
        return length;
    }

    private PageLayout BuildPageLayout(Graphics g, int start, int end, float size, float textWidth)
    {
        var layout = new PageLayout { Size = size, LineStep = size * 1.42f };
        float y = 0f;
        for (int i = start; i <= end; i++)
        {
            string text = ParagraphText(i);
            string family = PickSerifFamily(text);
            using var font = Theme.Serif(size, FontStyle.Regular, family);
            List<WrappedLine> lines = WrapLines(g, text, font, textWidth);
            if (i > start)
            {
                y += size * ParagraphGapEm;
            }
            layout.Paragraphs.Add(new PlacedParagraph(i, y, family, lines));
            y += lines.Count * layout.LineStep;
        }
        layout.TotalHeight = y;
        return layout;
    }

    /// <summary>
    /// Lays out every paragraph on the current page with one shared type size: the user's size, reduced
    /// only if the page's paragraphs would otherwise be taller than the text area.
    /// </summary>
    private PageLayout EnsurePageLayout(Graphics g, float s)
    {
        float desired = _fontSizeDip * s;
        float floor = 15f * s;
        float textWidth = TextWidthPx(s);
        float available = AvailableHeightPx(s);

        bool same = _pageLayout != null &&
                    ReferenceEquals(_pageLayoutDocument, _doc) &&
                    _pageLayoutStart == _pageStart &&
                    _pageLayoutLast == _paragraphIndex &&
                    Math.Abs(_pageLayoutDesired - desired) <= 0.01f &&
                    Math.Abs(_pageLayoutWidth - textWidth) <= 0.01f &&
                    Math.Abs(_pageLayoutHeight - available) <= 0.01f &&
                    Math.Abs(_pageLayoutFloor - floor) <= 0.01f;
        if (same)
        {
            return _pageLayout!;
        }

        float size = desired;
        PageLayout layout;
        while (true)
        {
            layout = BuildPageLayout(g, _pageStart, _paragraphIndex, size, textWidth);
            if (layout.TotalHeight <= available || size <= floor + 0.01f)
            {
                break;
            }
            size = Math.Max(floor, size - 1.5f * s);
        }

        _pageLayout = layout;
        _pageLayoutDocument = _doc;
        _pageLayoutStart = _pageStart;
        _pageLayoutLast = _paragraphIndex;
        _pageLayoutDesired = desired;
        _pageLayoutWidth = textWidth;
        _pageLayoutHeight = available;
        _pageLayoutFloor = floor;
        return layout;
    }

    private float MeasureParagraphHeight(Graphics g, int paragraphIndex, float size, float textWidth)
    {
        string text = ParagraphText(paragraphIndex);
        string family = PickSerifFamily(text);
        using var font = Theme.Serif(size, FontStyle.Regular, family);
        return WrapLines(g, text, font, textWidth).Count * size * 1.42f;
    }

    private float PageHeightAt(Graphics g, int start, int end, float size, float textWidth)
    {
        float height = 0f;
        for (int i = start; i <= end; i++)
        {
            if (i > start)
            {
                height += size * ParagraphGapEm;
            }
            height += MeasureParagraphHeight(g, i, size, textWidth);
        }
        return height;
    }

    /// <summary>
    /// True when the next paragraph still fits under the current page within the two-thirds fill
    /// target, using the type size already on screen. If not, the page clears and the paragraph starts
    /// a new one.
    /// </summary>
    private bool CanAppendToPage(int nextParagraph)
    {
        if (_pageStart > _paragraphIndex || !IsHandleCreated || Width <= 0 || Height <= 0)
        {
            return false;
        }

        float s = DeviceDpi / 96f;
        using Graphics g = CreateGraphics();
        PageLayout layout = EnsurePageLayout(g, s);
        float target = AvailableHeightPx(s) * PageFillRatio;
        float nextHeight = MeasureParagraphHeight(g, nextParagraph, layout.Size, TextWidthPx(s));
        float candidate = layout.TotalHeight + layout.Size * ParagraphGapEm + nextHeight;
        return candidate <= target + 0.01f;
    }

    /// <summary>
    /// Walks paragraphs backwards from <paramref name="endParagraph"/> to suggest where a page holding
    /// it would begin: the earliest paragraph that still keeps the page within the two-thirds target.
    /// </summary>
    private int FindPageStartBackwards(Graphics g, int endParagraph, float s)
    {
        if (endParagraph <= 0)
        {
            return 0;
        }

        float textWidth = TextWidthPx(s);
        float available = AvailableHeightPx(s);
        float target = available * PageFillRatio;
        float desired = _fontSizeDip * s;
        float floor = 15f * s;

        int start = endParagraph;
        while (start > 0)
        {
            int candidate = start - 1;
            float size = desired;
            float total;
            while (true)
            {
                total = PageHeightAt(g, candidate, endParagraph, size, textWidth);
                if (total <= available || size <= floor + 0.01f)
                {
                    break;
                }
                size = Math.Max(floor, size - 1.5f * s);
            }

            if (total > target + 0.01f)
            {
                break;
            }
            start = candidate;
        }
        return start;
    }

    private int TakePreviousPageStart(int endParagraph)
    {
        if (_previousPages.Count > 0)
        {
            int start = _previousPages[^1];
            _previousPages.RemoveAt(_previousPages.Count - 1);
            return Math.Clamp(start, 0, endParagraph);
        }

        if (!IsHandleCreated || Width <= 0 || Height <= 0)
        {
            return endParagraph;
        }

        using Graphics g = CreateGraphics();
        return FindPageStartBackwards(g, endParagraph, DeviceDpi / 96f);
    }

    private void PaintSentence(Graphics g, float s)
    {
        PageLayout layout = EnsurePageLayout(g, s);
        float bodyTop = BodyTopPx(s);
        float availableHeight = AvailableHeightPx(s);
        float textX = TextXPx(s);
        float fitted = layout.Size;
        float lineStep = layout.LineStep;
        int shownLength = RevealedLength(_paragraphIndex);

        GraphicsState savedState = g.Save();
        g.SetClip(new RectangleF(0, bodyTop - 2f * s, Width, availableHeight + 4f * s));

        using var drawFormat = (StringFormat)StringFormat.GenericTypographic.Clone();
        drawFormat.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;

        using var brush = new SolidBrush(Theme.TextPrimary);
        for (int p = 0; p < layout.Paragraphs.Count; p++)
        {
            PlacedParagraph placed = layout.Paragraphs[p];
            bool current = placed.Index == _paragraphIndex;
            int limit = current ? shownLength : int.MaxValue;

            using var font = Theme.Serif(fitted, FontStyle.Regular, string.IsNullOrEmpty(placed.Family) ? null : placed.Family);
            for (int i = 0; i < placed.Lines.Count; i++)
            {
                WrappedLine line = placed.Lines[i];
                if (line.Start >= limit)
                {
                    break;
                }

                string text;
                if (!current || limit - line.Start >= line.Text.Length)
                {
                    text = line.Text;
                }
                else
                {
                    int take = limit - line.Start;
                    if (take <= 0)
                    {
                        continue;
                    }
                    text = line.Text.Substring(0, take);
                }

                g.DrawString(text, font, brush,
                    new PointF(textX, bodyTop + placed.Top + i * lineStep), drawFormat);
            }
        }

        // A slim rail marks the paragraph currently being read, wherever it sits on the page.
        float railOffset = 0f;
        foreach (PlacedParagraph placed in layout.Paragraphs)
        {
            if (placed.Index == _paragraphIndex)
            {
                railOffset = placed.Top;
                break;
            }
        }
        float barWidth = 3.2f * s;
        float barTop = bodyTop + railOffset + fitted * 0.20f;
        float barHeight = fitted * 0.72f;
        Theme.FillRounded(g, new RectangleF(_colX + 0.5f * s, barTop, barWidth, barHeight),
            barWidth / 2f, Theme.Highlight);

        g.Restore(savedState);
    }

    // ---------- Closing screen ----------

    private void PaintCompleted(Graphics g, float s)
    {
        PaintOrnament(g, s, _centerY - 164f * s);

        using (var overlineFont = Theme.UiSemibold(11.5f * s))
        {
            DrawSpacedCentered(g, "YOU'VE REACHED THE END", overlineFont, Theme.Accent, _centerY - 131f * s, 2.4f * s);
        }

        using (var titleFont = Theme.Serif(69f * s))
        using (var titleBrush = new SolidBrush(Theme.TextPrimary))
        using (var periodBrush = new SolidBrush(Theme.Highlight))
        using (var measureFormat = (StringFormat)StringFormat.GenericTypographic.Clone())
        using (var titleFormat = new StringFormat(StringFormatFlags.NoWrap)
               {
                   Alignment = StringAlignment.Near,
                   LineAlignment = StringAlignment.Center,
                   Trimming = StringTrimming.None
               })
        {
            measureFormat.FormatFlags |= StringFormatFlags.NoWrap;
            float w1 = g.MeasureString("The End", titleFont, new PointF(0, 0), measureFormat).Width;
            float w2 = g.MeasureString(".", titleFont, new PointF(0, 0), measureFormat).Width;
            float startX = (Width - (w1 + w2)) / 2f;
            float bandTop = _centerY - 136f * s;
            float bandHeight = 140f * s;
            g.DrawString("The End", titleFont, titleBrush,
                new RectangleF(startX - 2f * s, bandTop, w1 + 10f * s, bandHeight), titleFormat);
            g.DrawString(".", titleFont, periodBrush,
                new RectangleF(startX + w1 - 1f * s, bandTop, w2 + 8f * s, bandHeight), titleFormat);
        }

        using (var statsFont = Theme.Ui(15f * s))
        {
            string stats = $"{_doc.Paragraphs.Count:N0} {(_doc.Paragraphs.Count == 1 ? "paragraph" : "paragraphs")}  ·  " +
                           $"{_doc.TotalSentences:N0} {(_doc.TotalSentences == 1 ? "sentence" : "sentences")}";
            DrawCentered(g, stats, statsFont, Theme.TextSecondary, _centerY + 10f * s, 32f * s);
        }
    }

    private void PaintOrnament(Graphics g, float s, float centerY)
    {
        float cx = Width / 2f;
        float line = 46f * s;
        float gap = 12f * s;
        using var pen = new Pen(Theme.Highlight, Math.Max(1f, 1.2f * s))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.DrawLine(pen, cx - gap - line, centerY, cx - gap, centerY);
        g.DrawLine(pen, cx + gap, centerY, cx + gap + line, centerY);

        float d = 4.6f * s;
        var diamond = new[]
        {
            new PointF(cx, centerY - d),
            new PointF(cx + d, centerY),
            new PointF(cx, centerY + d),
            new PointF(cx - d, centerY)
        };
        using var brush = new SolidBrush(Theme.Highlight);
        g.FillPolygon(brush, diamond);
    }

    private static void DrawCentered(Graphics g, string text, Font font, Color color, float centerY, float bandHeight)
    {
        using var format = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.None
        };
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, new RectangleF(0, centerY - bandHeight / 2f, g.VisibleClipBounds.Width, bandHeight), format);
    }

    private static void DrawSpacedCentered(Graphics g, string text, Font font, Color color, float centerY, float tracking)
    {
        float width = Theme.MeasureSpaced(g, text, font, tracking);
        float x = (g.VisibleClipBounds.Width - width) / 2f;
        float y = centerY - font.GetHeight(g) / 2f;
        Theme.DrawSpaced(g, text, font, color, x, y, tracking);
    }

    // ---------- Bottom keyboard hint row ----------

    private void PaintHints(Graphics g, float s)
    {
        // Full screen hides the hint row entirely so only the text and progress bars remain.
        if (_isFullscreen)
        {
            return;
        }

        bool completed = _mode == Mode.Completed;
        var items = new List<(string Key, string Label)>();
        bool showClickPrefix = !completed;

        if (!completed)
        {
            items.Add(("Space", "next"));
        }
        items.Add(("←", "back"));
        items.Add(("Esc", "library"));
        if (!completed)
        {
            items.Add(("Alt + Enter", "full screen"));
        }

        using var keyFont = Theme.UiSemibold(10.5f * s);
        using var labelFont = Theme.Ui(12.5f * s);
        using var prefixFont = Theme.Ui(12.5f * s);
        using var keyBrush = new SolidBrush(Theme.KeyCapText);
        using var labelBrush = new SolidBrush(Theme.TextMuted);
        using var prefixBrush = new SolidBrush(Theme.TextMuted);
        using var keyFill = new SolidBrush(Theme.KeyCapFill);
        using var keyTextFormat = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        using var labelFormat = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center
        };

        float keyPadX = 7.5f * s;
        float keyGap = 6f * s;
        float itemGap = 19f * s;
        float keyHeight = 22f * s;
        float keyRadius = 6f * s;

        var keys = new List<(string Key, string Label, float KeyW, float LabelW)>();
        float total = 0f;
        foreach (var (key, label) in items)
        {
            float keyTextW = TextRenderer.MeasureText(key, keyFont, new Size(4096, 4096),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            float labelW = TextRenderer.MeasureText(label, labelFont, new Size(4096, 4096),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 12f * s;
            float keyW = Math.Max(24f * s, keyTextW + keyPadX * 2f);
            keys.Add((key, label, keyW, labelW));
            total += keyW + keyGap + labelW;
        }

        float prefixW = 0f;
        if (showClickPrefix)
        {
            prefixW = TextRenderer.MeasureText("Click or", prefixFont, new Size(4096, 4096),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 14f * s;
            total += prefixW;
        }
        total += itemGap * Math.Max(0, keys.Count - 1);

        float x = (Width - total) / 2f;
        float centerY = Height - 33f * s;

        if (showClickPrefix)
        {
            g.DrawString("Click or", prefixFont, prefixBrush,
                new RectangleF(x, centerY - 13f * s, prefixW, 26f * s), labelFormat);
            x += prefixW;
        }

        for (int i = 0; i < keys.Count; i++)
        {
            var entry = keys[i];
            var keyRect = new RectangleF(x, centerY - keyHeight / 2f, entry.KeyW, keyHeight);
            Theme.FillRounded(g, keyRect, keyRadius, keyFill);
            Theme.DrawRounded(g, RectangleF.Inflate(keyRect, -0.5f * s, -0.5f * s), keyRadius, Theme.KeyCapBorder, Math.Max(1f, 1f * s));
            g.DrawString(entry.Key, keyFont, keyBrush,
                new RectangleF(keyRect.X, keyRect.Y - 0.5f * s, keyRect.Width, keyRect.Height), keyTextFormat);
            x += entry.KeyW + keyGap;
            g.DrawString(entry.Label, labelFont, labelBrush,
                new RectangleF(x, centerY - 13f * s, entry.LabelW, 26f * s), labelFormat);
            x += entry.LabelW + itemGap;
        }
    }

    // ---------- Text layout ----------

    private static bool IsCjkBreakChar(char c)
    {
        return (c >= 0x2E80 && c <= 0x9FFF) ||
               (c >= 0xAC00 && c <= 0xD7AF) ||
               (c >= 0xF900 && c <= 0xFAFF) ||
               (c >= 0xFF00 && c <= 0xFFEF) ||
               (c >= 0x3000 && c <= 0x303F);
    }

    private static bool IsClosingPunctuation(char c)
    {
        const string closers = "。，、；：？！）》」』】〉…—,.!?;:%)]}”’";
        return closers.IndexOf(c) >= 0;
    }

    private static string PickSerifFamily(string text)
    {
        bool hasHangul = false;
        bool hasComplex = false;
        foreach (char c in text)
        {
            if (c >= 0xAC00 && c <= 0xD7AF)
            {
                hasHangul = true;
            }
            else if ((c >= 0x0590 && c <= 0x08FF) || (c >= 0x0900 && c <= 0x0E7F) || (c >= 0xFB1D && c <= 0xFEFF))
            {
                hasComplex = true;
            }
        }

        if (hasHangul) return "Malgun Gothic";
        if (hasComplex) return "Segoe UI";
        // Latin, kana and Han ideographs all come from the bundled Sazanami Gothic face.
        return Theme.SerifFamily;
    }

    private static List<TextUnit> Tokenize(string text)
    {
        var units = new List<TextUnit>();
        var sb = new StringBuilder();
        bool pendingSpace = false;

        void Flush()
        {
            if (sb.Length > 0)
            {
                units.Add(new TextUnit(sb.ToString(), pendingSpace));
                sb.Clear();
                pendingSpace = false;
            }
        }

        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                Flush();
                pendingSpace = true;
                continue;
            }

            if (IsCjkBreakChar(c))
            {
                Flush();
                units.Add(new TextUnit(c.ToString(), pendingSpace));
                pendingSpace = false;
                continue;
            }

            sb.Append(c);
        }
        Flush();
        return units;
    }

    /// <summary>
    /// Greedy word wrap. Because it only ever looks at the text from the start of the passage, appending
    /// a sentence can never change how the earlier sentences were wrapped, so shown lines stay put.
    /// </summary>
    private static List<WrappedLine> WrapLines(Graphics g, string text, Font font, float maxWidth)
    {
        var lines = new List<WrappedLine>();
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;

        float Measure(string value) => g.MeasureString(value, font, new PointF(0, 0), format).Width;

        var line = new StringBuilder();
        int lineStart = 0;
        int cursor = 0;
        bool hasContent = false;

        void Flush()
        {
            if (line.Length > 0)
            {
                lines.Add(new WrappedLine(line.ToString(), lineStart));
                line.Clear();
            }
        }

        foreach (TextUnit unit in Tokenize(text))
        {
            if (hasContent && unit.SpaceBefore)
            {
                cursor++;
            }
            int unitStart = cursor;
            cursor += unit.Text.Length;
            hasContent = true;

            if (Measure(unit.Text) > maxWidth)
            {
                // A single unbroken token longer than the column: split by character.
                Flush();
                for (int k = 0; k < unit.Text.Length; k++)
                {
                    char ch = unit.Text[k];
                    string candidate = line.ToString() + ch;
                    if (line.Length > 0 && Measure(candidate) > maxWidth)
                    {
                        Flush();
                    }
                    if (line.Length == 0)
                    {
                        lineStart = unitStart + k;
                    }
                    line.Append(ch);
                }
                continue;
            }

            string separator = line.Length > 0 && unit.SpaceBefore ? " " : string.Empty;
            string next = line + separator + unit.Text;
            if (line.Length > 0 && Measure(next) > maxWidth)
            {
                if (IsClosingPunctuation(unit.Text[0]) && Measure(next) <= maxWidth + font.Size * 0.85f)
                {
                    line.Clear();
                    line.Append(next);
                    continue;
                }

                Flush();
                lineStart = unitStart;
                line.Append(unit.Text);
            }
            else
            {
                if (line.Length == 0)
                {
                    lineStart = unitStart;
                }
                line.Clear();
                line.Append(next);
            }
        }

        Flush();
        if (lines.Count == 0)
        {
            lines.Add(new WrappedLine(text, 0));
        }
        return lines;
    }
}
