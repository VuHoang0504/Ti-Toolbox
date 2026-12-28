using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;
using TiToolbox.Services;

namespace TiToolbox.Views;

public sealed partial class SoftwarePage : Page
{
    private enum View { Default, NameAscending, NameDescending, Installed }

    // Kept while other pages are open.
    private static View _view;
    private static bool _favoritesOnly;

    private readonly ObservableCollection<SoftwareItem> _shown = [];

    public SoftwareInstaller Installer => App.Software;

    public SoftwarePage()
    {
        InitializeComponent();
        CatalogNotice.Visibility = Installer.CatalogError is null ? Visibility.Collapsed : Visibility.Visible;
        CatalogNotice.Message = Installer.CatalogError ?? "";
        AppList.ItemsSource = _shown;
    }

    public bool Not(bool value) => !value;
    public string InstallLabel(int count) => count == 0 ? Loc.T("Install") : Loc.F("Install ({0})", count);
    public string StopLabel(bool stopping) => stopping ? Loc.T("Stopping after this app") : Loc.T("Stop after this app");

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is SoftwareItem item)
        {
            // A filter could hide the app that was searched for.
            _view = View.Default;
            _favoritesOnly = false;
            Loaded += (_, _) => PageHelper.ShowItem(AppList, item);
        }
        if (App.Session.Profile is null) _favoritesOnly = false;
        ShowFavorites();
        FavoritesButton.IsChecked = _favoritesOnly;
        ViewBox.ItemsSource = new[] { Loc.T("Default order"), Loc.T("Name: A to Z"), Loc.T("Name: Z to A"), Loc.T("Installed apps only") };
        ViewBox.SelectedIndex = (int)_view;
        ShowApps();
        Installer.PropertyChanged += OnInstallerChanged;
        App.Session.Synced += OnSynced;
        await Installer.CheckAsync();
    }

    // The bindings listen to the installer, which outlives this page.
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        Bindings.StopTracking();
        Installer.PropertyChanged -= OnInstallerChanged;
        App.Session.Synced -= OnSynced;
    }

    private void ShowFavorites()
    {
        foreach (SoftwareItem app in Installer.Items) app.IsFavorite = App.Session.IsFavorite(app.App.Id);
    }

    private void OnSynced()
    {
        string[] Marked() => [.. Installer.Items.Where(i => i.IsFavorite).Select(i => i.App.Id)];
        string[] before = Marked();
        ShowFavorites();
        if (App.Session.Profile is null) FavoritesButton.IsChecked = _favoritesOnly = false;
        else if (!_favoritesOnly || before.SequenceEqual(Marked())) return;
        ShowApps();
    }

    private void OnInstallerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_view == View.Installed && e.PropertyName is nameof(Installer.IsChecked) or nameof(Installer.IsInstalling)) ShowApps();
    }

    /// <summary>Fills the list. Apps already ticked stay ticked while they are hidden.</summary>
    private void ShowApps()
    {
        IEnumerable<SoftwareItem> apps = Installer.Items.Where(i =>
            i.App.Matches(AppSearch.Text) && (!_favoritesOnly || i.IsFavorite) && (_view != View.Installed || i.IsInstalled));
        apps = _view switch
        {
            View.NameAscending => apps.OrderBy(i => i.Name, StringComparer.InvariantCultureIgnoreCase),
            View.NameDescending => apps.OrderByDescending(i => i.Name, StringComparer.InvariantCultureIgnoreCase),
            _ => apps,
        };
        _shown.Clear();
        foreach (SoftwareItem app in apps) _shown.Add(app);
        ShowEmptyText();
    }

    private void ShowEmptyText()
    {
        NoMatches.Visibility = _shown.Count == 0 && Installer.Items.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoMatches.Text =
            _view == View.Installed && !Installer.IsChecked && !Installer.WingetMissing ? Loc.T("Checking which apps are installed...") :
            _favoritesOnly && !Installer.Items.Any(i => i.IsFavorite) ? Loc.T("No favorites yet. Select the star next to an app to add it.") :
            AppSearch.Text.Trim() is { Length: > 0 } text ? Loc.F("No apps match \"{0}\".", text) :
            Loc.T("No installed apps to show.");
    }

    private void ShowFromTop()
    {
        ShowApps();
        AppScroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => ShowFromTop();

    private void OnViewChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewBox.SelectedIndex < 0 || ViewBox.SelectedIndex == (int)_view) return;
        _view = (View)ViewBox.SelectedIndex;
        ShowFromTop();
    }

    private async void OnFavoritesOnly(object sender, RoutedEventArgs e)
    {
        if (App.Session.Profile is null)
        {
            FavoritesButton.IsChecked = false;
            await AskToSignInAsync();
            return;
        }
        _favoritesOnly = FavoritesButton.IsChecked == true;
        ShowFromTop();
    }

    private async void OnFavorite(object sender, RoutedEventArgs e)
    {
        if (App.Session.Profile is null)
        {
            await AskToSignInAsync();
            return;
        }
        SoftwareItem item = (SoftwareItem)((FrameworkElement)sender).Tag;
        bool favorite = !item.IsFavorite;
        item.IsFavorite = favorite;
        if (_favoritesOnly && !favorite)
        {
            _shown.Remove(item);
            ShowEmptyText();
        }
        try
        {
            await App.Session.SetFavoriteAsync(item.App.Id, favorite);
            // A sync that ended in between may have shown the old state.
            item.IsFavorite = App.Session.IsFavorite(item.App.Id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Error("Favorites could not be saved", ex);
            item.IsFavorite = !favorite;
            ShowApps();
            await Dialogs.ShowAsync(Loc.T("Favorites could not be saved"), ex.Message);
        }
    }

    private async Task AskToSignInAsync()
    {
        if (await Dialogs.ConfirmAsync(Loc.T("Sign in to use favorites"),
                Loc.T("Favorites are saved in your account. Sign in or create an account on the Home page."), Loc.T("Go to Home")))
        {
            Frame.Navigate(typeof(HomePage));
        }
    }

    private async void OnInstall(object sender, RoutedEventArgs e) => await Installer.InstallSelectedAsync();
    private void OnStop(object sender, RoutedEventArgs e) => Installer.StopAfterCurrent();
    private async void OnCheckAgain(object sender, RoutedEventArgs e) => await Installer.CheckAsync(force: true);
    private async void OnGetWinget(object sender, RoutedEventArgs e) =>
        await Launcher.OpenAsync("ms-windows-store://pdp/?ProductId=9NBLGGH4NNS1");
}
