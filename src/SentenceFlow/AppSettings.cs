using System.Text.Json;

namespace SentenceFlow;

/// <summary>Small local settings file: draft text, font size, window placement and last folder.</summary>
internal sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Theme { get; set; } = nameof(ThemeMode.Grey);
    public string? Draft { get; set; }
    public string? DraftLabel { get; set; }
    public float ReaderFontDip { get; set; } = 40f;
    public int? X { get; set; }
    public int? Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }
    public string? LastDirectory { get; set; }

    public static string FolderPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VNViewer");

    public static string FilePath => Path.Combine(FolderPath, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (loaded != null)
                {
                    loaded.ReaderFontDip = Math.Clamp(loaded.ReaderFontDip, 26f, 68f);
                    return loaded;
                }
            }
        }
        catch
        {
            // A corrupt or unreadable settings file should never stop the app from opening.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(temp, FilePath, true);
        }
        catch
        {
            // Settings are a convenience; ignore write failures.
        }
    }
}
