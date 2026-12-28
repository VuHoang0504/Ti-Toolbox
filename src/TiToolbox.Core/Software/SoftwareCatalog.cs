using System.Text.Json;
using TiToolbox.Core.Language;

namespace TiToolbox.Core.Software;

/// <summary>An app from Assets\software.json.</summary>
public sealed record SoftwareApp
{
    public required string Name { get; init; }
    public required string Id { get; init; }
    public string Source { get; init; } = "winget";

    /// <summary>One of <see cref="SoftwareCatalog.Categories"/>.</summary>
    public string Category { get; init; } = "Utilities";

    public string? Icon { get; init; }

    /// <summary>Tile behind the logo, for logos that need one, or behind the first letter.</summary>
    public string? Color { get; init; }

    /// <summary>A short line under the name.</summary>
    public string? Note { get; init; }

    /// <summary>Start of the name in Windows' installed apps, for apps winget can't match to this id.</summary>
    public string? Detect { get; init; }

    /// <summary>Shows the app's own installer, for the ones where people have to choose something.</summary>
    public bool Interactive { get; init; }

    /// <summary>winget only copies this installer to the PC, so it has to be started afterwards.</summary>
    public bool RunDownload { get; init; }

    /// <summary>Folder for the few installers that refuse to choose one. May hold variables such as %ProgramFiles%.</summary>
    public string? Location { get; init; }

    /// <summary>True when every typed word is in the name or winget id, so "visual studio code" finds Visual Code.</summary>
    public bool Matches(string query)
    {
        // Store ids are random letters and would match by accident.
        string text = Source == "winget" ? $"{Name} {Id}" : Name;
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .All(word => Loc.Contains(text, word));
    }

    /// <summary>The installer refuses administrator rights, as Spotify's does.</summary>
    public bool RunAsUser { get; init; }
}

public static class SoftwareCatalog
{
    /// <summary>In the order the Software page shows them.</summary>
    public static IReadOnlyList<string> Categories { get; } =
        ["Browsers", "Communications", "Development", "Document", "Games", "Microsoft Tools", "Multimedia Tools", "Pro Tools", "Selfhosted Tools", "Utilities"];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static IReadOnlyList<SoftwareApp> Load(string path) => Parse(File.ReadAllText(path));

    public static IReadOnlyList<SoftwareApp> Parse(string json)
    {
        List<SoftwareApp> apps = JsonSerializer.Deserialize<List<SoftwareApp>>(json, Options) ?? [];
        foreach (SoftwareApp app in apps)
        {
            // Ids reach a command line, so only the characters winget ids use are accepted.
            if (app.Id.Length == 0 || !app.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '+') || app.Id[0] == '-')
                throw new JsonException($"\"{app.Id}\" is not a valid winget id.");
            if (app.Source is not ("winget" or "msstore"))
                throw new JsonException($"{app.Name}: source must be winget or msstore.");
            if (!Categories.Contains(app.Category))
                throw new JsonException($"{app.Name}: \"{app.Category}\" is not a category.");
        }
        return apps;
    }
}
