using System.Security.Cryptography;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Accounts;

/// <summary>
/// Accounts in Firebase, with a copy on this PC. The app reads and changes the copy, so it
/// works at once and without a connection; changes wait there until they reach Firebase.
/// Saved configurations describe one PC and are never sent.
/// </summary>
public sealed class OnlineAccountStore(LocalAccountStore local, FirebaseClient firebase, string filePath, GoogleSignIn? google = null) : IOnlineAccounts
{
    private readonly JsonFile<Document> _file = new(filePath);
    private readonly SemaphoreSlim _syncing = new(1, 1);
    private FirebaseSession? _session;

    public SyncState State { get; private set; }

    private sealed class Document
    {
        public string? SignedIn { get; set; }

        /// <summary>Keeps the person signed in. Encrypted for this Windows account.</summary>
        public string? Session { get; set; }

        /// <summary>By Firebase user id. Stays after signing out, so unsent changes are not lost.</summary>
        public Dictionary<string, Person> People { get; set; } = [];
    }

    private sealed class Person
    {
        public required UserProfile Profile { get; set; }

        /// <summary>How the person signed in last.</summary>
        public bool Google { get; set; }

        // What Firebase does not know yet. For favorites: true was added, false was removed.
        public Dictionary<string, bool> UnsentFavorites { get; set; } = [];
        public bool UnsentTheme { get; set; }
        public bool UnsentLanguage { get; set; }
    }

    private static Person? Current(Document document) =>
        document.SignedIn is string id ? document.People.GetValueOrDefault(id) : null;

    public Task<UserProfile?> GetSignedInAsync() => _file.ReadAsync(d => Current(d)?.Profile);

    public async Task<AccountResult> RegisterAsync(string email, string password)
    {
        email = email.Trim();
        if (!email.Contains('@')) return new AccountResult(null, Loc.T("Enter a valid email address."));
        if (password.Length < LocalAccountStore.MinPasswordLength)
            return new AccountResult(null, Loc.F("Use a password with at least {0} characters.", LocalAccountStore.MinPasswordLength));
        try
        {
            return await EnterNewAsync(await firebase.RegisterAsync(email, password).ConfigureAwait(false), email, byGoogle: false).ConfigureAwait(false);
        }
        catch (FirebaseException ex) { return new AccountResult(null, ex.Message); }
    }

    public async Task<AccountResult> SignInAsync(string email, string password)
    {
        email = email.Trim();
        try
        {
            return await EnterKnownAsync(await firebase.SignInAsync(email, password).ConfigureAwait(false), email, byGoogle: false).ConfigureAwait(false);
        }
        catch (FirebaseException ex) { return new AccountResult(null, ex.Message); }
    }

    public bool OffersGoogle => google is not null;

    public Task<bool> UsesGoogleAsync() => _file.ReadAsync(d => Current(d)?.Google == true);

    public async Task<AccountResult> SignInWithGoogleAsync(CancellationToken cancel)
    {
        try
        {
            (FirebaseSession session, string email, bool isNew) = await AskGoogleAsync(cancel).ConfigureAwait(false);
            return isNew
                ? await EnterNewAsync(session, email, byGoogle: true).ConfigureAwait(false)
                : await EnterKnownAsync(session, email, byGoogle: true).ConfigureAwait(false);
        }
        catch (FirebaseException ex) { return new AccountResult(null, ex.Message); }
    }

    private async Task<(FirebaseSession Session, string Email, bool IsNew)> AskGoogleAsync(CancellationToken cancel)
    {
        (string token, string address) = await google!.RunAsync(cancel).ConfigureAwait(false);
        return await firebase.SignInWithGoogleAsync(token, address).ConfigureAwait(false);
    }

    private async Task<AccountResult> EnterNewAsync(FirebaseSession session, string email, bool byGoogle)
    {
        // Someone who used an account on this PC before keeps what is in it.
        UserProfile start = await local.GetSignedInAsync().ConfigureAwait(false) ?? await GuestProfileAsync().ConfigureAwait(false);
        await EnterAsync(session, email, byGoogle, () => new Person
        {
            Profile = start with { UserName = email },
            UnsentFavorites = start.Favorites.ToDictionary(f => f, _ => true),
            UnsentTheme = true,
            UnsentLanguage = true,
        }).ConfigureAwait(false);
        await local.SignOutAsync().ConfigureAwait(false);
        await SyncAsync(read: false).ConfigureAwait(false);
        return new AccountResult(await GetSignedInAsync().ConfigureAwait(false));
    }

