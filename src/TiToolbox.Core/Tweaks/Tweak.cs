namespace TiToolbox.Core.Tweaks;

public enum AfterChange { None, Explorer, SignOut, Restart }

public enum TweakGroup { General, AiFeatures, FileSharing, WindowsUpdate, Interface, StartMenu, ContextMenu, FileExplorer }

/// <summary>A feature the user can switch on or off.</summary>
public sealed record Tweak(string Key, string Name, string Description, TweakGroup Group, params TweakOperation[] Operations)
{
    /// <summary>Shown for confirmation before the feature is turned off.</summary>
    public string? OffWarning { get; init; }

    /// <summary>Names for on and off when the feature is a choice rather than a switch.</summary>
    public (string On, string Off)? Choices { get; init; }

    public AfterChange After { get; init; }

    public bool RequiresAdmin => Operations.Any(o => o.RequiresAdmin);
}
