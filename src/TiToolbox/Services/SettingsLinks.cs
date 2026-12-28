using TiToolbox.Core.Language;

namespace TiToolbox.Services;

/// <summary>A page of the Windows Settings app.</summary>
public sealed record SettingsLink(string EnglishName, string Address, string Glyph)
{
    public string Name => Loc.T(EnglishName);
}

public static class SettingsLinks
{
    public static SettingsLink[] All { get; } =
    [
        new("Activation", "ms-settings:activation", "\uE73E"),
        new("Color personalization", "ms-settings:colors", "\uE790"),
        new("Date and time", "ms-settings:dateandtime", "\uE787"),
        new("Default apps", "ms-settings:defaultapps", "\uECAA"),
        new("Default graphics settings", "ms-settings:display-advancedgraphics", "\uE7F4"),
        new("Language and region", "ms-settings:regionlanguage", "\uF2B7"),
        new("Privacy", "ms-settings:privacy", "\uE72E"),
        new("Regional formats", "ms-settings:regionformatting", "\uE774"),
        new("Taskbar", "ms-settings:taskbar", "\uE90E"),
        new("Windows Update", "ms-settings:windowsupdate", "\uE895"),
        new("Installed apps", "ms-settings:appsfeatures", "\uE71D"),
        new("Display", "ms-settings:display", "\uE7F8"),
        new("Sound", "ms-settings:sound", "\uE767"),
        new("Network and internet", "ms-settings:network", "\uE968"),
        new("Bluetooth and devices", "ms-settings:bluetooth", "\uE702"),
        new("Power", "ms-settings:powersleep", "\uE7E8"),
        new("Storage", "ms-settings:storagesense", "\uEDA2"),
        new("About this PC", "ms-settings:about", "\uE946"),
    ];
}
