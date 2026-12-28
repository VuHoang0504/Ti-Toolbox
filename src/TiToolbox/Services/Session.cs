using TiToolbox.Core.Accounts;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;

namespace TiToolbox.Services;

/// <summary>Who is signed in, and the theme and language that go with them.</summary>
public sealed class Session(IAccountStore store)
{
    private readonly SemaphoreSlim _saving = new(1, 1);
    private AppTheme _guestTheme;
    private AppLanguage _guestLanguage;
    private int _lastChange;

    /// <summary>Set when accounts are online and names are email addresses.</summary>
    public IOnlineAccounts? Online => store as IOnlineAccounts;

    /// <summary>Raised after a sync, which can bring changes from another PC or end the session.</summary>
    public event Action? Synced;

    public UserProfile? Profile { get; private set; }
    public AppTheme Theme => Profile?.Theme ?? _guestTheme;
    public AppLanguage Language => Profile?.Language ?? _guestLanguage;

    public async Task LoadAsync()
    {
        _guestTheme = await store.GetGuestThemeAsync();
        _guestLanguage = await store.GetGuestLanguageAsync();
        Profile = await store.GetSignedInAsync();
    }

    /// <summary>Signs in or registers. Returns the reason when it was refused.</summary>
    public async Task<string?> EnterAsync(string userName, string password, bool register)
    {
        AccountResult result = register
            ? await store.RegisterAsync(userName, password)
            : await store.SignInAsync(userName, password);
        return Enter(result);
    }

    /// <summary>Continues in the browser. Returns the reason when it was refused; cancelling throws.</summary>
    public async Task<string?> EnterWithGoogleAsync(CancellationToken cancel) => Enter(await Online!.SignInWithGoogleAsync(cancel));

    private string? Enter(AccountResult result)
    {
        if (result.Profile is null) return result.Error;
        Profile = result.Profile;
        ShowPreferences();
        return null;
    }

    public async Task SignOutAsync()
    {
        await store.SignOutAsync();
        Profile = null;
        ShowPreferences();
    }

    /// <summary>Returns the reason when it was refused.</summary>
    public async Task<string?> DeleteAsync(string password) => Deleted(await store.DeleteAsync(password));

    /// <summary>Continues in the browser. Returns the reason when it was refused; cancelling throws.</summary>
    public async Task<string?> DeleteWithGoogleAsync(CancellationToken cancel) => Deleted(await Online!.DeleteWithGoogleAsync(cancel));

    private string? Deleted(string? error)
    {
        if (error is not null) return error;
        Profile = null;
        ShowPreferences();
        return null;
    }

    public async Task SyncAsync(bool read)
    {
        if (Online is null || Profile is null) return;
        (AppTheme theme, AppLanguage language) = (Theme, Language);
        try
        {
            await Online.SyncAsync(read);
            await _saving.WaitAsync();
            try { Profile = await store.GetSignedInAsync(); }
            finally { _saving.Release(); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Account file could not be used", ex);
            return;
        }
        if (Theme != theme) App.Window.ApplyTheme(Theme);
        if (Language != language) App.Window.ApplyLanguage(Language);
        Synced?.Invoke();
    }

    /// <summary>Waits a moment, so several quick changes are sent together.</summary>
    private async Task SyncSoonAsync()
    {
        int change = ++_lastChange;
        await Task.Delay(1000);
        if (change == _lastChange) await SyncAsync(read: false);
    }

    public async Task SetThemeAsync(AppTheme theme)
    {
        if (theme == Theme) return;
        if (Profile is null)
        {
            await store.SetGuestThemeAsync(theme);
            _guestTheme = theme;
        }
        else
        {
            await UpdateAsync(p => p with { Theme = theme });
        }
        App.Window.ApplyTheme(theme);
    }

    public async Task SetLanguageAsync(AppLanguage language)
    {
        if (language == Language) return;
        if (Profile is null)
        {
            await store.SetGuestLanguageAsync(language);
            _guestLanguage = language;
        }
        else
        {
            await UpdateAsync(p => p with { Language = language });
        }
        App.Window.ApplyLanguage(language);
    }

    private void ShowPreferences()
    {
        App.Window.ApplyTheme(Theme);
        App.Window.ApplyLanguage(Language);
    }

    public Task SaveTweaksAsync(IReadOnlyDictionary<string, bool> states) =>
        UpdateAsync(p => p with { SavedTweaks = states, SavedAt = DateTimeOffset.Now });

    public bool IsFavorite(string appId) => Profile?.Favorites.Contains(appId, StringComparer.OrdinalIgnoreCase) == true;

    public Task SetFavoriteAsync(string appId, bool favorite) => UpdateAsync(p =>
    {
        IEnumerable<string> others = p.Favorites.Where(id => !id.Equals(appId, StringComparison.OrdinalIgnoreCase));
        string[] favorites = favorite ? [.. others, appId] : [.. others];
        return p with { Favorites = favorites };
    });

    /// <summary>Saves one change at a time, so quick clicks do not overwrite each other.</summary>
    private async Task UpdateAsync(Func<UserProfile, UserProfile> change)
    {
        await _saving.WaitAsync();
        try
        {
            if (Profile is null) return;
            Profile = await store.UpdateAsync(change);
        }
        finally { _saving.Release(); }
        if (Online is not null) _ = SyncSoonAsync();
    }
}
