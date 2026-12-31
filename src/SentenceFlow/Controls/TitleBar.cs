using System.Drawing.Drawing2D;

namespace SentenceFlow.Controls;

/// <summary>Custom borderless-window title bar: brand mark, document label, theme switch and window buttons.</summary>
internal sealed class TitleBar : Control
{
    private const int WmNcHitTest = 0x0084;

    private int _hoverButton = -1;
    private int _pressedButton = -1;
    private int _hoverToggle = -1;
    private int _pressedToggle = -1;
    private string _subtitle = string.Empty;
    private bool _isMaximized;

    public TitleBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        BackColor = Theme.Bg;
        AccessibleRole = AccessibleRole.TitleBar;
        AccessibleName = "Window title bar";
    }

    public event EventHandler? MinimizeRequested;
    public event EventHandler? MaximizeRequested;
    public event EventHandler? CloseRequested;

    /// <summary>Raised when one of the two theme segments is chosen: 0 = White, 1 = Grey.</summary>
    public event Action<ThemeMode>? ThemeRequested;

    public string Subtitle
    {
        get => _subtitle;
        set
        {
            string next = value ?? string.Empty;
            if (_subtitle != next)
            {
                _subtitle = next;
                Invalidate();
            }
        }
    }

    public bool IsMaximized
    {
        get => _isMaximized;
        set
        {
            if (_isMaximized != value)
            {
                _isMaximized = value;
                Invalidate();
            }
        }
    }

    private static RectangleF ToggleBounds(float s, float width, float height)
    {
        float buttonsLeft = width - 8f * s - 3f * 42f * s;
        float toggleW = 126f * s;
        float toggleH = 28f * s;
        float right = buttonsLeft - 14f * s;
        return new RectangleF(right - toggleW, (height - toggleH) / 2f, toggleW, toggleH);
    }

    private RectangleF ToggleBounds()
    {
        return ToggleBounds(DeviceDpi / 96f, Width, Height);
    }

    private int HitToggle(Point p)
    {
        RectangleF r = ToggleBounds();
        if (!r.Contains(p))
        {
            return -1;
        }
        return p.X < r.X + r.Width / 2f ? 0 : 1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Theme.Prepare(g);
        float s = DeviceDpi / 96f;
        g.Clear(Theme.Bg);

        // Brand mark: a black tile with white "VNV", matching the application icon in both themes.
        float markSize = 27f * s;
        float markX = 20f * s;
        float markY = (Height - markSize) / 2f;
        var markRect = new RectangleF(markX, markY, markSize, markSize);
        using (var markPath = Theme.RoundedRect(markRect, 7f * s))
        using (var markFill = new SolidBrush(Color.Black))
        {
            g.FillPath(markFill, markPath);
        }

        using (var glyphFont = Theme.UiSemibold(8.2f * s))
        using (var glyphBrush = new SolidBrush(Color.White))
        using (var glyphFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString("VNV", glyphFont, glyphBrush, new RectangleF(markX, markY - 0.5f * s, markSize, markSize), glyphFormat);
        }

        // Brand and subtitle.
        float textLeft = markX + markSize + 10f * s;
        RectangleF toggleRect = ToggleBounds(s, Width, Height);
        float brandWidth;
        using (var brandFont = Theme.UiSemibold(13f * s))
        using (var brandBrush = new SolidBrush(Theme.TextPrimary))
        using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.None })
        using (var typo = StringFormat.GenericTypographic)
        {
            brandWidth = g.MeasureString("VNViewer", brandFont, 2000, typo).Width;
            g.DrawString("VNViewer", brandFont, brandBrush, new RectangleF(textLeft, 0, brandWidth + 4f * s, Height), fmt);

            if (!string.IsNullOrEmpty(_subtitle))
            {
                float dotX = textLeft + brandWidth + 11f * s;
                using var dim = new SolidBrush(Theme.TextFaint);
                g.FillEllipse(dim, dotX, Height / 2f - 1.6f * s, 3.2f * s, 3.2f * s);

                float subLeft = dotX + 10f * s;
                float maxWidth = Math.Max(0f, toggleRect.X - subLeft - 12f * s);
                if (maxWidth > 30f * s)
                {
                    using var subFont = Theme.Ui(12f * s);
                    using var subBrush = new SolidBrush(Theme.TextMuted);
                    using var subFmt = new StringFormat(StringFormatFlags.NoWrap)
                    {
                        LineAlignment = StringAlignment.Center,
                        Trimming = StringTrimming.EllipsisCharacter
                    };
                    g.DrawString(_subtitle, subFont, subBrush, new RectangleF(subLeft, 0, maxWidth, Height), subFmt);
                }
            }
        }

        // Palette switch: [ White | Grey ].
        PaintThemeToggle(g, toggleRect, s);

        // Window buttons.
        float buttonW = 42f * s;
        float buttonH = 32f * s;
        float buttonY = (Height - buttonH) / 2f;
        float buttonsX = Width - 8f * s - buttonW * 3f;
        for (int i = 0; i < 3; i++)
        {
            var cell = new RectangleF(buttonsX + i * buttonW, buttonY, buttonW, buttonH);
            bool hovered = _hoverButton == i;
            bool pressed = _pressedButton == i;
            if (hovered || pressed)
            {
                Color back = i == 2
                    ? (pressed ? Theme.ClosePressed : Theme.CloseHover)
                    : (pressed ? Theme.ChromePressed : Theme.ChromeHover);
                Theme.FillRounded(g, cell, 8f * s, back);
            }

            // Hovered or pressed cells are filled with a dark colour in both themes, so the glyph turns white.
            Color iconColor = hovered || pressed ? Color.White : Theme.TextSecondary;
            DrawWindowGlyph(g, i, cell, iconColor, s);
        }
    }

    private void PaintThemeToggle(Graphics g, RectangleF rect, float s)
    {
        float radius = rect.Height / 2f;
        Theme.FillRounded(g, rect, radius, Theme.ToggleTrack);
        Theme.DrawRounded(g, RectangleF.Inflate(rect, -0.5f * s, -0.5f * s), radius, Theme.ToggleBorder, Math.Max(1f, 1f * s));

        float pad = 3f * s;
        float segW = (rect.Width - pad * 2f) / 2f;
        int active = Theme.Current == ThemeMode.Grey ? 1 : 0;
        string[] labels = { "White", "Grey" };

        using var font = Theme.UiSemibold(10.5f * s);
        using var format = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

        for (int i = 0; i < 2; i++)
        {
            var seg = new RectangleF(rect.X + pad + i * segW, rect.Y + pad, segW, rect.Height - pad * 2f);
            bool isActive = i == active;
            bool hoveredInactive = !isActive && _hoverToggle == i;
            if (isActive)
            {
                Theme.FillRounded(g, seg, seg.Height / 2f, Theme.ToggleActiveFill);
            }
            else if (hoveredInactive)
            {
                Theme.FillRounded(g, seg, seg.Height / 2f, Theme.ToggleHoverFill);
            }

            // In White mode a hovered inactive segment turns black, so its label flips to white.
            Color textColor = isActive
                ? Theme.ToggleActiveText
                : (hoveredInactive && Theme.Current == ThemeMode.Light ? Color.White : Theme.ToggleInactiveText);
            using var brush = new SolidBrush(textColor);
            g.DrawString(labels[i], font, brush, new RectangleF(seg.X, seg.Y - 0.4f * s, seg.Width, seg.Height), format);
        }
    }

    private void DrawWindowGlyph(Graphics g, int index, RectangleF cell, Color color, float s)
    {
        float cx = cell.X + cell.Width / 2f;
        float cy = cell.Y + cell.Height / 2f;
        float u = s;
        using var pen = new Pen(color, 1.35f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (index)
        {
            case 0: // minimize
                g.DrawLine(pen, cx - 5f * u, cy + 0.5f * u, cx + 5f * u, cy + 0.5f * u);
                break;
            case 1: // maximize / restore
                if (IsMaximized)
                {
                    g.DrawRectangle(pen, cx - 4.5f * u, cy - 1.8f * u, 6.2f * u, 6.0f * u);
                    g.DrawRectangle(pen, cx - 1.8f * u, cy - 4.6f * u, 6.2f * u, 6.0f * u);
                }
                else
                {
                    using var path = Theme.RoundedRect(new RectangleF(cx - 4.6f * u, cy - 4.6f * u, 9.2f * u, 9.2f * u), 1.6f * u);
                    g.DrawPath(pen, path);
                }
                break;
            default: // close
                g.DrawLine(pen, cx - 4.8f * u, cy - 4.8f * u, cx + 4.8f * u, cy + 4.8f * u);
                g.DrawLine(pen, cx + 4.8f * u, cy - 4.8f * u, cx - 4.8f * u, cy + 4.8f * u);
                break;
        }
    }

    private int HitTest(Point p)
    {
        float s = DeviceDpi / 96f;
        float buttonW = 42f * s;
        float buttonH = 32f * s;
        float buttonY = (Height - buttonH) / 2f;
        float buttonsX = Width - 8f * s - buttonW * 3f;
        if (p.Y < buttonY - 4f * s || p.Y > buttonY + buttonH + 4f * s)
        {
            return -1;
        }

        for (int i = 0; i < 3; i++)
        {
            float left = buttonsX + i * buttonW;
            if (p.X >= left && p.X < left + buttonW)
            {
                return i;
            }
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        int toggle = hit < 0 ? HitToggle(e.Location) : -1;
        if (hit != _hoverButton || toggle != _hoverToggle)
        {
            _hoverButton = hit;
            _hoverToggle = toggle;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverButton != -1 || _pressedButton != -1 || _hoverToggle != -1 || _pressedToggle != -1)
        {
            _hoverButton = -1;
            _pressedButton = -1;
            _hoverToggle = -1;
            _pressedToggle = -1;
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

        int hit = HitTest(e.Location);
        if (hit >= 0)
        {
            _pressedButton = hit;
            Invalidate();
            return;
        }

        int toggle = HitToggle(e.Location);
        if (toggle >= 0)
        {
            _pressedToggle = toggle;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (_pressedToggle >= 0)
        {
            int pressed = _pressedToggle;
            _pressedToggle = -1;
            Invalidate();
            if (HitToggle(e.Location) == pressed)
            {
                ThemeRequested?.Invoke(pressed == 0 ? ThemeMode.Light : ThemeMode.Grey);
            }
            return;
        }

        if (_pressedButton < 0)
        {
            return;
        }

        int button = _pressedButton;
        _pressedButton = -1;
        Invalidate();
        if (HitTest(e.Location) != button)
        {
            return;
        }

        switch (button)
        {
            case 0:
                MinimizeRequested?.Invoke(this, EventArgs.Empty);
                break;
            case 1:
                MaximizeRequested?.Invoke(this, EventArgs.Empty);
                break;
            case 2:
                CloseRequested?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmNcHitTest)
        {
            long lp = m.LParam.ToInt64();
            int screenX = unchecked((short)(lp & 0xFFFF));
            int screenY = unchecked((short)((lp >> 16) & 0xFFFF));
            Point p = PointToClient(new Point(screenX, screenY));

            // Only the actual controls swallow the mouse. Everything else on the strip is transparent
            // to hit-testing, so the window underneath treats it as a native caption: dragging,
            // double-click maximise and snapping all move the whole window, never the bar itself.
            if (HitTest(p) < 0 && HitToggle(p) < 0)
            {
                m.Result = (IntPtr)(-1); // HTTRANSPARENT
                return;
            }
        }

        base.WndProc(ref m);
    }
}
