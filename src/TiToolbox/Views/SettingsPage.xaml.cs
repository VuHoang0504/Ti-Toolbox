using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TiToolbox.Core.Accounts;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;
using TiToolbox.Services;

namespace TiToolbox.Views;

public sealed partial class SettingsPage : Page
{
    /// <summary>Theme names in the order of <see cref="AppTheme"/>.</summary>
    public static string[] ThemeNames => [Loc.T("Use Windows setting"), Loc.T("Light"), Loc.T("Dark")];

    public SettingsPage()
    {
        InitializeComponent();
        ThemeBox.ItemsSource = ThemeNames;
        ThemeBox.SelectedIndex = (int)App.Session.Theme;
        // Each language is written in itself, so people can find their way back.
        LanguageBox.ItemsSource = new[] { Loc.T("Use Windows setting"), "English", "Tiếng Việt", "简体中文" };
        LanguageBox.SelectedIndex = (int)App.Session.Language;
        AboutCard.Description = Loc.F("Version {0}", typeof(App).Assembly.GetName().Version?.ToString(3) ?? "");
    }

    private async void OnThemeChanged(object sender, SelectionChangedEventArgs e) =>
        await App.Session.SetThemeAsync((AppTheme)ThemeBox.SelectedIndex);

    private async void OnLanguageChanged(object sender, SelectionChangedEventArgs e) =>
        await App.Session.SetLanguageAsync((AppLanguage)LanguageBox.SelectedIndex);

    private async void OnOpenData(object? sender, EventArgs e)
    {
        Directory.CreateDirectory(AppPaths.Data);
        await Launcher.OpenAsync(AppPaths.Data);
    }
}
