(This readme is ai generated)
<img width="2038" height="1345" alt="image" src="https://github.com/user-attachments/assets/5b359326-c893-4518-8419-4ae89e5854bd" />
<img width="2031" height="1351" alt="image" src="https://github.com/user-attachments/assets/ef24d9cd-8673-4ac3-bbc4-12aa55a4f51f" />

# VNViewer

A calm, lightweight Windows 11 reader that reveals text one sentence at a time, like a visual novel.
Each new sentence joins the current paragraph as continuous book-style prose without moving or
recolouring the lines already on screen. Paragraphs keep accumulating on the page until it is about
two thirds full; the next press then clears the page and starts a fresh one with the next paragraph.
A paragraph far longer than a page, such as a film script pasted as one continuous line, is flowed
into page-sized paragraphs at sentence boundaries so the text never runs off the bottom of the page.

## Run

Build output: `dist\VNViewer.exe` (framework-dependent single file, ~8 MB; needs the
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)).

Rebuild with `.\build.ps1` (runs the tests, then publishes to `dist`).

## Using it

- The app always opens on the **Library** screen, which is the home base: `Esc` from the reader or
  the editor returns to it, and **Go to editor** takes you to the editor to paste or open a new text.
- Paste or type text in the editor, or open a `.txt` file. The card shows a blinking typing caret
  whenever it is ready for input. You can also pass a `.txt` file path on the command line to load
  it into the editor (the library is still shown first).
- **Ctrl + Enter** or **Start reading** begins the reader. Click anywhere (or use the keys below) for the next sentence.
- Paragraphs are separated by blank lines; if there are none, each line becomes a paragraph. A
  single unbroken block longer than a page (over about 900 characters) is automatically flowed into
  page-sized paragraphs at sentence boundaries, and an exceptionally long sentence is broken at
  word boundaries, so long scripts and unpunctuated blocks always stay on the page.
- Themes: **Grey** (default) uses a grey page with white text and black UI highlights; **White** is
  strictly monochrome, with a white page and black text and controls. Switch with the title bar's
  **[ White | Grey ]** buttons or `F6`; the choice is remembered.
- While reading, a small bar at the top shows progress through the whole text. If the text declares
  chapters (short headings such as `Chapter 1`, `Chapter IV`, `Chapter One`, `Chapter 3: Title`,
  `Prologue`, `Epilogue` or `Interlude`), a second bar shows progress through the chapters.
- **Alt + Enter** (or the title bar's maximise button) gives a clean full-screen reading view: the
  window frame, text-size buttons, **Edit text** button and key hints disappear, and the progress bars
  move to the top-left corner of the screen. **Esc** or **Alt + Enter** returns to the window;
  another **Esc** returns to the Library.
- Drag the window by its title bar; double-click the title bar to maximise or restore.

### Reader controls

| Input | Action |
| --- | --- |
| Click, `Space`, `Enter`, `→`, `↓`, `Page Down` | Next sentence (or next paragraph) |
| `←`, `Backspace`, `↑`, `Page Up` | Previous sentence (or previous paragraph) |
| `+` / `-` | Larger / smaller text |
| `Alt + Enter` | Toggle full screen |
| `F6` | Switch White / Grey theme |
| `Esc` | Exit full screen, or return to the Library |

## Library (save & resume)

- Starting any text saves it on this PC automatically, along with your place in it.
- The editor's **Library** button lists saved texts and shows each one's progress.
- Click a saved text to continue exactly where you left off, mid-paragraph or mid-sentence.
- **Rename** gives a saved text your own name (up to 80 characters); the new name is saved right
  away and follows the text into the reader, editor and library.
- Finished texts can be reopened with **Read again**; **Remove** deletes a text and its place after confirmation.
- While reading, `Esc` returns to the Library rather than the editor.
- Stored in `%LOCALAPPDATA%\VNViewer\Library\` (`library.json` + one `.txt` per text).
  App settings (`settings.json`) and the bundled font live in `%LOCALAPPDATA%\VNViewer\` too.

## Font

The whole app uses **Sazanami Gothic** (7.5 MB TTF) bundled inside the exe and extracted on first run to
`%LOCALAPPDATA%\VNViewer\Fonts\`. No installation or admin rights needed. Sazanami Gothic is
distributed under the BSD-3-Clause / SUSE public license.

## Project layout

- `src\SentenceFlow\` - WinForms app (`Controls\ReaderView*.cs`, `EditorView.cs`, `LibraryView.cs`, `RenameDialog.cs`, `Library.cs`, `TextSegmenter.cs`, `Theme.cs`, `AppFonts.cs`, ...)
- `tests\SentenceFlow.Tests\` - console test runner for sentence segmentation, long-paragraph flow and chapter detection
- `tools\GenerateIcon.ps1` - icon generator script (black tile, white "VNV")
- `build.ps1` - test + publish script
