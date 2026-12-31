using System.Drawing.Drawing2D;

namespace SentenceFlow.Controls;

internal enum ButtonKind
{
    Primary,
    Secondary,
    Quiet
}

/// <summary>A fully custom, keyboard-accessible rounded button (capsule shaped).</summary>
internal sealed class PillButton : Control
{
    private bool _hover;
    private bool _pressed;
    private bool _keyPressed;

    public PillButton(string text, ButtonKind kind = ButtonKind.Secondary)
    {
        Kind = kind;
        Text = text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        Cursor = Cursors.Hand;
    }

    public ButtonKind Kind { get; set; }

    public new string Text
    {
        get => base.Text;
        set
        {
            base.Text = value;
            AccessibleName = value;
            Invalidate();
        }
    }

    public static int MeasureWidth(string text, Font font, float horizontalPadding)
    {
        Size size = TextRenderer.MeasureText(text, font, new Size(4096, 4096),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        return (int)Math.Ceiling(size.Width + horizontalPadding * 2f);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRegion();
    }

    private void UpdateRegion()
    {
        if (Width <= 1 || Height <= 1)
        {
            return;
        }

        var old = Region;
        using var path = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), Height / 2f);
        Region = new Region(path);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        float s = DeviceDpi / 96f;
        var full = new RectangleF(0, 0, Width, Height);
        float radius = Height / 2f;
        bool hot = _hover && Enabled;
        bool down = (_pressed || _keyPressed) && Enabled;
        // White mode is monochrome, so hovered buttons invert (black <-> white) instead of tinting.
        bool mono = Theme.Current == ThemeMode.Light;
        Color disabledBorder = Theme.Border;

        Color fillTop;
        Color fillBottom;
        Color border;
        Color textColor;

        switch (Kind)
        {
            case ButtonKind.Primary:
                if (!Enabled)
                {
                    fillTop = fillBottom = Theme.SurfaceRaised;
                    border = disabledBorder;
                    textColor = Theme.TextFaint;
                }
                else
                {
                    fillTop = down ? Theme.PrimaryTopDown : hot ? Theme.PrimaryTopHover : Theme.PrimaryTop;
                    fillBottom = down ? Theme.PrimaryBottomDown : hot ? Theme.PrimaryBottomHover : Theme.PrimaryBottom;
                    border = Theme.PrimaryBorder;
                    textColor = mono && (hot || down) ? Color.Black : Theme.PrimaryText;
                }
                break;

            case ButtonKind.Quiet:
                if (!Enabled)
                {
                    fillTop = fillBottom = Theme.SurfaceRaised;
                    border = disabledBorder;
                    textColor = Theme.TextFaint;
                }
                else
                {
                    fillTop = down ? Theme.QuietDown : hot ? Theme.QuietHover : Theme.QuietFill;
                    fillBottom = fillTop;
                    border = hot ? Theme.QuietBorderHot : Theme.QuietBorder;
                    textColor = hot ? Theme.QuietTextHot : Theme.QuietText;
                }
                break;

            default:
                if (!Enabled)
                {
                    fillTop = fillBottom = Theme.SurfaceRaised;
                    border = disabledBorder;
                    textColor = Theme.TextFaint;
                }
                else
                {
                    fillTop = down ? Theme.SecondaryDown : hot ? Theme.SecondaryHover : Theme.SecondaryFill;
                    fillBottom = fillTop;
                    border = hot ? Theme.SecondaryBorderHot : Theme.SecondaryBorder;
                    textColor = mono && (hot || down) ? Color.White : Theme.SecondaryText;
                }
                break;
        }

        using (var fill = new LinearGradientBrush(full, fillTop, fillBottom, LinearGradientMode.Vertical))
        {
            g.FillRectangle(fill, full);
        }

        if (Kind != ButtonKind.Primary || Enabled)
        {
            var borderRect = new RectangleF(0.75f * s, 0.75f * s, Width - 1.5f * s, Height - 1.5f * s);
            using var path = Theme.RoundedRect(borderRect, Math.Max(1f, radius - 0.75f * s));
            using var pen = new Pen(border, Math.Max(1f, 1.2f * s));
            g.DrawPath(pen, path);
        }

        if (Focused && ShowFocusCues && Enabled)
        {
            var ringRect = new RectangleF(2.5f * s, 2.5f * s, Width - 5f * s, Height - 5f * s);
            using var path = Theme.RoundedRect(ringRect, Math.Max(1f, radius - 2.5f * s));
            using var pen = new Pen(Kind == ButtonKind.Primary ? Theme.PrimaryFocus : Theme.FocusRing, 2f * s);
            g.DrawPath(pen, path);
        }

        if (!string.IsNullOrEmpty(Text))
        {
            using var format = new StringFormat(StringFormatFlags.NoWrap)
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter
            };
            var textRect = new RectangleF(6f * s, -0.5f * s, Width - 12f * s, Height);
            using var brush = new SolidBrush(textColor);
            g.DrawString(Text, Font, brush, textRect, format);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Focus();
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _pressed = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _pressed = false;
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _keyPressed = false;
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled)
        {
            return;
        }

        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            _keyPressed = true;
            Invalidate();
            OnClick(EventArgs.Empty);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (_keyPressed)
        {
            _keyPressed = false;
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);
    }
}
