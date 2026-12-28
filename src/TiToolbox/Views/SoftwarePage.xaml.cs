using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;
using TiToolbox.Core.Software;
using TiToolbox.Services;

namespace TiToolbox.Views;

/// <summary>A category and its apps that pass the filters.</summary>
public sealed partial class SoftwareGroup(string title, IEnumerable<SoftwareItem> apps) : ObservableCollection<SoftwareItem>(apps)
{
    public string Title { get; } = title;
}

public sealed partial class SoftwarePage : Page
{
    // Kept while other pages are open.
    private static string? _category;
    private static bool _installedOnly;
    private static bool _favoritesOnly;

    private const double MinCardWidth = 240;

    private ObservableCollection<SoftwareGroup> _shown = [];

    public SoftwareInstaller Installer => App.Software;

    public SoftwarePage()
    {
        InitializeComponent();
        CatalogNotice.Visibility = Installer.CatalogError is null ? Visibility.Collapsed : Visibility.Visible;
        CatalogNotice.Message = Installer.CatalogError ?? "";
        foreach (string? category in (string?[])[null, .. SoftwareCatalog.Categories])
        {
            ToggleButton button = new()
            {
                Content = Loc.T(category ?? "All"),
                Tag = category,
                Padding = new Thickness(12, 4, 12, 5),
                CornerRadius = new CornerRadius(14),
            };
            button.Click += OnCategory;
            CategoryBar.Children.Add(button);
        }
    }

    public bool Not(bool value) => !value;
    public string InstallLabel(int count) => count == 0 ? Loc.T("Install") : Loc.F("Install ({0})", count);
    public string StopLabel(bool stopping) => stopping ? Loc.T("Stopping after this app") : Loc.T("Stop after this app");

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is SoftwareItem item)
        {
            // A filter could hide the app that was searched for.
            _category = null;
            _installedOnly = _favoritesOnly = false;
            // Later than the first layout, which decides how wide the cards are.
            Loaded += (_, _) => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => ShowItem(item));
        }
        if (App.Session.Profile is null) _favoritesOnly = false;
        ShowFavorites();
        FavoritesButton.IsChecked = _favoritesOnly;
        InstalledButton.IsChecked = _installedOnly;
        ShowCategory();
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
        if (_installedOnly && e.PropertyName is nameof(Installer.IsChecked) or nameof(Installer.IsInstalling)) ShowApps();
    }

    /// <summary>Fills the list. Apps already ticked stay ticked while they are hidden.</summary>
    private void ShowApps()
    {
        IEnumerable<SoftwareItem> apps = Installer.Items.Where(i =>
            (_category is null || i.App.Category == _category) && i.App.Matches(AppSearch.Text) &&
            (!_favoritesOnly || i.IsFavorite) && (!_installedOnly || i.IsInstalled));
        ILookup<string, SoftwareItem> byCategory = apps.ToLookup(i => i.App.Category);
        _shown = [.. SoftwareCatalog.Categories.Where(byCategory.Contains).Select(c => new SoftwareGroup(Loc.T(c), byCategory[c]))];
        Groups.Source = _shown;
        ShowEmptyText();
    }

    private void ShowEmptyText()
    {
        NoMatches.Visibility = _shown.Count == 0 && Installer.Items.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoMatches.Text =
            _installedOnly && !Installer.IsChecked && !Installer.WingetMissing ? Loc.T("Checking which apps are installed...") :
            _favoritesOnly && !Installer.Items.Any(i => i.IsFavorite) ? Loc.T("No favorites yet. Select the star next to an app to add it.") :
            AppSearch.Text.Trim() is { Length: > 0 } text ? Loc.F("No apps match \"{0}\".", text) :
            _installedOnly ? Loc.T("No installed apps to show.") :
            Loc.T("No apps to show here.");
    }

    private void ShowFromTop()
    {
        ShowApps();
        if (_shown.Count > 0) AppList.ScrollIntoView(_shown[0][0]);
    }

    private void ShowCategory()
    {
        foreach (ToggleButton button in CategoryBar.Children.Cast<ToggleButton>()) button.IsChecked = (string?)button.Tag == _category;
    }

    private void ShowItem(SoftwareItem item)
    {
        AppList.ScrollIntoView(item, ScrollIntoViewAlignment.Leading);
        AppList.UpdateLayout();
        (AppList.ContainerFromItem(item) as Control)?.Focus(FocusState.Keyboard);
    }

    /// <summary>Makes the cards share the whole width.</summary>
    private void OnListResized(object sender, SizeChangedEventArgs e)
    {
        double width = AppList.ActualWidth - AppList.Padding.Left - AppList.Padding.Right;
        if (width <= 0 || AppList.ItemsPanelRoot is not ItemsWrapGrid grid) return;
        grid.ItemWidth = Math.Floor(width / Math.Max(1, Math.Floor(width / MinCardWidth)));
    }

    private void OnCardShown(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is SoftwareItem item) AutomationProperties.SetName(args.ItemContainer, item.Name);
    }

    private void OnCardClick(object sender, ItemClickEventArgs e)
    {
        SoftwareItem item = (SoftwareItem)e.ClickedItem;
        item.IsSelected = !item.IsSelected;
    }

    /// <summary>Looks through every category, so an app is found wherever it is.</summary>
    private void OnSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        _category = null;
        ShowCategory();
        ShowFromTop();
    }

    private void OnCategory(object sender, RoutedEventArgs e)
    {
        _category = (string?)((FrameworkElement)sender).Tag;
        AppSearch.Text = "";
        ShowCategory();
        ShowFromTop();
    }

    private void OnInstalledOnly(object sender, RoutedEventArgs e)
    {
        _installedOnly = InstalledButton.IsChecked == true;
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
            if (_shown.FirstOrDefault(g => g.Contains(item)) is SoftwareGroup group)
            {
                group.Remove(item);
                if (group.Count == 0) _shown.Remove(group);
            }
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
