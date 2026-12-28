using TiToolbox.Core.Accounts;
using TiToolbox.Core.Language;

namespace TiToolbox.Core.Tests;

public sealed class AccountTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"titoolbox-tests-{Guid.NewGuid():N}");
    private string FilePath => Path.Combine(_folder, "accounts.json");
    private LocalAccountStore Open() => new(FilePath);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Registered_person_stays_signed_in_and_keeps_settings()
    {
        AccountResult registered = await Open().RegisterAsync(" Sample ", "test-password");
        Assert.Equal("Sample", registered.Profile!.UserName);
        await Open().UpdateAsync(p => p with
        {
            Theme = AppTheme.Dark,
            SavedTweaks = new Dictionary<string, bool> { ["Location"] = false },
        });

        UserProfile? restored = await Open().GetSignedInAsync();
        Assert.Equal(AppTheme.Dark, restored!.Theme);
        Assert.False(restored.SavedTweaks!["Location"]);
    }

    [Fact]
    public async Task Each_person_keeps_their_own_language()
    {
        LocalAccountStore store = Open();
        await store.SetGuestLanguageAsync(AppLanguage.Vietnamese);
        UserProfile person = (await store.RegisterAsync("Sample", "test-password")).Profile!;
        Assert.Equal(AppLanguage.Vietnamese, person.Language);

        await store.UpdateAsync(p => p with { Language = AppLanguage.Chinese });
        Assert.Equal(AppLanguage.Chinese, (await Open().GetSignedInAsync())!.Language);
        Assert.Equal(AppLanguage.Vietnamese, await Open().GetGuestLanguageAsync());
    }

    [Fact]
    public async Task Each_person_keeps_their_own_favorites()
    {
        LocalAccountStore store = Open();
        UserProfile first = (await store.RegisterAsync("First", "test-password")).Profile!;
        Assert.Empty(first.Favorites);
        await store.UpdateAsync(p => p with { Favorites = ["VideoLAN.VLC", "7zip.7zip"] });

        Assert.Empty((await store.RegisterAsync("Second", "test-password")).Profile!.Favorites);
        Assert.Equal(["VideoLAN.VLC", "7zip.7zip"], (await Open().SignInAsync("First", "test-password")).Profile!.Favorites);
    }

    [Fact]
    public async Task Accounts_from_before_favorites_still_open()
    {
        await Open().RegisterAsync("Sample", "test-password");
        string old = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(FilePath), "\"Favorites\": \\[\\],\\s*", "");
        Assert.DoesNotContain("Favorites", old);
        File.WriteAllText(FilePath, old);
        Assert.Empty((await Open().GetSignedInAsync())!.Favorites);
    }

    [Fact]
    public async Task Sign_in_checks_the_password()
    {
        LocalAccountStore store = Open();
        await store.RegisterAsync("Sample", "test-password");
        await store.SignOutAsync();

        Assert.Null((await store.SignInAsync("Sample", "wrong-password")).Profile);
        Assert.Null((await store.SignInAsync("Nobody", "test-password")).Profile);
        Assert.Null(await store.GetSignedInAsync());
        Assert.NotNull((await store.SignInAsync("sample", "test-password")).Profile);
    }

    [Theory]
    [InlineData("ab", "test-password")]
    [InlineData("Sample", "short")]
    public async Task Invalid_registration_is_refused(string name, string password) =>
        Assert.NotNull((await Open().RegisterAsync(name, password)).Error);

    [Fact]
    public async Task Duplicate_names_are_refused_and_deleted_accounts_are_gone()
    {
        LocalAccountStore store = Open();
        await store.RegisterAsync("Sample", "test-password");
        Assert.NotNull((await store.RegisterAsync("SAMPLE", "test-password")).Error);
        await store.DeleteAsync("");
        Assert.Null(await store.GetSignedInAsync());
        Assert.Null((await store.SignInAsync("Sample", "test-password")).Profile);
    }

    [Fact]
    public async Task Password_is_never_stored()
    {
        await Open().RegisterAsync("Sample", "test-password");
        Assert.DoesNotContain("test-password", File.ReadAllText(FilePath));
        Assert.NotEqual(PasswordHasher.Create("same").Hash, PasswordHasher.Create("same").Hash);
    }

    [Fact]
    public async Task Damaged_file_is_kept_aside()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "{ not json");
        Assert.Null(await Open().GetSignedInAsync());
        Assert.Single(Directory.GetFiles(_folder, "*.damaged-*"));
    }
}
