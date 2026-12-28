using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Media.Animation;
using TiToolbox.Core.Accounts;
using TiToolbox.Core.Language;
using TiToolbox.Core.Tweaks;
using TiToolbox.Services;
using TiToolbox.Views;
using Windows.Graphics;

namespace TiToolbox;

/// <summary>Where a search result leads: a page and the item to point out on it.</summary>
public sealed record SearchResult(string Name, string EnglishName, string Location, Type Page, object Parameter);

public sealed partial class MainWindow : Window
{
    private List<SearchResult> _searchable = [];
    private object? _parameter;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "TiToolbox.ico"));
        PlaceWindow();
        AppWindow.Closing += OnClosing;
        ShowTexts();
        // The Settings item only exists once the menu has loaded.
        Navigation.Loaded += (_, _) => ShowTexts();
    }

    /// <summary>Switches the language and opens the current page again in it.</summary>
    public void ApplyLanguage(AppLanguage language)
    {
        if (!Loc.Use(language)) return;
        ShowTexts();
        if (ContentFrame.CurrentSourcePageType is not Type page) return;
        ContentFrame.Navigate(page, _parameter, new SuppressNavigationTransitionInfo());
        ContentFrame.BackStack.RemoveAt(ContentFrame.BackStack.Count - 1);
        AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
    }

    private void ShowTexts()
    {
        // Lets Windows pick the right font for Chinese characters.
        Root.Language = Loc.Tag;
        SearchBox.PlaceholderText = Loc.T("Search Ti Toolbox");
        foreach (NavigationViewItem item in Navigation.MenuItems.OfType<NavigationViewItem>())
        {
            item.Content = (string)item.Tag switch
            {
                "Software" => Loc.T("Software"),
                "General" => Loc.T("General Configuration"),
                "Interface" => Loc.T("Interface Tweaks"),
                "Windows" => Loc.T("Windows Settings"),
                _ => Loc.T("Home"),
            };
        }
        if (Navigation.SettingsItem is NavigationViewItem settings)
        {
            settings.Content = Loc.T("Settings");
            // The menu gives this item a name and tooltip in the language of Windows.
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(settings, Loc.T("Settings"));
            ToolTipService.SetToolTip(settings, Loc.T("Settings"));
        }

        _searchable =
        [
            .. App.Tweaks.Items.Select(i => new SearchResult(i.Name, i.Tweak.Name, ConfigPage.PathOf(i.Tweak.Group), typeof(ConfigPage), i)),
            .. SettingsLinks.All.Select(l => new SearchResult(l.Name, l.EnglishName, Loc.T("Windows Settings"), typeof(WindowsSettingsPage), l)),
            .. App.Software.Items.Select(s => new SearchResult(s.Name, s.Name, Loc.T("Software"), typeof(SoftwarePage), s)),
        ];
    }

    /// <summary>Opens the first page once the session is known, so it shows who is signed in.</summary>
    public void ShowHome() => ContentFrame.Navigate(typeof(HomePage));

    public void ApplyTheme(AppTheme theme)
    {
        Root.RequestedTheme = theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        AppWindow.TitleBar.PreferredTheme = theme switch
        {
            AppTheme.Light => TitleBarTheme.Light,
            AppTheme.Dark => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    /// <summary>Opens at about two thirds of the screen, centred, at any display scale.</summary>
    private void PlaceWindow()
    {
        RectInt32 area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        int width = Math.Min(area.Width, Math.Max(1100, area.Width * 2 / 3));
        int height = Math.Min(area.Height, Math.Max(750, area.Height * 4 / 5));
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
    }

    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!App.Software.IsInstalling) return;
        args.Cancel = true;
        if (await Dialogs.ConfirmAsync(Loc.T("An app is still installing"),
                Loc.T("If you close now, the current installer keeps running and the remaining apps are skipped."), Loc.T("Close anyway")))
        {
            Application.Current.Exit();
        }
    }

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked)
        {
            Go(typeof(SettingsPage), null);
            return;
        }
        switch (args.InvokedItemContainer?.Tag as string)
        {
            case "Home": Go(typeof(HomePage), null); break;
            case "Software": Go(typeof(SoftwarePage), null); break;
            case "General": Go(typeof(ConfigPage), nameof(TweakGroup.General)); break;
            case "Interface": Go(typeof(ConfigPage), nameof(TweakGroup.Interface)); break;
            case "Windows": Go(typeof(WindowsSettingsPage), null); break;
        }
    }

    private void Go(Type page, string? parameter)
    {
        bool sameGroup = ContentFrame.Content is not ConfigPage config || config.Group.ToString() == parameter;
        if (ContentFrame.CurrentSourcePageType == page && sameGroup) return;
        ContentFrame.Navigate(page, parameter);
    }

    private void OnNavigated(object sender, NavigationEventArgs e)
    {
        _parameter = e.Parameter;
        AppTitleBar.IsBackButtonEnabled = ContentFrame.CanGoBack;
        string tag = e.SourcePageType.Name switch
        {
            nameof(SoftwarePage) => "Software",
            nameof(ConfigPage) => ConfigPage.RootOf(ConfigPage.GroupOf(e.Parameter)).ToString(),
            nameof(WindowsSettingsPage) => "Windows",
            _ => "Home",
        };
        Navigation.SelectedItem = e.SourcePageType == typeof(SettingsPage)
            ? Navigation.SettingsItem
            : Navigation.MenuItems.OfType<NavigationViewItem>().First(i => (string)i.Tag == tag);
    }

    private void OnBackRequested(TitleBar sender, object args)
    {
        if (ContentFrame.CanGoBack) ContentFrame.GoBack();
    }

    private void OnPaneToggleRequested(TitleBar sender, object args) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) sender.ItemsSource = Search(sender.Text);
    }

    private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        SearchResult? result = args.ChosenSuggestion as SearchResult ?? Search(args.QueryText).FirstOrDefault();
        if (result is null) return;
        sender.Text = "";
        sender.ItemsSource = null;
        ContentFrame.Navigate(result.Page, result.Parameter);
    }

    private List<SearchResult> Search(string text)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? [] :
            [.. _searchable.Where(r => words.All(w => Loc.Contains(r.Name, w) || Loc.Contains(r.EnglishName, w))).Take(12)];
    }
}