    private async Task<AccountResult> EnterKnownAsync(FirebaseSession session, string email, bool byGoogle)
    {
        UserProfile start = await GuestProfileAsync().ConfigureAwait(false);
        await EnterAsync(session, email, byGoogle, () => new Person { Profile = start with { UserName = email } }).ConfigureAwait(false);
        await SyncAsync(read: true).ConfigureAwait(false);
        return new AccountResult(await GetSignedInAsync().ConfigureAwait(false));
    }

    private async Task<UserProfile> GuestProfileAsync() => new("")
    {
        Theme = await local.GetGuestThemeAsync().ConfigureAwait(false),
        Language = await local.GetGuestLanguageAsync().ConfigureAwait(false),
    };

    private Task EnterAsync(FirebaseSession session, string email, bool byGoogle, Func<Person> create)
    {
        _session = session;
        return _file.ChangeAsync(d =>
        {
            d.SignedIn = session.UserId;
            d.Session = WindowsSecret.Protect(session.RefreshToken);
            d.People.TryAdd(session.UserId, create());
            Person person = d.People[session.UserId];
            person.Google = byGoogle;
            person.Profile = person.Profile with { UserName = email };
            return true;
        });
    }

    public Task SignOutAsync()
    {
        _session = null;
        State = SyncState.Synced;
        return _file.ChangeAsync(d => { d.SignedIn = d.Session = null; return true; });
    }

    public Task<UserProfile?> UpdateAsync(Func<UserProfile, UserProfile> change) => _file.ChangeAsync(d =>
    {
        if (Current(d) is not Person person) return null;
        UserProfile before = person.Profile, after = change(before);
        foreach (string id in after.Favorites.Except(before.Favorites)) person.UnsentFavorites[id] = true;
        foreach (string id in before.Favorites.Except(after.Favorites)) person.UnsentFavorites[id] = false;
        person.UnsentTheme |= after.Theme != before.Theme;
        person.UnsentLanguage |= after.Language != before.Language;
        return person.Profile = after;
    });

    /// <summary>Asks for the password again, so that nobody else at this PC deletes the account.</summary>
    public Task<string?> DeleteAsync(string password) => DeleteConfirmedAsync(profile => firebase.SignInAsync(profile.UserName, password));

    public async Task<string?> DeleteWithGoogleAsync(CancellationToken cancel)
    {
        string? id = await _file.ReadAsync(d => d.SignedIn).ConfigureAwait(false);
        return await DeleteConfirmedAsync(async profile =>
        {
            (FirebaseSession session, _, bool isNew) = await AskGoogleAsync(cancel).ConfigureAwait(false);
            if (session.UserId == id) return session;
            // Choosing another Google account must not leave a new, empty account behind.
            if (isNew) await firebase.DeleteAccountAsync(session.IdToken).ConfigureAwait(false);
            throw new FirebaseException(FirebaseProblem.Refused, Loc.T("That is a different Google account."));
        }).ConfigureAwait(false);
    }

    private async Task<string?> DeleteConfirmedAsync(Func<UserProfile, Task<FirebaseSession>> confirm)
    {
        if (await GetSignedInAsync().ConfigureAwait(false) is not UserProfile profile) return null;
        FirebaseSession session;
        try { session = await confirm(profile).ConfigureAwait(false); }
        catch (FirebaseException ex) { return ex.Message; }
        // A sync that is still running would write the data back.
        await _syncing.WaitAsync().ConfigureAwait(false);
        try
        {
            await firebase.DeleteDataAsync(session.UserId, session.IdToken).ConfigureAwait(false);
            await firebase.DeleteAccountAsync(session.IdToken).ConfigureAwait(false);
            _session = null;
            await _file.ChangeAsync(d =>
            {
                d.People.Remove(session.UserId);
                d.SignedIn = d.Session = null;
                return true;
            }).ConfigureAwait(false);
            return null;
        }
        catch (FirebaseException ex) { return ex.Message; }
        finally { _syncing.Release(); }
    }

    public async Task<string?> SendPasswordResetAsync(string email)
    {
        try
        {
            await firebase.SendPasswordResetAsync(email.Trim()).ConfigureAwait(false);
            return null;
        }
        catch (FirebaseException ex) { return ex.Message; }
    }

