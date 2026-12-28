using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Accounts;

/// <summary>The Firebase project from Assets\firebase.json. The API key only names the project; it is not a secret.</summary>
public sealed partial record FirebaseConfig(string ProjectId, string ApiKey)
{
    public string AuthUrl { get; init; } = "https://identitytoolkit.googleapis.com";
    public string TokenUrl { get; init; } = "https://securetoken.googleapis.com";
    public string DataUrl { get; init; } = "https://firestore.googleapis.com";
    public string GoogleSignInUrl { get; init; } = "https://accounts.google.com/o/oauth2/v2/auth";
    public string GoogleTokenUrl { get; init; } = "https://oauth2.googleapis.com/token";

    /// <summary>The OAuth client of type "Desktop app". Without it, there is no Google button.</summary>
    public string GoogleClientId { get; init; } = "";

    /// <summary>Only for clients that Google asks it for. Anyone can read it in a desktop app, so Google does not rely on it.</summary>
    public string GoogleClientSecret { get; init; } = "";

    /// <summary>Null while no project is filled in; accounts then stay on this PC.</summary>
    public static FirebaseConfig? Load(string path)
    {
        try
        {
            Dictionary<string, string> values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [];
            string project = values.GetValueOrDefault("projectId", "").Trim(), key = values.GetValueOrDefault("apiKey", "").Trim();
            if (project.Length == 0 && key.Length == 0) return null;
            if (ProjectName().IsMatch(project) && KeyText().IsMatch(key))
            {
                string google = values.GetValueOrDefault("googleClientId", "").Trim();
                if (google.Length > 0 && !google.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal))
                {
                    Log.Error("The googleClientId in firebase.json is not valid; the Google button is hidden");
                    google = "";
                }
                return new FirebaseConfig(project, key)
                {
                    GoogleClientId = google,
                    GoogleClientSecret = values.GetValueOrDefault("googleClientSecret", "").Trim(),
                };
            }
            Log.Error("firebase.json needs a valid projectId and apiKey; accounts stay on this PC");
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            Log.Error("firebase.json could not be loaded; accounts stay on this PC", ex);
        }
        return null;
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{4,29}$")]
    private static partial Regex ProjectName();
    [GeneratedRegex("^[A-Za-z0-9_-]{10,100}$")]
    private static partial Regex KeyText();
}

public enum FirebaseProblem { Offline, SessionEnded, Refused, Unavailable }

/// <summary>The message is ready to show.</summary>
public sealed class FirebaseException(FirebaseProblem problem, string message) : Exception(message)
{
    public FirebaseProblem Problem => problem;
}

public sealed record FirebaseSession(string UserId, string IdToken, string RefreshToken, DateTimeOffset Expires);

/// <summary>What is stored online. A null value was never saved.</summary>
public sealed record OnlineProfile(IReadOnlyList<string> Favorites, AppTheme? Theme, AppLanguage? Language);

/// <summary>What to change online. A null value stays as it is.</summary>
public sealed record OnlineChange(IReadOnlyList<string> Added, IReadOnlyList<string> Removed, AppTheme? Theme, AppLanguage? Language);

/// <summary>Firebase Authentication and Firestore over their REST interfaces.</summary>
public sealed class FirebaseClient(FirebaseConfig config, HttpMessageHandler? handler = null)
{
    private readonly HttpClient _http = new(handler ?? new SocketsHttpHandler()) { Timeout = TimeSpan.FromSeconds(15) };

    public Task<FirebaseSession> RegisterAsync(string email, string password) => EnterAsync("signUp", email, password);
    public Task<FirebaseSession> SignInAsync(string email, string password) => EnterAsync("signInWithPassword", email, password);

    /// <summary>Creates the account at the first sign-in.</summary>
    public async Task<(FirebaseSession Session, string Email, bool IsNew)> SignInWithGoogleAsync(string googleIdToken, string address)
    {
        JsonNode answer = await AuthAsync("signInWithIdp", new JsonObject
        {
            ["postBody"] = $"id_token={Uri.EscapeDataString(googleIdToken)}&providerId=google.com",
            ["requestUri"] = address,
            ["returnSecureToken"] = true,
        }).ConfigureAwait(false);
        if ((bool?)answer["needConfirmation"] == true)
            throw new FirebaseException(FirebaseProblem.Refused, Loc.T("This email already has an account. Sign in with its password."));
        return (Session(answer), Text(answer, "email"), (bool?)answer["isNewUser"] == true);
    }

