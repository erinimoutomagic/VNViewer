using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SentenceFlow;

/// <summary>
/// Where the reader left a document: the latest revealed sentence, or the end of the text.
/// SentencesDone counts every revealed sentence so far, so progress is known without reparsing.
/// </summary>
internal readonly record struct ReadingPosition(int ParagraphIndex, int SentenceIndex, int SentencesDone,
    bool Completed, int PageStart = -1)
{
    public static readonly ReadingPosition Start = new(0, 0, 0, false);

    /// <summary>True when there is a real place to continue from (anything other than the very first sentence).</summary>
    public bool HasProgress => Completed || ParagraphIndex > 0 || SentenceIndex > 0;
}

/// <summary>One saved text or book in the library, with the place the reader last reached.</summary>
internal sealed class LibraryEntry
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int Paragraphs { get; set; }
    public int Sentences { get; set; }
    public int ParagraphIndex { get; set; }
    public int SentenceIndex { get; set; }
    public int SentencesDone { get; set; }
    public bool Completed { get; set; }
    public int PageStart { get; set; } = -1;
    public string? SourcePath { get; set; }
    public DateTime UpdatedUtc { get; set; }

    [JsonIgnore]
    public ReadingPosition Position => new(ParagraphIndex, SentenceIndex, SentencesDone, Completed, PageStart);
}

internal sealed class LibraryIndex
{
    public int Version { get; set; } = 1;
    public List<LibraryEntry> Entries { get; set; } = new();
}

/// <summary>
/// A small local library of texts and books. The index (titles and reading places) lives in a tiny
/// JSON file; each text is one plain UTF-8 file next to it, so a whole library is easy to inspect,
/// back up or delete. Everything is stored under %LOCALAPPDATA%\VNViewer\Library.
/// </summary>
internal sealed class Library
{
    private const int TitleLimit = 52;
    public const int RenameLimit = 80;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    private readonly LibraryIndex _index = new();
    private readonly Dictionary<string, LibraryEntry> _byId = new(StringComparer.Ordinal);

    public Library(string? folderPath = null)
    {
        FolderPath = folderPath ?? Path.Combine(AppSettings.FolderPath, "Library");
        Load();
    }

    public string FolderPath { get; }

    public string IndexPath => Path.Combine(FolderPath, "library.json");

    /// <summary>Saved texts, most recently read first.</summary>
    public IReadOnlyList<LibraryEntry> Entries => _index.Entries;

    public int Count => _index.Entries.Count;

    /// <summary>Stable identity for a text: the first 16 hex characters of its SHA-256 hash.</summary>
    public static string ComputeId(string text)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    /// <summary>Turns the opening words of a text into a short, readable title when none was given.</summary>
    public static string DeriveTitle(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "Untitled text";
        }

        string flat = Whitespace.Replace(text, " ").Trim();
        if (flat.Length <= TitleLimit)
        {
            return flat;
        }

