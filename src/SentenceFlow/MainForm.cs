using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using SentenceFlow.Controls;

namespace SentenceFlow;

/// <summary>Borderless main window: hosts the title bar, editor and reader, and handles window shortcuts.</summary>
internal sealed class MainForm : Form
{
    private const int WmNcHitTest = 0x0084;
    private const int WmGetMinMaxInfo = 0x0024;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;

    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;
    private const int HtBottom = 15;
    private const int HtCaption = 2;
    private const int HtBottomLeft = 16;
    private const int HtBottomRight = 17;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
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
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    private readonly AppSettings _settings;
    private readonly Library _library;
    private readonly TitleBar _titleBar;
    private readonly EditorView _editorView;
    private readonly LibraryView _libraryView;
    private readonly ReaderView _readerView;

    private bool _isFullscreen;
    private Rectangle _preFullscreenBounds;
    private FormWindowState _preFullscreenState = FormWindowState.Normal;
    private string? _readingLabel;
    private string? _currentEntryId;

    public MainForm(AppSettings settings, string? initialText, string? initialLabel)
    {
        _settings = settings;

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Text = "VNViewer";
        BackColor = Theme.Bg;
        DoubleBuffered = true;
        KeyPreview = true;

        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // The default icon is fine if the executable icon cannot be read.
        }

        _library = new Library();
        _titleBar = new TitleBar();
        _editorView = new EditorView { Library = _library };
        _libraryView = new LibraryView { Visible = false };
        _readerView = new ReaderView { Visible = false };

        Controls.Add(_libraryView);
        Controls.Add(_readerView);
        Controls.Add(_editorView);
        Controls.Add(_titleBar);

        _titleBar.MinimizeRequested += (_, _) => WindowState = FormWindowState.Minimized;
        _titleBar.MaximizeRequested += (_, _) => ToggleMaximize();
        _titleBar.CloseRequested += (_, _) => Close();
        _titleBar.ThemeRequested += mode => Theme.Use(mode);

        _editorView.StartRequested += EditorView_StartRequested;
        _editorView.LibraryRequested += (_, _) => ShowLibrary();
        _editorView.StateChanged += (_, _) => UpdateTitle();
        _libraryView.BackRequested += (_, _) => ReturnToEditorFromLibrary();
        _libraryView.OpenRequested += OpenLibraryEntry;
        _libraryView.RenameRequested += RenameLibraryEntry;
        _libraryView.RemoveRequested += RemoveLibraryEntry;
        _readerView.EditRequested += (_, _) => ReturnToEditor();
        _readerView.FontSizeChanged += (_, _) => _settings.ReaderFontDip = _readerView.FontSizeDip;
        _readerView.PositionChanged += OnReaderPositionChanged;

        _editorView.LastDirectory = settings.LastDirectory;
        _readerView.FontSizeDip = settings.ReaderFontDip;

        if (initialText != null)
        {
            _editorView.LoadDocument(initialText, initialLabel ?? string.Empty);
        }
        else if (!string.IsNullOrEmpty(settings.Draft))
        {
            _editorView.LoadDocument(settings.Draft, settings.DraftLabel ?? string.Empty);
        }

