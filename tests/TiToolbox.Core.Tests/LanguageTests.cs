using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using TiToolbox.Core.Language;
using TiToolbox.Core.Software;
using TiToolbox.Core.Tweaks;

namespace TiToolbox.Core.Tests;

public sealed partial class LanguageTests
{
    private static string Source([CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src"));

    private static Dictionary<string, string> Read(string tag) => JsonSerializer.Deserialize<Dictionary<string, string>>(
        File.ReadAllText(Path.Combine(Source(), "TiToolbox", "Assets", "Languages", tag + ".json")))!;

    /// <summary>Every text the app can show: in code, in XAML, and in the lists.</summary>
    private static HashSet<string> Used()
    {
        HashSet<string> texts = [];
        foreach (string file in Directory.EnumerateFiles(Source(), "*.*", SearchOption.AllDirectories))
        {
            if (file.Contains(@"\obj\") || file.Contains(@"\bin\")) continue;
            Regex? pattern = Path.GetExtension(file) switch { ".cs" => InCode(), ".xaml" => InXaml(), _ => null };
            if (pattern is null) continue;
            string content = File.ReadAllText(file);
            if (Path.GetFileName(file) is "SettingsLinks.cs" or "ConfigPage.xaml.cs")
            {
                foreach (Match match in InLists().Matches(content))
                {
                    texts.Add(match.Groups[1].Value);
                    if (!match.Groups[2].Value.StartsWith("ms-settings:")) texts.Add(match.Groups[2].Value);
                }
            }
            foreach (Match match in pattern.Matches(content)) texts.Add(match.Groups[1].Value.Replace("\\\"", "\""));
        }
        foreach (Tweak tweak in TweakCatalog.All)
        {
            texts.Add(tweak.Name);
            texts.Add(tweak.Description);
            if (tweak.Choices is var (on, off)) texts.UnionWith([on, off]);
            if (tweak.OffWarning is string warning) texts.Add(warning);
        }
        texts.UnionWith(SoftwareCatalog.Categories);
        texts.Add("All");
        foreach (SoftwareApp app in SoftwareCatalog.Load(Path.Combine(Source(), "TiToolbox", "Assets", "software.json")))
        {
            if (app.Note is string note) texts.Add(note);
        }
        return texts;
    }

    [Theory]
    [InlineData("vi")]
    [InlineData("zh-Hans")]
    public void Every_text_is_translated(string tag)
    {
        Dictionary<string, string> translated = Read(tag);
        HashSet<string> used = Used();
        Assert.True(used.Count > 150, $"Only {used.Count} texts were found.");
        Assert.Empty(used.Except(translated.Keys));
        Assert.Empty(translated.Keys.Except(used));
        Assert.DoesNotContain(translated.Values, string.IsNullOrWhiteSpace);
        foreach ((string english, string text) in translated)
            Assert.Equal(Places().Matches(english).Select(m => m.Value).Order(), Places().Matches(text).Select(m => m.Value).Order());
    }

    [Theory]
    [InlineData("vi-VN", "vi")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("fr-FR", "en")]
    public void Windows_language_is_followed(string windows, string expected)
    {
        Assert.Equal(expected, Loc.TagOf(AppLanguage.System, CultureInfo.GetCultureInfo(windows)));
        Assert.Equal("en", Loc.TagOf(AppLanguage.English, CultureInfo.GetCultureInfo(windows)));
    }

    [Theory]
    [InlineData("Ứng dụng đã cài đặt", "ung dung", true)]
    [InlineData("Ứng dụng đã cài đặt", "cai dat", true)]
    [InlineData("Đăng xuất", "dang", true)]
    [InlineData("任务栏", "任务", true)]
    [InlineData("Taskbar", "sound", false)]
    public void Search_ignores_case_and_accents(string text, string word, bool expected) =>
        Assert.Equal(expected, Loc.Contains(text, word));

    [GeneratedRegex("(?:Loc\\.[TF]\\(|new LocText\\(|LocText> summary = \\[new\\()\"((?:[^\"\\\\]|\\\\.)*[A-Za-z](?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex InCode();
    [GeneratedRegex("new\\(\"([^\"]+)\", \"([^\"]+)\"")]
    private static partial Regex InLists();
    [GeneratedRegex(@"\{services:T Key='([^']*)'\}")]
    private static partial Regex InXaml();
    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Places();
}
