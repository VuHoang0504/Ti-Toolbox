using System.Net.Sockets;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using TiToolbox.Core.Accounts;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;
using TiToolbox.Services;
using VirtualKey = Windows.System.VirtualKey;

namespace TiToolbox.Views;

public sealed partial class HomePage : Page
{
    private readonly Dictionary<string, string> _links = LoadLinks();
    private bool _registering;
    private CancellationTokenSource? _browser;

    public HomePage()
    {
        InitializeComponent();
        SetUpCard("github", GitHubCard, GitHubText, GitHubArrow, Loc.T("See the code and new versions"));
        SetUpCard("discord", DiscordCard, DiscordText, DiscordArrow, Loc.T("Get help and talk with others"));
        ThemeBox.ItemsSource = SettingsPage.ThemeNames;
        bool online = App.Session.Online is not null;
        AccountInfo.Text = online
            ? Loc.T("Your favorites, theme and language follow you to other PCs. Saved configurations stay on this PC.")
            : Loc.T("Keep your own theme, language and configuration. Accounts stay on this PC and passwords cannot be recovered.");
        NameBox.Header = online ? Loc.T("Email") : Loc.T("User name");
        NameBox.MaxLength = online ? 254 : 32;
        PrivacyText.Visibility = SyncText.Visibility = online ? Visibility.Visible : Visibility.Collapsed;
        GoogleButton.Visibility = App.Session.Online?.OffersGoogle == true ? Visibility.Visible : Visibility.Collapsed;
        ShowAccount();
        if (App.Session.Online?.State == SyncState.SignInAgain) ShowError(Loc.T("Please sign in again."));
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => App.Session.Synced += OnSynced;
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        App.Session.Synced -= OnSynced;
        _browser?.Cancel();
    }

    private void OnSynced()
    {
        ShowAccount();
        if (App.Session.Online?.State == SyncState.SignInAgain) ShowError(Loc.T("Please sign in again."));
    }

    private static Dictionary<string, string> LoadLinks()
    {
        try
        {
            string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", "links.json"));
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Log.Error("links.json could not be loaded", ex);
            return [];
        }
    }

