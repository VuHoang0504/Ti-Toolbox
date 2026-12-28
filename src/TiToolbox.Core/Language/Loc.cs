using System.Globalization;
using System.Text.Json;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Language;

public enum AppLanguage { System, English, Vietnamese, Chinese }

/// <summary>
/// The text shown to people. Code uses the English text itself, and Assets\Languages has a
/// file per language that maps it to a translation. Text without one stays in English.
/// </summary>
public static class Loc
{
    private static IReadOnlyDictionary<string, string> _texts = new Dictionary<string, string>();

    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "Assets", "Languages");

    /// <summary>Tag of the language in use: en, vi or zh-Hans.</summary>
    public static string Tag { get; private set; } = "en";

    /// <summary>Switches the language. Returns false when it was already in use.</summary>
    public static bool Use(AppLanguage language)
    {
        string tag = TagOf(language, CultureInfo.CurrentUICulture);
        if (tag == Tag) return false;
        _texts = tag == "en" ? new Dictionary<string, string>() : Load(tag);
        Tag = tag;
        return true;
    }

    public static string TagOf(AppLanguage language, CultureInfo windows) => language switch
    {
        AppLanguage.English => "en",
        AppLanguage.Vietnamese => "vi",
        AppLanguage.Chinese => "zh-Hans",
        _ => windows.TwoLetterISOLanguageName switch { "vi" => "vi", "zh" => "zh-Hans", _ => "en" },
    };

    public static string T(string english) => _texts.GetValueOrDefault(english, english);

    /// <summary>Translates a text with {0} places and fills them in.</summary>
    public static string F(string english, params object[] values) => string.Format(CultureInfo.CurrentCulture, T(english), values);

    /// <summary>Finds a typed word, ignoring case and accents, so "ung dung" finds "ứng dụng".</summary>
    public static bool Contains(string text, string word) => CultureInfo.InvariantCulture.CompareInfo.IndexOf(
        Plain(text), Plain(word), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    // Đ is a letter of its own rather than a D with an accent.
    private static string Plain(string text) => text.Replace('đ', 'd').Replace('Đ', 'D');

    private static Dictionary<string, string> Load(string tag)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Folder, tag + ".json"))) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Error($"The {tag} language file could not be loaded", ex);
            return [];
        }
    }
}

/// <summary>A text that is translated when it is shown, so it follows a later language change.</summary>
public sealed record LocText(string English, params object[] Values)
{
    public override string ToString() => Values.Length == 0 ? Loc.T(English) : Loc.F(English, Values);
}
