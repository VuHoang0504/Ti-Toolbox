using TiToolbox.Core.Language;

namespace TiToolbox.Core.Accounts;

public enum AppTheme { System, Light, Dark }

/// <summary>What the app remembers for one person.</summary>
public sealed record UserProfile(string UserName)
{
    public AppTheme Theme { get; init; }
    public AppLanguage Language { get; init; }

    /// <summary>Ids of the apps this person marked on the Software page.</summary>
    public IReadOnlyList<string> Favorites { get; init; } = [];

    /// <summary>Saved toggle states by toggle key; null until the person saves them.</summary>
    public IReadOnlyDictionary<string, bool>? SavedTweaks { get; init; }

    public DateTimeOffset? SavedAt { get; init; }
}

public sealed record AccountResult(UserProfile? Profile, string? Error = null);

/// <summary>Where accounts live: on this PC, or in Firebase when Assets\firebase.json names a project.</summary>
public interface IAccountStore
{
    /// <summary>The person who is still signed in from last time, if any.</summary>
    Task<UserProfile?> GetSignedInAsync();
    Task<AccountResult> RegisterAsync(string name, string password);
    Task<AccountResult> SignInAsync(string name, string password);
    Task SignOutAsync();

    /// <summary>Changes the signed-in person's profile. Returns the new one, or null when nobody is signed in.</summary>
    Task<UserProfile?> UpdateAsync(Func<UserProfile, UserProfile> change);

    /// <summary>Deletes the signed-in account. Returns the reason when it was refused.</summary>
    Task<string?> DeleteAsync(string password);

    /// <summary>Theme used while nobody is signed in.</summary>
    Task<AppTheme> GetGuestThemeAsync();
    Task SetGuestThemeAsync(AppTheme theme);

    /// <summary>Language used while nobody is signed in.</summary>
    Task<AppLanguage> GetGuestLanguageAsync();
    Task SetGuestLanguageAsync(AppLanguage language);
}

public enum SyncState { Synced, Offline, Failed, SignInAgain }

/// <summary>Accounts that people use on more than one PC. The name is an email address.</summary>
public interface IOnlineAccounts : IAccountStore
{
    /// <summary>How the last sync ended.</summary>
    SyncState State { get; }

    /// <summary>Sends waiting changes and, when asked, reads what other PCs changed.</summary>
    Task SyncAsync(bool read);

    /// <summary>False when no Google client is set up.</summary>
    bool OffersGoogle { get; }

    /// <summary>The signed-in person entered with Google, so there is no password to ask for.</summary>
    Task<bool> UsesGoogleAsync();

    /// <summary>Continues in the browser, and creates the account at the first sign-in. Cancelling throws.</summary>
    Task<AccountResult> SignInWithGoogleAsync(CancellationToken cancel);

    /// <summary>Deletes the signed-in account after its owner chose it in the browser again. Cancelling throws.</summary>
    Task<string?> DeleteWithGoogleAsync(CancellationToken cancel);

    /// <summary>Returns the reason when no email could be sent.</summary>
    Task<string?> SendPasswordResetAsync(string email);
}