    private void SetUpCard(string key, Button card, TextBlock text, FontIcon arrow, string description)
    {
        bool ready = _links.GetValueOrDefault(key, "").StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        card.IsHitTestVisible = ready;
        card.IsTabStop = ready;
        text.Text = ready ? description : Loc.T("Coming soon");
        arrow.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnGitHub(object sender, RoutedEventArgs e) => await Launcher.OpenAsync(_links["github"]);
    private async void OnDiscord(object sender, RoutedEventArgs e) => await Launcher.OpenAsync(_links["discord"]);

    private void ShowAccount()
    {
        UserProfile? profile = App.Session.Profile;
        bool waiting = _browser is not null;
        WaitPanel.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        WaitRing.IsActive = waiting;
        SignInPanel.Visibility = !waiting && profile is null ? Visibility.Visible : Visibility.Collapsed;
        ProfilePanel.Visibility = !waiting && profile is not null ? Visibility.Visible : Visibility.Collapsed;
        if (profile is null)
        {
            AccountTitle.Text = _registering ? Loc.T("Create an account") : Loc.T("Sign in");
            SubmitButton.Content = _registering ? Loc.T("Create account") : Loc.T("Sign in");
            ModeButton.Content = _registering ? Loc.T("I already have an account") : Loc.T("Create an account");
            RepeatInput.Visibility = _registering ? Visibility.Visible : Visibility.Collapsed;
            ResetButton.Visibility = App.Session.Online is null || _registering ? Visibility.Collapsed : Visibility.Visible;
            return;
        }
        AccountTitle.Text = Loc.F("Welcome, {0}", profile.UserName);
        SyncText.Text = App.Session.Online?.State switch
        {
            SyncState.Offline => Loc.T("No connection. Changes are kept on this PC and sent later."),
            SyncState.Failed => Loc.T("Could not sync. Changes are kept on this PC and sent later."),
            _ => Loc.T("Your favorites, theme and language are synced."),
        };
        ThemeBox.SelectedIndex = (int)profile.Theme;
        SavedText.Text = profile.SavedAt is DateTimeOffset saved
            ? Loc.F("Last saved {0}", saved.LocalDateTime.ToString("g"))
            : Loc.T("Save which settings are on and off, then apply them again at any time.");
        ApplyButton.IsEnabled = profile.SavedTweaks is not null;
    }

    private void OnSwitchMode(object sender, RoutedEventArgs e)
    {
        _registering = !_registering;
        SignInError.IsOpen = false;
        ShowAccount();
    }

    private void OnPasswordKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && SubmitButton.IsEnabled) OnSubmit(sender, e);
    }

    private async void OnSubmit(object sender, RoutedEventArgs e)
    {
        if (_registering && PasswordInput.Password != RepeatInput.Password)
        {
            ShowError(Loc.T("The passwords do not match."));
            return;
        }
        SubmitButton.IsEnabled = false;
        try
        {
            string? error = await App.Session.EnterAsync(NameBox.Text, PasswordInput.Password, _registering);
            if (error is not null)
            {
                ShowError(error);
                return;
            }
            SignInError.IsOpen = false;
            _registering = false;
            NameBox.Text = "";
            PasswordInput.Password = "";
            RepeatInput.Password = "";
            ShowAccount();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Account file could not be used", ex);
            ShowError(ex.Message);
        }
        finally { SubmitButton.IsEnabled = true; }
    }

    private async void OnGoogle(object sender, RoutedEventArgs e)
    {
        SignInError.IsOpen = false;
        string? error = await InBrowserAsync(App.Session.EnterWithGoogleAsync);
        if (App.Session.Profile is not null) _registering = false;
        ShowAccount();
        if (error is not null) ShowError(error);
    }

    private void OnCancelGoogle(object sender, RoutedEventArgs e) => _browser?.Cancel();

    /// <summary>Shows that the app waits for the browser. Returns the reason when it was refused.</summary>
    private async Task<string?> InBrowserAsync(Func<CancellationToken, Task<string?>> action)
    {
        using CancellationTokenSource browser = new();
        _browser = browser;
        ShowAccount();
        WaitCancel.Focus(FocusState.Programmatic);
        try { return await action(browser.Token); }
        catch (OperationCanceledException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SocketException)
        {
            Log.Error("Signing in with Google did not work", ex);
            return ex.Message;
        }
        finally { _browser = null; }
    }

    private async void OnResetPassword(object sender, RoutedEventArgs e)
    {
        string email = NameBox.Text.Trim();
        if (!email.Contains('@'))
        {
            ShowError(Loc.T("Enter your email above first."));
            return;
        }
        ResetButton.IsEnabled = false;
        string? error = await App.Session.Online!.SendPasswordResetAsync(email);
        ResetButton.IsEnabled = true;
        if (error is not null)
        {
            ShowError(error);
            return;
        }
        SignInError.IsOpen = false;
        await Dialogs.ShowAsync(Loc.T("Check your email"),
            Loc.F("If {0} has an account, a link to choose a new password is on its way. Look in the spam folder too.", email));
    }

    private void ShowError(string message)
    {
        SignInError.Message = message;
        SignInError.IsOpen = true;
        SignInError.UpdateLayout();
        SubmitButton.StartBringIntoView();
    }

    private async void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (App.Session.Profile is not null) await App.Session.SetThemeAsync((AppTheme)ThemeBox.SelectedIndex);
    }

    private async void OnSaveConfiguration(object sender, RoutedEventArgs e)
    {
        await App.Tweaks.RefreshAsync();
        await App.Session.SaveTweaksAsync(App.Tweaks.Items.Where(i => i.IsAvailable).ToDictionary(i => i.Tweak.Key, i => i.IsOn));
        ShowAccount();
    }

    private async void OnApplyConfiguration(object sender, RoutedEventArgs e)
    {
        if (App.Session.Profile?.SavedTweaks is not { } saved) return;
        await App.Tweaks.RefreshAsync();
        List<(TweakItem Item, bool On)> changes = [.. App.Tweaks.Items
            .Where(i => i.IsAvailable && saved.TryGetValue(i.Tweak.Key, out bool on) && on != i.IsOn)
            .Select(i => (i, !i.IsOn))];
        if (changes.Count == 0)
        {
            await Dialogs.ShowAsync(Loc.T("Nothing to change"), Loc.T("This PC already matches your configuration."));
            return;
        }
        if (changes.Any(c => !c.Item.CanChange))
        {
            await Dialogs.ShowAsync(Loc.T("Administrator rights needed"), Loc.T("Run Ti Toolbox as administrator to apply your configuration."));
            return;
        }

        string list = string.Join('\n', changes.Select(c =>
            (c.On ? Loc.F("{0}: turn on", c.Item.Name) : Loc.F("{0}: turn off", c.Item.Name)) + (!c.On && c.Item.OffWarning is string warning ? $"\n    {warning}" : "")));
        ScrollViewer content = new() { MaxHeight = 360, Content = new TextBlock { Text = list, TextWrapping = TextWrapping.Wrap } };
        if (!await Dialogs.ConfirmAsync(changes.Count == 1 ? Loc.T("Apply 1 change?") : Loc.F("Apply {0} changes?", changes.Count), content, Loc.T("Apply"))) return;

        ProfilePanel.IsHitTestVisible = false;
        ApplyRing.IsActive = true;
        List<string> errors = [];
        foreach ((TweakItem item, bool on) in changes)
        {
            if (await App.Tweaks.ApplyAsync(item, on) is string error) errors.Add($"{item.Name}: {error}");
        }
        ApplyRing.IsActive = false;
        ProfilePanel.IsHitTestVisible = true;

        string after = App.Tweaks.Pending switch
        {
            Core.Tweaks.AfterChange.Restart => " " + Loc.T("Restart your PC to finish."),
            Core.Tweaks.AfterChange.SignOut => " " + Loc.T("Sign out of Windows and back in to finish."),
            Core.Tweaks.AfterChange.Explorer => " " + Loc.T("Restart Explorer to finish."),
            _ => "",
        };
        await (errors.Count == 0
            ? Dialogs.ShowAsync(Loc.T("Configuration applied"), Loc.T("Your settings are in place.") + after)
            : Dialogs.ShowAsync(Loc.T("Some changes failed"), string.Join("\n\n", errors)));
    }

    private async void OnSignOut(object sender, RoutedEventArgs e)
    {
        await App.Session.SignOutAsync();
        ShowAccount();
    }

    private async void OnDeleteAccount(object sender, RoutedEventArgs e)
    {
        string password = "";
        bool google = App.Session.Online is { } online && await online.UsesGoogleAsync();
        if (google)
        {
            StackPanel content = new()
            {
                Spacing = 16,
                Children =
                {
                    new TextBlock { TextWrapping = TextWrapping.Wrap, Text = Loc.T("Your account, favorites and saved configuration will be deleted, online and on this PC. This cannot be undone. Windows settings stay as they are.") },
                    new TextBlock { TextWrapping = TextWrapping.Wrap, Text = Loc.T("Your browser opens next, to confirm that it is you.") },
                },
            };
            if (!await Dialogs.ConfirmAsync(Loc.T("Delete this account?"), content, Loc.T("Delete account"))) return;
        }
        else if (App.Session.Online is null)
        {
            if (!await Dialogs.ConfirmAsync(Loc.T("Delete this account?"),
                    Loc.T("Your saved theme and configuration will be deleted. Windows settings stay as they are."), Loc.T("Delete account"))) return;
        }
        else
        {
            string? typed = await Dialogs.AskPasswordAsync(Loc.T("Delete this account?"),
                Loc.T("Your account, favorites and saved configuration will be deleted, online and on this PC. This cannot be undone. Windows settings stay as they are."),
                Loc.T("Delete account"));
            if (typed is null) return;
            password = typed;
        }
        string? error = google ? await InBrowserAsync(App.Session.DeleteWithGoogleAsync) : await App.Session.DeleteAsync(password);
        ShowAccount();
        if (error is not null) await Dialogs.ShowAsync(Loc.T("The account was not deleted"), error);
    }
}