    /// <summary>Sends waiting changes and, when asked, reads what other PCs changed.</summary>
    public async Task SyncAsync(bool read)
    {
        await _syncing.WaitAsync().ConfigureAwait(false);
        string? person = null;
        try
        {
            (string Id, string Session, OnlineChange Change)? start = await _file.ReadAsync(d =>
                Current(d) is Person p && d.Session is string s ? (d.SignedIn!, s, Unsent(p)) : ((string, string, OnlineChange)?)null).ConfigureAwait(false);
            if (start is not var (id, secret, change)) return;

            person = id;
            FirebaseSession session = await SessionAsync(id, secret).ConfigureAwait(false);
            bool send = change.Added.Count > 0 || change.Removed.Count > 0 || change.Theme is not null || change.Language is not null;
            if (send) await firebase.WriteAsync(id, session.IdToken, change).ConfigureAwait(false);
            OnlineProfile? online = read ? await firebase.ReadAsync(id, session.IdToken).ConfigureAwait(false) : null;
            if (send || online is not null)
            {
                await _file.ChangeAsync(d =>
                {
                    if (d.People.GetValueOrDefault(id) is Person p) Merge(p, change, online);
                    return true;
                }).ConfigureAwait(false);
            }
            State = SyncState.Synced;
        }
        catch (FirebaseException ex) when (ex.Problem == FirebaseProblem.SessionEnded)
        {
            _session = null;
            // Someone else may have signed in while this was running.
            bool ended = await _file.ChangeAsync(d =>
            {
                if (d.SignedIn != person) return false;
                d.SignedIn = d.Session = null;
                return true;
            }).ConfigureAwait(false);
            if (ended) State = SyncState.SignInAgain;
        }
        catch (FirebaseException ex)
        {
            if (ex.Problem == FirebaseProblem.Unavailable) _session = null; // the pass may be what was refused
            State = ex.Problem == FirebaseProblem.Offline ? SyncState.Offline : SyncState.Failed;
        }
        finally { _syncing.Release(); }
    }

    private static OnlineChange Unsent(Person person) => new(
        [.. person.UnsentFavorites.Where(f => f.Value).Select(f => f.Key)],
        [.. person.UnsentFavorites.Where(f => !f.Value).Select(f => f.Key)],
        person.UnsentTheme ? person.Profile.Theme : null,
        person.UnsentLanguage ? person.Profile.Language : null);

    /// <summary>Takes over what is online, except for changes made here while the sync was running.</summary>
    private static void Merge(Person person, OnlineChange sent, OnlineProfile? online)
    {
        foreach (string id in sent.Added) if (person.UnsentFavorites.GetValueOrDefault(id)) person.UnsentFavorites.Remove(id);
        foreach (string id in sent.Removed) if (!person.UnsentFavorites.GetValueOrDefault(id, true)) person.UnsentFavorites.Remove(id);
        if (sent.Theme == person.Profile.Theme) person.UnsentTheme = false;
        if (sent.Language == person.Profile.Language) person.UnsentLanguage = false;
        if (online is null) return;

        string[] favorites =
        [
            .. online.Favorites.Where(id => person.UnsentFavorites.GetValueOrDefault(id, true)),
            .. person.UnsentFavorites.Where(f => f.Value && !online.Favorites.Contains(f.Key)).Select(f => f.Key),
        ];
        person.Profile = person.Profile with
        {
            Favorites = favorites,
            Theme = person.UnsentTheme ? person.Profile.Theme : online.Theme ?? person.Profile.Theme,
            Language = person.UnsentLanguage ? person.Profile.Language : online.Language ?? person.Profile.Language,
        };
    }

    private async Task<FirebaseSession> SessionAsync(string userId, string secret)
    {
        if (_session is { } known && known.UserId == userId && known.Expires > DateTimeOffset.UtcNow.AddMinutes(5)) return known;
        string refreshToken;
        try { refreshToken = WindowsSecret.Unprotect(secret); }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // For example when the file was copied from another PC.
            Log.Error("The saved sign-in could not be read", ex);
            throw new FirebaseException(FirebaseProblem.SessionEnded, Loc.T("Please sign in again."));
        }
        FirebaseSession session = await firebase.RefreshAsync(refreshToken).ConfigureAwait(false);
        await _file.ChangeAsync(d =>
        {
            if (d.SignedIn == userId) d.Session = WindowsSecret.Protect(session.RefreshToken);
            return true;
        }).ConfigureAwait(false);
        return _session = session;
    }

    public Task<AppTheme> GetGuestThemeAsync() => local.GetGuestThemeAsync();
    public Task SetGuestThemeAsync(AppTheme theme) => local.SetGuestThemeAsync(theme);
    public Task<AppLanguage> GetGuestLanguageAsync() => local.GetGuestLanguageAsync();
    public Task SetGuestLanguageAsync(AppLanguage language) => local.SetGuestLanguageAsync(language);
}
