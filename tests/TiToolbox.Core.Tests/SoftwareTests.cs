using System.Text.Json;
using TiToolbox.Core.Software;

namespace TiToolbox.Core.Tests;

public sealed class SoftwareTests
{
    [Fact]
    public void Shipped_catalog_is_valid()
    {
        IReadOnlyList<SoftwareApp> apps = SoftwareCatalog.Load(Path.Combine(AppContext.BaseDirectory, "software.json"));
        Assert.NotEmpty(apps);
        Assert.Equal(apps.Count, apps.Select(a => a.Id).Distinct().Count());
        Assert.Equal(apps.Count, apps.Select(a => a.Name).Distinct().Count());
        Assert.Equal(SoftwareCatalog.Categories, apps.Select(a => a.Category).Distinct());
    }

    [Fact]
    public void Every_logo_is_there_and_used()
    {
        string folder = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src", "TiToolbox", "Assets");
        IEnumerable<string> named = SoftwareCatalog.Load(Path.Combine(folder, "software.json")).Where(a => a.Icon is not null).Select(a => a.Icon + ".png").Distinct();
        Assert.Equal(named.Order(StringComparer.Ordinal), Directory.GetFiles(Path.Combine(folder, "Apps"), "*.png").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
    }

    private static string ThisFile([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file;

    [Fact]
    public void Unknown_categories_are_refused() =>
        Assert.Throws<JsonException>(() => SoftwareCatalog.Parse("""[{ "name": "X", "id": "X.Y", "category": "Other" }]"""));

    [Fact]
    public void Install_folder_is_passed_on_with_its_variables_filled_in()
    {
        SoftwareApp app = new() { Name = "X", Id = "X.Y", Location = @"%SystemRoot%\My App" };
        Assert.Equal(["--location", Environment.GetEnvironmentVariable("SystemRoot") + @"\My App"], WingetService.InstallArguments(app)[^2..]);
        Assert.DoesNotContain("--location", WingetService.InstallArguments(app with { Location = null }));
    }

    [Fact]
    public void Apps_are_found_by_id_or_installed_name()
    {
        SoftwareApp app = new() { Name = "Riot Client", Id = "RiotGames.Valorant.AP", Detect = "Riot Client" };
        Assert.True(WingetService.IsInstalled(app, new HashSet<string>(), ["riot client "]));
        Assert.True(WingetService.IsInstalled(app, new HashSet<string> { "RiotGames.Valorant.AP" }, []));
        Assert.False(WingetService.IsInstalled(app, new HashSet<string>(), ["Not Riot Client"]));
        Assert.False(WingetService.IsInstalled(app with { Detect = null }, new HashSet<string>(), ["Riot Client"]));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("  CODE ", true)]
    [InlineData("visual studio code", true)]
    [InlineData("visual chrome", false)]
    public void Search_needs_every_word(string query, bool expected) =>
        Assert.Equal(expected, new SoftwareApp { Name = "Visual Code", Id = "Microsoft.VisualStudioCode" }.Matches(query));

    [Fact]
    public void Search_ignores_store_ids() =>
        Assert.False(new SoftwareApp { Name = "NVIDIA App", Id = "XP8CLZL93F5Z4P", Source = "msstore" }.Matches("xp8"));

    [Theory]
    [InlineData("a b")]
    [InlineData("a\\\" & calc")]
    [InlineData("--help")]
    public void Unsafe_ids_are_refused(string id) =>
        Assert.Throws<JsonException>(() => SoftwareCatalog.Parse($$"""[{ "name": "X", "id": "{{id}}" }]"""));

    [Fact]
    public void Export_lists_installed_ids()
    {
        IReadOnlySet<string> ids = WingetService.ParseExport("""
            { "Sources": [ { "Packages": [ { "PackageIdentifier": "Git.Git" } ] }, { "Packages": [ { "PackageIdentifier": "7zip.7zip" } ] } ] }
            """);
        Assert.Equal(2, ids.Count);
        Assert.Contains("git.git", ids);
    }

    [Theory]
    [InlineData(0, InstallOutcome.Installed)]
    [InlineData(-1978335189, InstallOutcome.AlreadyInstalled)]
    [InlineData(-1978335215, InstallOutcome.Failed)]
    [InlineData(1, InstallOutcome.Failed)]
    public void Exit_codes_are_explained(int code, InstallOutcome expected) =>
        Assert.Equal(expected, WingetService.Describe(code).Outcome);
}