        UpdateTitle();
        Theme.Changed += OnThemeChanged;
    }

    private void OnThemeChanged()
    {
        if (IsDisposed)
        {
            return;
        }

        _settings.Theme = Theme.Current.ToString();
        BackColor = Theme.Bg;
        _titleBar.BackColor = Theme.Bg;
        _titleBar.Invalidate();
        _editorView.ApplyTheme();
        _libraryView.ApplyTheme();
        _readerView.ApplyTheme();
        ApplyDwmAppearance();
        Invalidate(true);
        // Remember the choice straight away, so it survives even if the app is closed abruptly.
        SaveSettings();
    }

    private void OnReaderPositionChanged(ReadingPosition position)
    {
        if (_currentEntryId != null)
        {
            _library.UpdatePosition(_currentEntryId, position);
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            // Taskbar/system-menu behaviors for a captionless window, plus a soft drop shadow.
            cp.Style |= 0x00020000 | 0x00010000 | 0x00080000; // WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmAppearance();
    }

    private void ApplyDwmAppearance()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        try
        {
            int dark = Theme.Current == ThemeMode.Grey ? 1 : 0;
            DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            int corner = DwmwcpRound;
            DwmSetWindowAttribute(Handle, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        }
        catch
        {
            // DWM attributes are cosmetic; older Windows versions simply ignore them.
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyStartupPlacement();
        _titleBar.IsMaximized = WindowState == FormWindowState.Maximized;
        LayoutWindow();
        UpdateTitle();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // The library is always the home screen, including when a file is passed on the command line.
        ShowLibrary();
    }

    private void ApplyStartupPlacement()
    {
        Screen primary = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        Rectangle work = primary.WorkingArea;
        float s = DeviceDpi / 96f;
        int minW = (int)Math.Round(880f * s);
        int minH = (int)Math.Round(640f * s);

        if (_settings.X.HasValue && _settings.Y.HasValue && _settings.Width >= 420 && _settings.Height >= 320)
        {
            var saved = new Rectangle(_settings.X.Value, _settings.Y.Value, _settings.Width, _settings.Height);
            if (Screen.AllScreens.Any(sc => IntersectsEnough(saved, sc.WorkingArea)))
            {
                Bounds = saved;
                if (_settings.Maximized)
                {
                    WindowState = FormWindowState.Maximized;
                }
                return;
            }
        }

        int width = Math.Min((int)Math.Round(1180f * s), (int)(work.Width * 0.92f));
        int height = Math.Min((int)Math.Round(780f * s), (int)(work.Height * 0.92f));
        width = Math.Max(Math.Min(width, work.Width), Math.Min(minW, work.Width));
        height = Math.Max(Math.Min(height, work.Height), Math.Min(minH, work.Height));
        int x = work.Left + (work.Width - width) / 2;
        int y = work.Top + (work.Height - height) / 2;
        Bounds = new Rectangle(x, y, width, height);
    }

    private static bool IntersectsEnough(Rectangle candidate, Rectangle work)
    {
        Rectangle overlap = Rectangle.Intersect(candidate, work);
        return overlap.Width >= 140 && overlap.Height >= 90;
    }

    private void LayoutWindow()
    {
        if (_titleBar is null || _editorView is null || _readerView is null)
        {
            return;
        }

        float s = DeviceDpi / 96f;
        int top = 0;
        if (!_isFullscreen)
        {
            int titleHeight = (int)Math.Round(50f * s);
            _titleBar.Visible = true;
            _titleBar.Bounds = new Rectangle(0, 0, Math.Max(0, ClientSize.Width), titleHeight);
            top = titleHeight;
        }
        else
        {
            _titleBar.Visible = false;
        }

        var content = new Rectangle(0, top, Math.Max(0, ClientSize.Width), Math.Max(0, ClientSize.Height - top));
        if (_editorView.Visible)
        {
            _editorView.Bounds = content;
        }
        if (_libraryView.Visible)
        {
            _libraryView.Bounds = content;
        }
        if (_readerView.Visible)
        {
            _readerView.Bounds = content;
        }
        _titleBar.BringToFront();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_titleBar is null || _editorView is null || _readerView is null)
        {
            return;
        }

        _titleBar.IsMaximized = WindowState == FormWindowState.Maximized;
        LayoutWindow();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (_titleBar is null || _editorView is null || _readerView is null)
        {
            return;
        }

        LayoutWindow();
        Invalidate(true);
    }

    private void UpdateTitle()
    {
        if (_titleBar is null)
        {
            return;
        }

        string subtitle;
        if (_libraryView.Visible)
        {
            int count = _library.Count;
            subtitle = count == 0 ? "Library" : $"Library  \u00b7  {count} saved";
        }
        else if (_readerView.Visible && !string.IsNullOrEmpty(_readingLabel))
        {
            subtitle = _readingLabel;
        }
        else
        {
            subtitle = _editorView.TitleLabel;
        }
        _titleBar.Subtitle = subtitle;
    }

    private void EditorView_StartRequested(object? sender, ReadingStartedEventArgs e)
    {
        BeginReading(e.Document, e.Label);
    }

    private void BeginReading(ReadingDocument document, string label)
    {
        // Starting a reading session saves the text (or refreshes the saved entry) before the first
        // sentence appears. A saved place is resumed unless the text was finished earlier.
        LibraryEntry entry = _library.SaveDocument(_editorView.Text, label, document);
        _currentEntryId = entry.Id;
        ReadingPosition resume = entry.Completed ? ReadingPosition.Start : entry.Position;
        _readingLabel = entry.Title;
        _editorView.Visible = false;
        _libraryView.Visible = false;
        _readerView.Visible = true;
        LayoutWindow();
        _readerView.StartDocument(document, resume);
        UpdateTitle();
        _readerView.FocusReader();
    }

    private void OpenLibraryEntry(LibraryEntry entry)
    {
        string? text = _library.LoadText(entry);
        if (string.IsNullOrEmpty(text))
        {
            // The text file vanished or could not be read: drop it from the view and refresh.
            _libraryView.SetEntries(_library.Snapshot());
            return;
        }

        ReadingDocument doc = TextSegmenter.Parse(text);
        if (doc.IsEmpty)
        {
            _libraryView.SetEntries(_library.Snapshot());
            return;
        }

        // Load into the editor too, so "Go to editor" shows this text rather than an empty card.
        _editorView.LoadDocument(text, entry.Title);
        BeginReading(doc, entry.Title);
    }

    private void RenameLibraryEntry(LibraryEntry entry)
    {
        using var dialog = new RenameDialog(entry.Title);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            _libraryView.FocusLibrary();
            return;
        }

        if (!_library.Rename(entry.Id, dialog.TitleText))
        {
            _libraryView.FocusLibrary();
            return;
        }

        string title = _library.Find(entry.Id)?.Title ?? dialog.TitleText;
        _editorView.SyncLibraryTitle(entry.Id, title);
        if (_currentEntryId == entry.Id)
        {
            _readingLabel = title;
        }

        _libraryView.SetEntries(_library.Snapshot());
        UpdateTitle();
        _libraryView.FocusLibrary();
    }

    private void RemoveLibraryEntry(LibraryEntry entry)
    {
        string message = $"Remove \u201c{entry.Title}\u201d from your library?\n\n" +
                         "The saved text and your place in it will be deleted from this PC.";
        DialogResult answer = MessageBox.Show(this, message, "VNViewer",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        _library.Remove(entry.Id);
        if (_currentEntryId == entry.Id)
        {
            _currentEntryId = null;
        }
        _libraryView.SetEntries(_library.Snapshot());
        _editorView.RefreshLibraryState();
        UpdateTitle();
    }

    private void ShowLibrary()
    {
        _readerView.Visible = false;
        _editorView.Visible = false;
        _readingLabel = null;
        _libraryView.Visible = true;
        _libraryView.SetEntries(_library.Snapshot());
        _libraryView.ResetScroll();
        LayoutWindow();
        UpdateTitle();
        _libraryView.FocusLibrary();
    }

    private void ReturnToEditorFromLibrary()
    {
        _libraryView.Visible = false;
        _editorView.Visible = true;
        LayoutWindow();
        UpdateTitle();
        _editorView.RefreshLibraryState();
        _editorView.FocusEditor();
    }

    private void ReturnToEditor()
    {
        _readerView.Visible = false;
        _editorView.Visible = true;
        _readingLabel = null;
        LayoutWindow();
        UpdateTitle();
        _editorView.RefreshLibraryState();
        _editorView.FocusEditor();
    }

    private void ToggleMaximize()
    {
        if (_isFullscreen)
        {
            return;
        }

        if (WindowState == FormWindowState.Maximized)
        {
            WindowState = FormWindowState.Normal;
        }
        else if (WindowState == FormWindowState.Normal)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _preFullscreenState = WindowState;
            _preFullscreenBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            Rectangle screenBounds = Screen.FromControl(this).Bounds;

            _isFullscreen = true;
            TopMost = true;
            WindowState = FormWindowState.Normal;
            Bounds = screenBounds;
            _readerView.IsFullscreen = true;
            LayoutWindow();
        }
        else
        {
            _isFullscreen = false;
            TopMost = false;
            _readerView.IsFullscreen = false;
            if (_preFullscreenState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                WindowState = FormWindowState.Normal;
                Bounds = _preFullscreenBounds;
            }
            LayoutWindow();
        }

        if (_readerView.Visible)
        {
            _readerView.FocusReader();
        }
        else if (_libraryView.Visible)
        {
            _libraryView.FocusLibrary();
        }
        else
        {
            _editorView.FocusEditor();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Alt | Keys.Enter))
        {
            ToggleFullscreen();
            return true;
        }

        if (keyData == Keys.F6)
        {
            Theme.Use(Theme.Current == ThemeMode.Light ? ThemeMode.Grey : ThemeMode.Light);
            return true;
        }

        if (keyData == Keys.Escape)
        {
            if (_isFullscreen)
            {
                ToggleFullscreen();
                return true;
            }
            if (!_libraryView.Visible)
            {
                // Esc always leads back to the library, whether reading or editing.
                ShowLibrary();
            }
            return true;
        }

        if (_editorView.Visible && keyData == (Keys.Control | Keys.Enter))
        {
            _editorView.StartFromKeyboard();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmNcHitTest && !_isFullscreen)
        {
            long lp = m.LParam.ToInt64();
            int screenX = unchecked((short)(lp & 0xFFFF));
            int screenY = unchecked((short)((lp >> 16) & 0xFFFF));
            Point p = PointToClient(new Point(screenX, screenY));

            if (WindowState == FormWindowState.Normal)
            {
                int grip = Math.Max(5, (int)Math.Round(7f * DeviceDpi / 96f));

                bool left = p.X >= 0 && p.X < grip;
                bool right = p.X < ClientSize.Width && p.X >= ClientSize.Width - grip;
                bool top = p.Y >= 0 && p.Y < grip;
                bool bottom = p.Y < ClientSize.Height && p.Y >= ClientSize.Height - grip;

                if (left || right || top || bottom)
                {
                    if (left && top) m.Result = (IntPtr)HtTopLeft;
                    else if (right && top) m.Result = (IntPtr)HtTopRight;
                    else if (left && bottom) m.Result = (IntPtr)HtBottomLeft;
                    else if (right && bottom) m.Result = (IntPtr)HtBottomRight;
                    else if (left) m.Result = (IntPtr)HtLeft;
                    else if (right) m.Result = (IntPtr)HtRight;
                    else if (top) m.Result = (IntPtr)HtTop;
                    else m.Result = (IntPtr)HtBottom;
                    return;
                }
            }

            // The custom title bar is transparent over its empty areas, so the form sees the hit test
            // there. Answering HTCAPTION lets Windows move, snap and maximise the window natively.
            if (_titleBar.Visible && p.Y >= 0 && p.Y < _titleBar.Height && p.X >= 0 && p.X < ClientSize.Width)
            {
                m.Result = (IntPtr)HtCaption;
                return;
            }
        }

        base.WndProc(ref m);

        if (m.Msg == WmGetMinMaxInfo && m.LParam != IntPtr.Zero)
        {
            MinMaxInfo info = Marshal.PtrToStructure<MinMaxInfo>(m.LParam);
            float s = DeviceDpi / 96f;
            info.MinTrackSize.X = (int)Math.Round(880f * s);
            info.MinTrackSize.Y = (int)Math.Round(640f * s);

            IntPtr monitor = MonitorFromWindow(Handle, 2);
            var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref monitorInfo))
            {
                info.MaxPosition.X = monitorInfo.Work.Left - monitorInfo.Monitor.Left;
                info.MaxPosition.Y = monitorInfo.Work.Top - monitorInfo.Monitor.Top;
                info.MaxSize.X = monitorInfo.Work.Right - monitorInfo.Work.Left;
                info.MaxSize.Y = monitorInfo.Work.Bottom - monitorInfo.Work.Top;
            }

            Marshal.StructureToPtr(info, m.LParam, false);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Theme.Changed -= OnThemeChanged;
        SaveSettings();
        base.OnFormClosing(e);
    }

    private void SaveSettings()
    {
        _settings.Theme = Theme.Current.ToString();
        string editorText = _editorView.Text;
        _settings.Draft = editorText.Length == 0 ? null : editorText;
        _settings.DraftLabel = _editorView.DocumentLabel;
        _settings.ReaderFontDip = _readerView.FontSizeDip;
        _settings.LastDirectory = _editorView.LastDirectory;

        Rectangle bounds;
        bool maximized;
        if (_isFullscreen)
        {
            bounds = _preFullscreenBounds;
            maximized = _preFullscreenState == FormWindowState.Maximized;
        }
        else if (WindowState == FormWindowState.Normal)
        {
            bounds = Bounds;
            maximized = false;
        }
        else
        {
            bounds = RestoreBounds;
            maximized = WindowState == FormWindowState.Maximized;
        }

        _settings.X = bounds.X;
        _settings.Y = bounds.Y;
        _settings.Width = bounds.Width;
        _settings.Height = bounds.Height;
        _settings.Maximized = maximized;
        _settings.Save();
    }
}
