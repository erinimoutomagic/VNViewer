using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SentenceFlow;

/// <summary>
/// Loads the bundled Sazanami Gothic typeface. The font travels inside the executable as a resource;
/// on first use it is copied once to %LOCALAPPDATA%\VNViewer\Fonts, registered with GDI+ through a
/// private font collection and with GDI (for the native text box) through AddFontResourceEx.
/// Nothing is installed system-wide and no administrator rights are needed.
/// </summary>
internal static class AppFonts
{
    public const string FamilyName = "Sazanami Gothic";

    private const string ResourceName = "SentenceFlow.sazanami-gothic.ttf";
    private const string FileName = "sazanami-gothic.ttf";
    private const uint FrPrivate = 0x10;

    private static PrivateFontCollection? _collection;
    private static FontFamily? _family;
    private static bool _attempted;

    /// <summary>The loaded private font family, or null when the bundled font could not be used.</summary>
    public static FontFamily? Family
    {
        get
        {
            EnsureLoaded();
            return _family;
        }
    }

    public static string FolderPath => Path.Combine(AppSettings.FolderPath, "Fonts");

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int AddFontResourceEx(string name, uint fl, IntPtr pdv);

    public static void EnsureLoaded()
    {
        if (_attempted)
        {
            return;
        }
        _attempted = true;

        try
        {
            string? path = ExtractFont();
            if (path == null)
            {
                return;
            }

            // Makes the face visible to GDI as well, so native controls such as the text box can use it.
            AddFontResourceEx(path, FrPrivate, IntPtr.Zero);

            var collection = new PrivateFontCollection();
            collection.AddFontFile(path);
            FontFamily? family = collection.Families.FirstOrDefault(f =>
                string.Equals(f.Name, FamilyName, StringComparison.OrdinalIgnoreCase));
            family ??= collection.Families.FirstOrDefault();
            if (family == null)
            {
                collection.Dispose();
                return;
            }

            _collection = collection;
            _family = family;
        }
        catch
        {
            // If anything goes wrong the theme falls back to the standard Windows faces.
            _family = null;
        }
    }

    private static string? ExtractFont()
    {
        Assembly assembly = typeof(AppFonts).Assembly;
        using Stream? resource = assembly.GetManifestResourceStream(ResourceName);
        if (resource == null)
        {
            return null;
        }

        string path = Path.Combine(FolderPath, FileName);
        var existing = new FileInfo(path);
        if (existing.Exists && existing.Length == resource.Length)
        {
            return path;
        }

        Directory.CreateDirectory(FolderPath);
        string temp = path + ".tmp";
        using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            resource.CopyTo(output);
        }
        File.Move(temp, path, true);
        return path;
    }
}