    private static FirebaseSession Session(JsonNode answer) =>
        new(Text(answer, "localId"), Text(answer, "idToken"), Text(answer, "refreshToken"), Expiry(answer, "expiresIn"));

    private async Task<FirebaseSession> EnterAsync(string action, string email, string password)
    {
        JsonNode answer = await AuthAsync(action, new JsonObject { ["email"] = email, ["password"] = password, ["returnSecureToken"] = true }).ConfigureAwait(false);
        return Session(answer);
    }

    public Task SendPasswordResetAsync(string email) =>
        AuthAsync("sendOobCode", new JsonObject { ["requestType"] = "PASSWORD_RESET", ["email"] = email });

    public Task DeleteAccountAsync(string idToken) => AuthAsync("delete", new JsonObject { ["idToken"] = idToken });

    public async Task<FirebaseSession> RefreshAsync(string refreshToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, $"{config.TokenUrl}/v1/token?key={config.ApiKey}")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken }),
        };
        JsonNode answer = await SendAsync("refresh", request).ConfigureAwait(false);
        return new FirebaseSession(Text(answer, "user_id"), Text(answer, "id_token"), Text(answer, "refresh_token"), Expiry(answer, "expires_in"));
    }

    /// <summary>Null when nothing was saved for this person yet.</summary>
    public async Task<OnlineProfile?> ReadAsync(string userId, string idToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"{config.DataUrl}/v1/{DocumentName(userId)}");
        JsonNode? fields;
        try
        {
            fields = (await SendAsync("read", request, idToken, mayBeMissing: true).ConfigureAwait(false))["fields"];
        }
        catch (KeyNotFoundException) { return null; }
        IEnumerable<string?> favorites = (fields?["favorites"]?["arrayValue"]?["values"] as JsonArray ?? []).Select(v => (string?)v?["stringValue"]);
        return new OnlineProfile([.. favorites.OfType<string>()], Choice<AppTheme>(fields, "theme"), Choice<AppLanguage>(fields, "language"));
    }

    /// <summary>
    /// Adds and removes single favorites instead of replacing the list, so changes made on
    /// another PC in the meantime are kept.
    /// </summary>
    public async Task WriteAsync(string userId, string idToken, OnlineChange change)
    {
        JsonObject fields = [];
        if (change.Theme is AppTheme theme) fields["theme"] = Value(theme.ToString());
        if (change.Language is AppLanguage language) fields["language"] = Value(language.ToString());

        // One write carries one change to the list, so adding and removing are separate writes.
        JsonArray writes = [];
        if (fields.Count > 0) writes.Add(Write(fields));
        if (change.Added.Count > 0) writes.Add(Write([], "appendMissingElements", change.Added));
        if (change.Removed.Count > 0) writes.Add(Write([], "removeAllFromArray", change.Removed));
        if (writes.Count == 0) return;
        using HttpRequestMessage request = new(HttpMethod.Post, $"{config.DataUrl}/v1/{DatabaseName}/documents:commit")
        {
            Content = Json(new JsonObject { ["writes"] = writes }),
        };
        await SendAsync("write", request, idToken).ConfigureAwait(false);

        JsonObject Write(JsonObject values, string? transform = null, IReadOnlyList<string>? favorites = null)
        {
            JsonObject write = new()
            {
                ["update"] = new JsonObject { ["name"] = DocumentName(userId), ["fields"] = values },
                // Without a mask, the write would replace the whole document.
                ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray([.. values.Select(f => (JsonNode)f.Key)]) },
            };
            if (transform is not null)
            {
                write["updateTransforms"] = new JsonArray(new JsonObject
                {
                    ["fieldPath"] = "favorites",
                    [transform] = new JsonObject { ["values"] = new JsonArray([.. favorites!.Select(Value)]) },
                });
            }
            return write;
        }
    }

    public async Task DeleteDataAsync(string userId, string idToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Delete, $"{config.DataUrl}/v1/{DocumentName(userId)}");
        await SendAsync("delete data", request, idToken).ConfigureAwait(false);
    }

    private string DatabaseName => $"projects/{config.ProjectId}/databases/(default)";
    private string DocumentName(string userId) => $"{DatabaseName}/documents/users/{Uri.EscapeDataString(userId)}";

    private async Task<JsonNode> AuthAsync(string action, JsonObject body)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, $"{config.AuthUrl}/v1/accounts:{action}?key={config.ApiKey}") { Content = Json(body) };
        // Firebase writes its emails in this language.
        request.Headers.Add("X-Firebase-Locale", Loc.Tag == "zh-Hans" ? "zh-CN" : Loc.Tag);
        return await SendAsync(action, request).ConfigureAwait(false);
    }

    private async Task<JsonNode> SendAsync(string action, HttpRequestMessage request, string? idToken = null, bool mayBeMissing = false)
    {
        if (idToken is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", idToken);
        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request).ConfigureAwait(false);
            JsonNode answer = Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (response.IsSuccessStatusCode) return answer;
            string reason = answer is JsonObject && answer["error"] is JsonObject error ? (string?)error["message"] ?? "" : "";
            // The same status also means that the project has no database yet.
            if (mayBeMissing && response.StatusCode == HttpStatusCode.NotFound && !reason.Contains("database", StringComparison.OrdinalIgnoreCase))
                throw new KeyNotFoundException();
            throw Explain(action, (int)response.StatusCode, reason);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            Log.Info($"Firebase {action}: no connection ({ex.Message})");
            throw new FirebaseException(FirebaseProblem.Offline, Loc.T("No internet connection. Try again later."));
        }
    }

    private static FirebaseException Explain(string action, int status, string reason)
    {
        // Some reasons continue with details, as in "WEAK_PASSWORD : Password should be...".
        string code = reason.Split(' ', ':')[0];
        FirebaseException Refuse(string text) => new(FirebaseProblem.Refused, text);
        switch (code)
        {
            case "EMAIL_EXISTS": return Refuse(Loc.T("This email already has an account."));
            case "INVALID_EMAIL" or "MISSING_EMAIL": return Refuse(Loc.T("Enter a valid email address."));
            case "INVALID_LOGIN_CREDENTIALS" or "EMAIL_NOT_FOUND" or "INVALID_PASSWORD" or "MISSING_PASSWORD":
                return Refuse(Loc.T("The email or password is incorrect."));
            case "WEAK_PASSWORD" or "PASSWORD_DOES_NOT_MEET_REQUIREMENTS": return Refuse(Loc.T("Choose a stronger password."));
            case "TOO_MANY_ATTEMPTS_TRY_LATER" or "QUOTA_EXCEEDED": return Refuse(Loc.T("Too many attempts. Try again later."));
            case "USER_DISABLED" when action != "refresh": return Refuse(Loc.T("This account has been disabled."));
            case "TOKEN_EXPIRED" or "USER_DISABLED" or "USER_NOT_FOUND" or "INVALID_REFRESH_TOKEN" or "INVALID_ID_TOKEN" or "CREDENTIAL_TOO_OLD_LOGIN_AGAIN":
                return new FirebaseException(FirebaseProblem.SessionEnded, Loc.T("Please sign in again."));
        }
        Log.Error($"Firebase {action} failed: {status} {reason}");
        return new FirebaseException(FirebaseProblem.Unavailable, Loc.T("The account service is not available. See the log for details."));
    }

    private static JsonNode Parse(string text)
    {
        try { return JsonNode.Parse(text) ?? new JsonObject(); }
        catch (JsonException) { return new JsonObject(); }
    }

    private static string Text(JsonNode answer, string name) => (string?)answer[name]
        ?? throw new FirebaseException(FirebaseProblem.Unavailable, Loc.T("The account service is not available. See the log for details."));

    private static DateTimeOffset Expiry(JsonNode answer, string name) =>
        DateTimeOffset.UtcNow.AddSeconds(int.TryParse(Text(answer, name), out int seconds) ? seconds : 0);

    private static T? Choice<T>(JsonNode? fields, string name) where T : struct, Enum =>
        Enum.TryParse((string?)fields?[name]?["stringValue"], out T value) && Enum.IsDefined(value) ? value : null;

    private static JsonNode Value(string text) => new JsonObject { ["stringValue"] = text };
    private static StringContent Json(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");
}
