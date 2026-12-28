using TiToolbox.Core.Language;

namespace TiToolbox.Core.Accounts;

/// <summary>
/// Accounts in a JSON file on this PC. They keep people's preferences apart; they do not
/// protect data from someone with access to the Windows account.
/// </summary>
public sealed class LocalAccountStore(string filePath) : IAccountStore
{
    public const int MinPasswordLength = 8;

    private readonly JsonFile<Document> _file = new(filePath);

    private sealed class Document
    {
        public string? SignedIn { get; set; }
        public AppTheme GuestTheme { get; set; }
        public AppLanguage GuestLanguage { get; set; }
        public List<Account> Accounts { get; set; } = [];
    }

    private sealed class Account
    {
        public required UserProfile Profile { get; set; }
        public required PasswordHash Password { get; set; }
    }

    public Task<UserProfile?> GetSignedInAsync() => _file.ReadAsync(d => Find(d, d.SignedIn)?.Profile);

    public Task<AppTheme> GetGuestThemeAsync() => _file.ReadAsync(d => d.GuestTheme);

    public Task SetGuestThemeAsync(AppTheme theme) => _file.ChangeAsync(d => { d.GuestTheme = theme; return true; });

    public Task<AppLanguage> GetGuestLanguageAsync() => _file.ReadAsync(d => d.GuestLanguage);

    public Task SetGuestLanguageAsync(AppLanguage language) => _file.ChangeAsync(d => { d.GuestLanguage = language; return true; });

    public Task<AccountResult> RegisterAsync(string userName, string password) => _file.ChangeAsync(document =>
    {
        userName = userName.Trim();
        if (userName.Length is < 3 or > 32) return new AccountResult(null, Loc.T("Use a user name with 3 to 32 characters."));
        if (password.Length < MinPasswordLength) return new AccountResult(null, Loc.F("Use a password with at least {0} characters.", MinPasswordLength));
        if (Find(document, userName) is not null) return new AccountResult(null, Loc.T("That user name is already taken on this PC."));

        UserProfile profile = new(userName) { Theme = document.GuestTheme, Language = document.GuestLanguage };
        document.Accounts.Add(new Account { Profile = profile, Password = PasswordHasher.Create(password) });
        document.SignedIn = userName;
        return new AccountResult(profile);
    });

    public Task<AccountResult> SignInAsync(string userName, string password) => _file.ChangeAsync(document =>
    {
        Account? account = Find(document, userName.Trim());
        if (account is null || !PasswordHasher.Verify(password, account.Password))
            return new AccountResult(null, Loc.T("The user name or password is incorrect."));
        document.SignedIn = account.Profile.UserName;
        return new AccountResult(account.Profile);
    });

    public Task SignOutAsync() => _file.ChangeAsync(d => { d.SignedIn = null; return true; });

    public Task<UserProfile?> UpdateAsync(Func<UserProfile, UserProfile> change) => _file.ChangeAsync(d =>
        Find(d, d.SignedIn) is Account account ? account.Profile = change(account.Profile) : null);

    /// <summary>The password is not needed here: anyone at this PC could delete the file as well.</summary>
    public Task<string?> DeleteAsync(string password) => _file.ChangeAsync(d =>
    {
        d.Accounts.RemoveAll(a => Same(a.Profile.UserName, d.SignedIn));
        d.SignedIn = null;
        return (string?)null;
    });

    private static Account? Find(Document document, string? userName) =>
        document.Accounts.Find(a => Same(a.Profile.UserName, userName));

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
