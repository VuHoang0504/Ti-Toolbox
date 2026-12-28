using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using TiToolbox.Core.Accounts;
using TiToolbox.Core.Language;

namespace TiToolbox.Core.Tests;

/// <summary>Accounts against a stand-in for Firebase. Each folder is one PC.</summary>
public sealed class OnlineAccountTests : IDisposable
{
    private const string Email = "sample@example.com", Password = "test-password";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"titoolbox-tests-{Guid.NewGuid():N}");
    private readonly FakeFirebase _firebase = new();

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private LocalAccountStore Local(string pc) => new(Path.Combine(_folder, pc, "accounts.json"));

    private OnlineAccountStore Open(string pc) => new(Local(pc),
        new FirebaseClient(Config, _firebase), Path.Combine(_folder, pc, "online.json"), new GoogleSignIn(Config, address => _ = _firebase.BrowseAsync(address), _firebase));

    private static FirebaseConfig Config => new("sample-project", "sample-key") { GoogleClientId = "sample.apps.googleusercontent.com" };

    private static UserProfile Mark(UserProfile profile, params string[] favorites) => profile with { Favorites = favorites };

    [Fact]
    public async Task Favorites_theme_and_language_reach_another_PC()
    {
        OnlineAccountStore first = Open("a");
        Assert.Null((await first.RegisterAsync(Email, Password)).Error);
        await first.UpdateAsync(p => Mark(p, "VideoLAN.VLC", "7zip.7zip") with { Theme = AppTheme.Dark, Language = AppLanguage.Chinese });
        await first.UpdateAsync(p => p with { SavedTweaks = new Dictionary<string, bool> { ["Location"] = false } });
        await first.SyncAsync(read: false);

        UserProfile other = (await Open("b").SignInAsync(Email, Password)).Profile!;
        Assert.Equal(["VideoLAN.VLC", "7zip.7zip"], other.Favorites);
        Assert.Equal((AppTheme.Dark, AppLanguage.Chinese), (other.Theme, other.Language));
        Assert.Null(other.SavedTweaks);
    }

    [Fact]
    public async Task Changes_from_two_PCs_are_combined()
    {
        OnlineAccountStore a = Open("a"), b = Open("b");
        await a.RegisterAsync(Email, Password);
        await a.UpdateAsync(p => Mark(p, "One", "Two"));
        await a.SyncAsync(read: true);
        await b.SignInAsync(Email, Password);

        await a.UpdateAsync(p => Mark(p, "One", "Two", "Three"));
        await b.UpdateAsync(p => Mark(p, "Two"));
        await b.UpdateAsync(p => p with { Theme = AppTheme.Light });
        await a.SyncAsync(read: true);
        await b.SyncAsync(read: true);
        await a.SyncAsync(read: true);

        foreach (OnlineAccountStore pc in new[] { a, b })
        {
            UserProfile profile = (await pc.GetSignedInAsync())!;
            Assert.Equal(["Three", "Two"], profile.Favorites.Order());
            Assert.Equal(AppTheme.Light, profile.Theme);
        }
    }

    [Fact]
    public async Task Changes_made_offline_are_kept_and_sent_later()
    {
        OnlineAccountStore store = Open("a");
        await store.RegisterAsync(Email, Password);
        _firebase.Online = false;
        await store.UpdateAsync(p => Mark(p, "One"));
        await store.SyncAsync(read: true);
        Assert.Equal(SyncState.Offline, store.State);

        OnlineAccountStore restarted = Open("a");
        Assert.Equal(["One"], (await restarted.GetSignedInAsync())!.Favorites);
        _firebase.Online = true;
        await restarted.SyncAsync(read: true);
        Assert.Equal(SyncState.Synced, restarted.State);
        Assert.Equal(["One"], (await restarted.GetSignedInAsync())!.Favorites);
        Assert.Equal(["One"], (await Open("b").SignInAsync(Email, Password)).Profile!.Favorites);
    }

    [Fact]
    public async Task Changes_during_a_sync_are_not_lost()
    {
        OnlineAccountStore store = Open("a");
        await store.RegisterAsync(Email, Password);
        await store.UpdateAsync(p => Mark(p, "One", "Two"));
        _firebase.BeforeAnswer = async () =>
        {
            _firebase.BeforeAnswer = null;
            await store.UpdateAsync(p => Mark(p, "Two", "Three"));
        };
        await store.SyncAsync(read: true);
        Assert.Equal(["Three", "Two"], (await store.GetSignedInAsync())!.Favorites.Order());
        await store.SyncAsync(read: true);
        Assert.Equal(["Three", "Two"], (await Open("b").SignInAsync(Email, Password)).Profile!.Favorites.Order());
    }

    [Fact]
    public async Task Refused_sign_ins_say_why()
    {
        OnlineAccountStore store = Open("a");
        Assert.NotNull((await store.RegisterAsync("no-email", Password)).Error);
        Assert.NotNull((await store.RegisterAsync(Email, "short")).Error);
        await store.RegisterAsync(Email, Password);
        await store.SignOutAsync();
        Assert.Null(await store.GetSignedInAsync());

        Assert.Equal("This email already has an account.", (await store.RegisterAsync(Email, Password)).Error);
        Assert.Equal("The email or password is incorrect.", (await store.SignInAsync(Email, "wrong-password")).Error);
        Assert.Null(await store.SendPasswordResetAsync(Email));
        _firebase.Online = false;
        Assert.Equal("No internet connection. Try again later.", (await store.SignInAsync(Email, Password)).Error);
    }

    [Fact]
    public async Task Ended_session_signs_out_but_keeps_unsent_changes()
    {
        OnlineAccountStore store = Open("a");
        await store.RegisterAsync(Email, Password);
        await store.UpdateAsync(p => Mark(p, "One"));
        _firebase.EndSessions();
        OnlineAccountStore restarted = Open("a");
        await restarted.SyncAsync(read: true);
        Assert.Equal(SyncState.SignInAgain, restarted.State);
        Assert.Null(await restarted.GetSignedInAsync());
        Assert.Equal(["One"], (await restarted.SignInAsync(Email, Password)).Profile!.Favorites);
    }

    [Fact]
    public async Task Account_on_this_PC_moves_into_the_new_account()
    {
        LocalAccountStore local = Local("a");
        await local.RegisterAsync("Sample", Password);
        await local.UpdateAsync(p => Mark(p, "One") with { Theme = AppTheme.Dark });

        UserProfile moved = (await Open("a").RegisterAsync(Email, Password)).Profile!;
        Assert.Equal(Email, moved.UserName);
        Assert.Equal(["One"], (await Open("b").SignInAsync(Email, Password)).Profile!.Favorites);
        Assert.Null(await local.GetSignedInAsync());
    }

    [Fact]
    public async Task Deleting_needs_the_password_and_removes_everything()
    {
        OnlineAccountStore store = Open("a");
        await store.RegisterAsync(Email, Password);
        await store.UpdateAsync(p => Mark(p, "One"));
        await store.SyncAsync(read: false);
        Assert.NotNull(await store.DeleteAsync("wrong-password"));
        Assert.NotNull(await store.GetSignedInAsync());

        Assert.Null(await store.DeleteAsync(Password));
        Assert.Null(await store.GetSignedInAsync());
        Assert.Empty(_firebase.Documents);
        Assert.Empty(_firebase.Accounts);
        Assert.DoesNotContain(Email, File.ReadAllText(Path.Combine(_folder, "a", "online.json")));
    }

    [Fact]
    public async Task Google_creates_the_account_once_and_brings_favorites_to_another_PC()
    {
        LocalAccountStore local = Local("a");
        await local.RegisterAsync("Sample", Password);
        await local.UpdateAsync(p => Mark(p, "One"));

        OnlineAccountStore a = Open("a"), b = Open("b");
        Assert.Equal(["One"], (await a.SignInWithGoogleAsync(default)).Profile!.Favorites);
        UserProfile other = (await b.SignInWithGoogleAsync(default)).Profile!;
        Assert.Equal((Email, "One"), (other.UserName, Assert.Single(other.Favorites)));
        Assert.True(await b.UsesGoogleAsync());
        Assert.Single(_firebase.Accounts);
    }

    [Fact]
    public async Task Google_and_a_password_lead_to_the_same_account()
    {
        OnlineAccountStore store = Open("a");
        await store.RegisterAsync(Email, Password);
        await store.UpdateAsync(p => Mark(p, "One"));
        await store.SignOutAsync();
        Assert.Equal(["One"], (await store.SignInWithGoogleAsync(default)).Profile!.Favorites);
        Assert.True(await store.UsesGoogleAsync());
        await store.SignInAsync(Email, Password);
        Assert.False(await store.UsesGoogleAsync());
    }

    [Fact]
    public async Task Google_sign_in_can_be_declined_or_cancelled()
    {
        OnlineAccountStore store = Open("a");
        _firebase.GoogleAnswer = "error=access_denied";
        Assert.Equal("Signing in with Google was cancelled.", (await store.SignInWithGoogleAsync(default)).Error);

        _firebase.GoogleAnswer = null; // the browser window stays open
        using CancellationTokenSource cancel = new(200);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SignInWithGoogleAsync(cancel.Token));
        Assert.Null(await store.GetSignedInAsync());
        Assert.Empty(_firebase.Accounts);
    }

    [Fact]
    public async Task Answers_that_were_not_asked_for_are_ignored()
    {
        _firebase.Forge = true;
        OnlineAccountStore store = Open("a");
        Assert.Equal(Email, (await store.SignInWithGoogleAsync(default)).Profile!.UserName);
        Assert.Equal(HttpStatusCode.NotFound, _firebase.ForgedReply);
    }

    [Fact]
    public async Task Google_people_delete_their_account_only_with_the_same_Google_account()
    {
        OnlineAccountStore store = Open("a");
        await store.SignInWithGoogleAsync(default);
        _firebase.GoogleEmail = "other@example.com";
        Assert.Equal("That is a different Google account.", await store.DeleteWithGoogleAsync(default));
        Assert.Equal([Email], _firebase.Accounts.Keys);
        Assert.NotNull(await store.GetSignedInAsync());

        _firebase.GoogleEmail = Email;
        Assert.Null(await store.DeleteWithGoogleAsync(default));
        Assert.Empty(_firebase.Accounts);
        Assert.Empty(_firebase.Documents);
        Assert.Null(await store.GetSignedInAsync());
    }

    [Fact]
    public async Task Refused_data_is_reported_and_kept()
    {
        OnlineAccountStore store = Open("a");
        _firebase.RefuseData = true;
        Assert.NotNull((await store.RegisterAsync(Email, Password)).Profile);
        Assert.Equal(SyncState.Failed, store.State);
        await store.UpdateAsync(p => Mark(p, "One"));
        _firebase.RefuseData = false;
        await store.SyncAsync(read: true);
        Assert.Equal(SyncState.Synced, store.State);
        Assert.Equal(["One"], (await Open("b").SignInAsync(Email, Password)).Profile!.Favorites);
    }

    [Fact]
    public async Task Password_and_session_are_not_readable_on_disk()
    {
        await Open("a").RegisterAsync(Email, Password);
        string file = File.ReadAllText(Path.Combine(_folder, "a", "online.json"));
        Assert.DoesNotContain(Password, file);
        Assert.DoesNotContain("refresh-", file);
        Assert.DoesNotContain("id-", file);
    }

    [Theory]
    [InlineData("{ \"projectId\": \"\", \"apiKey\": \"\" }", false)]
    [InlineData("{ \"projectId\": \"my-project-1\", \"apiKey\": \"AIzaSample_key-123\" }", true)]
    [InlineData("{ \"projectId\": \"my/project\", \"apiKey\": \"AIzaSample_key-123\" }", false)]
    [InlineData("not json", false)]
    public void Config_is_used_only_when_complete(string json, bool expected)
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "firebase.json");
        File.WriteAllText(path, json);
        Assert.Equal(expected, FirebaseConfig.Load(path) is not null);
    }

    /// <summary>Answers like the parts of Firebase that the app uses, including its access rule.</summary>
    private sealed class FakeFirebase : HttpMessageHandler
    {
        public Dictionary<string, (string Id, string Password)> Accounts { get; } = [];
        public Dictionary<string, JsonObject> Documents { get; } = [];
        public bool Online { get; set; } = true;
        public bool RefuseData { get; set; }
        public Func<Task>? BeforeAnswer { get; set; }
        public string GoogleEmail { get; set; } = Email;
        public string? GoogleAnswer { get; set; } = "code=sample%2Fcode";
        public bool Forge { get; set; }
        public HttpStatusCode ForgedReply { get; private set; }
        private Dictionary<string, string> _asked = [];
        private int _generation;

        public void EndSessions() => _generation++;

        private static Dictionary<string, string> Parse(string form) =>
            form.Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

        /// <summary>The person and their browser at Google's page.</summary>
        public async Task BrowseAsync(string address)
        {
            Assert.InRange(address.Length, 1, 200); // Explorer cuts off long ones
            using HttpClient browser = new(new SocketsHttpHandler { AllowAutoRedirect = false });
            Uri google = (await browser.GetAsync(address)).Headers.Location!;
            Assert.Equal("accounts.google.com", google.Host);
            _asked = Parse(google.Query[1..]);
            Assert.Equal(("code", "S256", "openid email"), (_asked["response_type"], _asked["code_challenge_method"], _asked["scope"]));
            if (Forge) ForgedReply = (await browser.GetAsync($"{_asked["redirect_uri"]}/?code=forged&state=guess")).StatusCode;
            if (GoogleAnswer is not null) (await browser.GetAsync($"{_asked["redirect_uri"]}/?state={_asked["state"]}&{GoogleAnswer}")).EnsureSuccessStatusCode();
        }

        private HttpResponseMessage Google(string body)
        {
            Dictionary<string, string> sent = Parse(body);
            string challenge = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(sent["code_verifier"])))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            Assert.Equal(_asked["code_challenge"], challenge);
            Assert.Equal(("sample/code", _asked["redirect_uri"]), (sent["code"], sent["redirect_uri"]));
            Assert.DoesNotContain("client_secret", sent.Keys);
            return Answer(new JsonObject { ["id_token"] = "google-" + GoogleEmail });
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!Online) throw new HttpRequestException("offline");
            string path = request.RequestUri!.AbsolutePath, body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            HttpResponseMessage answer = request.RequestUri.Host switch
            {
                "identitytoolkit.googleapis.com" => Auth(path.Split(':')[^1], JsonNode.Parse(body)!),
                "securetoken.googleapis.com" => Refresh(body),
                "oauth2.googleapis.com" => Google(body),
                _ => Data(request, path, body),
            };
            if (BeforeAnswer is { } wait) await wait();
            return answer;
        }

        private static HttpResponseMessage Answer(JsonNode body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Refuse(string reason, HttpStatusCode status = HttpStatusCode.BadRequest) =>
            Answer(new JsonObject { ["error"] = new JsonObject { ["code"] = (int)status, ["message"] = reason } }, status);

        private HttpResponseMessage Auth(string action, JsonNode body)
        {
            string email = (string?)body["email"] ?? "", password = (string?)body["password"] ?? "";
            bool isNew = false;
            switch (action)
            {
                case "signUp":
                    if (!Accounts.TryAdd(email, ($"user{Accounts.Count}", password))) return Refuse("EMAIL_EXISTS");
                    break;
                case "signInWithPassword":
                    if (!Accounts.TryGetValue(email, out var known) || known.Password != password) return Refuse("INVALID_LOGIN_CREDENTIALS");
                    break;
                case "signInWithIdp":
                    Dictionary<string, string> post = Parse((string)body["postBody"]!);
                    Assert.Equal("google.com", post["providerId"]);
                    email = post["id_token"]["google-".Length..];
                    isNew = Accounts.TryAdd(email, ($"user{Accounts.Count}", ""));
                    break;
                case "delete":
                    string id = ((string)body["idToken"]!)["id-".Length..];
                    Accounts.Remove(Accounts.First(a => a.Value.Id == id).Key);
                    return Answer(new JsonObject());
                default:
                    return Answer(new JsonObject());
            }
            string user = Accounts[email].Id;
            return Answer(new JsonObject { ["localId"] = user, ["idToken"] = $"id-{user}", ["refreshToken"] = $"refresh-{_generation}-{user}", ["expiresIn"] = "3600", ["email"] = email, ["isNewUser"] = isNew });
        }

        private HttpResponseMessage Refresh(string body)
        {
            string[] token = body.Split("refresh_token=")[^1].Split('-');
            if (token[1] != _generation.ToString()) return Refuse("TOKEN_EXPIRED");
            return Answer(new JsonObject { ["user_id"] = token[2], ["id_token"] = $"id-{token[2]}", ["refresh_token"] = $"refresh-{_generation}-{token[2]}", ["expires_in"] = "3600" });
        }

        private HttpResponseMessage Data(HttpRequestMessage request, string path, string body)
        {
            string user = request.Headers.Authorization!.Parameter!["id-".Length..];
            if (RefuseData) return Refuse("Missing or insufficient permissions.", HttpStatusCode.Forbidden);
            if (request.Method == HttpMethod.Post)
            {
                foreach (JsonNode? write in JsonNode.Parse(body)!["writes"]!.AsArray())
                {
                    string name = (string)write!["update"]!["name"]!;
                    Assert.Equal($"projects/sample-project/databases/(default)/documents/users/{user}", name);
                    if (!Documents.TryGetValue(user, out JsonObject? document)) Documents[user] = document = [];
                    foreach ((string field, JsonNode? value) in write["update"]!["fields"]!.AsObject()) document[field] = value!.DeepClone();
                    Assert.NotNull(write["updateMask"]);
                    if (write["updateTransforms"]?[0] is not JsonNode transform) continue;
                    List<string> list = [.. (document["favorites"]?["arrayValue"]?["values"] as JsonArray ?? []).Select(v => (string)v!["stringValue"]!)];
                    if (transform["appendMissingElements"] is JsonNode add) list.AddRange(Strings(add).Except(list).ToList());
                    if (transform["removeAllFromArray"] is JsonNode remove) list = [.. list.Except(Strings(remove))];
                    document["favorites"] = new JsonObject { ["arrayValue"] = new JsonObject { ["values"] = new JsonArray([.. list.Select(i => (JsonNode)new JsonObject { ["stringValue"] = i })]) } };
                }
                return Answer(new JsonObject());
            }
            Assert.EndsWith($"/users/{user}", path);
            if (request.Method == HttpMethod.Delete)
            {
                Documents.Remove(user);
                return Answer(new JsonObject());
            }
            return Documents.TryGetValue(user, out JsonObject? found)
                ? Answer(new JsonObject { ["fields"] = found.DeepClone() })
                : Refuse($"Document \"{path}\" not found.", HttpStatusCode.NotFound);
        }

        private static IEnumerable<string> Strings(JsonNode list) => list["values"]!.AsArray().Select(v => (string)v!["stringValue"]!);
    }
}
