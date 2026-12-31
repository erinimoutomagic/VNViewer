using System.Runtime.InteropServices;

namespace SentenceFlow.Controls;

/// <summary>
/// A standard multiline text box with a slightly wider blinking caret. At high display scaling the
/// native caret is only one physical pixel wide and is easy to miss on the dark Grey theme, so it is
/// recreated at focus time with the same height and position but a more visible width.
/// </summary>
internal sealed class CaretTextBox : TextBox
{
    private const int WmSetFocus = 0x0007;
    private const int WmSetFont = 0x0030;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size;
        public uint Flags;
        public IntPtr Active;
        public IntPtr Focus;
        public IntPtr Capture;
        public IntPtr MenuOwner;
        public IntPtr MoveSize;
        public IntPtr Caret;
        public NativeRect CaretRect;
    }

    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool GetCaretPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool CreateCaret(IntPtr hWnd, IntPtr hBitmap, int width, int height);

    [DllImport("user32.dll")]
    private static extern bool SetCaretPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern bool ShowCaret(IntPtr hWnd);

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);

        if ((m.Msg == WmSetFocus || (m.Msg == WmSetFont && Focused)) && Focused)
        {
            WidenCaret();
        }
    }

    private void WidenCaret()
    {
        if (!IsHandleCreated || !Focused)
        {
            return;
        }

        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(GetCurrentThreadId(), ref info) || info.Caret != Handle)
        {
            return;
        }

        int height = info.CaretRect.Bottom - info.CaretRect.Top;
        if (height <= 0)
        {
            return;
        }

        int width = Math.Max(2, (int)Math.Round(2f * DeviceDpi / 96f));
        if (info.CaretRect.Right - info.CaretRect.Left >= width)
        {
            return;
        }

        int x = info.CaretRect.Left;
        int y = info.CaretRect.Top;
        if (GetCaretPos(out NativePoint current))
        {
            x = current.X;
            y = current.Y;
        }

        // CreateCaret replaces the thread's existing caret, then we restore its position and show it.
        CreateCaret(Handle, IntPtr.Zero, width, height);
        SetCaretPos(x, y);
        ShowCaret(Handle);
    }
}