        int cut = flat.LastIndexOf(' ', TitleLimit - 1);
        if (cut < TitleLimit / 3)
        {
            cut = TitleLimit;
        }
        return flat[..cut].TrimEnd(' ', ',', ';', ':', '-', '\u2013', '\u2014') + "\u2026";
    }

    /// <summary>Cleans a user-entered title: single line, no run-on spaces, trimmed and length-capped.</summary>
    public static string CleanTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        string flat = Whitespace.Replace(title, " ").Trim();
        if (flat.Length <= RenameLimit)
        {
            return flat;
        }
        return flat[..RenameLimit].TrimEnd();
    }

    /// <summary>Gives a saved text a new name. Returns false when the text is gone or the name is empty.</summary>
    public bool Rename(string id, string? newTitle)
    {
        if (!_byId.TryGetValue(id, out LibraryEntry? entry))
        {
            return false;
        }

        string title = CleanTitle(newTitle);
        if (title.Length == 0)
        {
            return false;
        }
        if (string.Equals(entry.Title, title, StringComparison.Ordinal))
        {
            return true;
        }

        entry.Title = title;
        SaveIndex();
        return true;
    }

    public string TextPath(string id) => Path.Combine(FolderPath, id + ".txt");

    public LibraryEntry? Find(string id) => _byId.TryGetValue(id, out LibraryEntry? entry) ? entry : null;

    /// <summary>The saved reading place for this exact text, or null when it is not in the library.</summary>
    public ReadingPosition? SavedPosition(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        LibraryEntry? entry = Find(ComputeId(text));
        return entry?.Position;
    }

    /// <summary>
    /// Adds a text to the library or refreshes the details of the one already saved under the same
    /// content. An existing reading place is never reset here.
    /// </summary>
    public LibraryEntry SaveDocument(string text, string? label, ReadingDocument document)
    {
        string id = ComputeId(text);
        string title = string.IsNullOrWhiteSpace(label) ? DeriveTitle(text) : label.Trim();
        string path = TextPath(id);

        if (_byId.TryGetValue(id, out LibraryEntry? existing))
        {
            bool dirty = false;
            if (existing.Title != title)
            {
                existing.Title = title;
                dirty = true;
            }
            if (existing.Paragraphs != document.Paragraphs.Count || existing.Sentences != document.TotalSentences)
            {
                existing.Paragraphs = document.Paragraphs.Count;
                existing.Sentences = document.TotalSentences;
                dirty = true;
            }
            if (!File.Exists(path))
            {
                WriteTextFile(id, text);
            }
            if (dirty)
            {
                SaveIndex();
            }
            return existing;
        }

        var entry = new LibraryEntry
        {
            Id = id,
            Title = title,
            Paragraphs = document.Paragraphs.Count,
            Sentences = document.TotalSentences,
            UpdatedUtc = DateTime.UtcNow
        };

        WriteTextFile(id, text);
        _index.Entries.Insert(0, entry);
        _byId[id] = entry;
        SaveIndex();
        return entry;
    }

    public string? LoadText(LibraryEntry entry)
    {
        try
        {
            string path = TextPath(entry.Id);
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Remembers where the reader is in a saved text and makes it the most recent entry.</summary>
    public void UpdatePosition(string id, ReadingPosition position)
    {
        if (!_byId.TryGetValue(id, out LibraryEntry? entry))
        {
            return;
        }

        bool same = entry.ParagraphIndex == position.ParagraphIndex &&
                    entry.SentenceIndex == position.SentenceIndex &&
                    entry.SentencesDone == position.SentencesDone &&
                    entry.Completed == position.Completed &&
                    entry.PageStart == position.PageStart;
        if (same)
        {
            return;
        }

        entry.ParagraphIndex = position.ParagraphIndex;
        entry.SentenceIndex = position.SentenceIndex;
        entry.SentencesDone = position.SentencesDone;
        entry.Completed = position.Completed;
        entry.PageStart = position.PageStart;
        entry.UpdatedUtc = DateTime.UtcNow;

        int index = _index.Entries.IndexOf(entry);
        if (index > 0)
        {
            _index.Entries.RemoveAt(index);
            _index.Entries.Insert(0, entry);
        }

        SaveIndex();
    }

    public bool Remove(string id)
    {
        if (!_byId.Remove(id, out LibraryEntry? entry))
        {
            return false;
        }

        _index.Entries.Remove(entry);
        try
        {
            string path = TextPath(id);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The entry is gone from the index either way; a stray text file is harmless.
        }

        SaveIndex();
        return true;
    }

    /// <summary>Copies the entry references so callers can iterate safely while positions update.</summary>
    public IReadOnlyList<LibraryEntry> Snapshot() => _index.Entries.ToArray();

    private void Load()
    {
        _index.Entries.Clear();
        _byId.Clear();

        try
        {
            if (!File.Exists(IndexPath))
            {
                return;
            }

            LibraryIndex? loaded = JsonSerializer.Deserialize<LibraryIndex>(File.ReadAllText(IndexPath));
            if (loaded?.Entries == null)
            {
                return;
            }

            foreach (LibraryEntry entry in loaded.Entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || entry.Id.Length != 16 ||
                    !entry.Id.All(Uri.IsHexDigit) || _byId.ContainsKey(entry.Id))
                {
                    continue;
                }
                if (!File.Exists(TextPath(entry.Id)))
                {
                    continue; // a missing text file means there is nothing to resume
                }

                entry.Title = string.IsNullOrWhiteSpace(entry.Title) ? "Untitled text" : entry.Title;
                _index.Entries.Add(entry);
                _byId[entry.Id] = entry;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A corrupt or unreadable index should never stop the app from opening.
            _index.Entries.Clear();
            _byId.Clear();
        }
    }

    private void WriteTextFile(string id, string text)
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            File.WriteAllText(TextPath(id), text, new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // If the text cannot be written the library simply will not offer it after a restart.
        }
    }

    private void SaveIndex()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            string temp = IndexPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_index, JsonOptions));
            File.Move(temp, IndexPath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Positions are a convenience; ignore write failures.
        }
    }
}
