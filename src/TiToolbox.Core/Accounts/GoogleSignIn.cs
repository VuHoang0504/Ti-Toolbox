using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Accounts;

/// <summary>
/// Google's sign-in for desktop apps: the person signs in with their own browser, and Google
/// sends the answer to a port that is open on this PC only while they do. The app never sees
/// their Google password.
/// </summary>
public sealed class GoogleSignIn(FirebaseConfig config, Action<string> openBrowser, HttpMessageHandler? handler = null)
{
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(5);
    private readonly HttpClient _http = new(handler ?? new SocketsHttpHandler()) { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Returns Google's proof of who signed in, and the address it was sent to.</summary>
    public async Task<(string IdToken, string Address)> RunAsync(CancellationToken cancel)
    {
        string state = RandomText(), verifier = RandomText();
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        string address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        string google = config.GoogleSignInUrl + "?" + Form(new()
        {
            ["client_id"] = config.GoogleClientId,
            ["redirect_uri"] = address,
            ["response_type"] = "code",
            ["scope"] = "openid email",
            ["state"] = state,
            ["code_challenge"] = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
            ["code_challenge_method"] = "S256",
            ["prompt"] = "select_account",
            ["hl"] = Loc.Tag == "zh-Hans" ? "zh-CN" : Loc.Tag,
        });

        // Explorer cuts off long addresses, so the browser opens a short one here that leads to Google.
        string start = "/" + RandomText();
        openBrowser(address + start);

        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Patience);
        string code;
        try { code = await WaitForCodeAsync(listener, start, google, state, limit.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new FirebaseException(FirebaseProblem.Refused, Loc.T("Signing in with Google was cancelled."));
        }
        return (await ExchangeAsync(code, verifier, address, cancel).ConfigureAwait(false), address);
    }

    private static async Task<string> WaitForCodeAsync(TcpListener listener, string start, string google, string state, CancellationToken cancel)
    {
        while (true)
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(cancel).ConfigureAwait(false);
            try
            {
                using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(TimeSpan.FromSeconds(3));
                NetworkStream stream = client.GetStream();
                string line = await ReadFirstLineAsync(stream, limit.Token).ConfigureAwait(false);
                if (line.StartsWith($"GET {start} ", StringComparison.Ordinal))
                {
                    await ReplyAsync(stream, $"302 Found\r\nLocation: {google}", "", limit.Token).ConfigureAwait(false);
                    continue;
                }
                Dictionary<string, string> answer = ReadQuery(line);

                // Browsers also ask for an icon, and other programs could knock on the port.
                bool ours = answer.GetValueOrDefault("state") == state;
                string? code = ours ? answer.GetValueOrDefault("code") : null;
                bool finished = ours && (code is not null || answer.ContainsKey("error"));
                await (finished
                    ? ReplyAsync(stream, "200 OK", Page(code is not null), limit.Token)
                    : ReplyAsync(stream, "404 Not Found", "", limit.Token)).ConfigureAwait(false);
                if (!finished) continue;
                if (code is not null) return code;
                Log.Info($"Google sign-in ended with {answer["error"]}");
                throw new FirebaseException(FirebaseProblem.Refused, Loc.T("Signing in with Google was cancelled."));
            }
            catch (Exception ex) when (ex is IOException || (ex is OperationCanceledException && !cancel.IsCancellationRequested))
            {
                // A connection that sent nothing; browsers open some in advance.
            }
        }
    }

    private static async Task<string> ReadFirstLineAsync(NetworkStream stream, CancellationToken cancel)
    {
        byte[] buffer = new byte[8192];
        int length = 0;
        while (length < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(length), cancel).ConfigureAwait(false);
            if (read == 0) break;
            length += read;
            string text = Encoding.ASCII.GetString(buffer, 0, length);
            // Wait for the whole request: closing earlier can drop the reply.
            if (text.Contains("\r\n\r\n")) return text[..text.IndexOf("\r\n", StringComparison.Ordinal)];
        }
        return "";
    }

    /// <summary>From a line such as "GET /?state=...&amp;code=... HTTP/1.1".</summary>
    private static Dictionary<string, string> ReadQuery(string line)
    {
        Dictionary<string, string> values = [];
        string[] parts = line.Split(' ');
        if (parts.Length < 2 || parts[0] != "GET" || !parts[1].StartsWith("/?")) return values;
        foreach (string pair in parts[1][2..].Split('&'))
        {
            string[] sides = pair.Split('=', 2);
            if (sides.Length == 2) values[sides[0]] = Uri.UnescapeDataString(sides[1].Replace('+', ' '));
        }
        return values;
    }

    private static string Page(bool signedIn)
    {
        string text = WebUtility.HtmlEncode(signedIn
            ? Loc.T("You can close this tab and return to Ti Toolbox.")
            : Loc.T("Signing in with Google was cancelled."));
        return $"<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Ti Toolbox</title></head><body style=\"font:18px 'Segoe UI',sans-serif;text-align:center;margin-top:20vh\"><h1>Ti Toolbox</h1><p>{text}</p></body></html>";
    }

    private static async Task ReplyAsync(NetworkStream stream, string status, string page, CancellationToken cancel)
    {
        byte[] body = Encoding.UTF8.GetBytes(page);
        string head = $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancel).ConfigureAwait(false);
        await stream.WriteAsync(body, cancel).ConfigureAwait(false);
    }

    private async Task<string> ExchangeAsync(string code, string verifier, string address, CancellationToken cancel)
    {
        Dictionary<string, string> values = new()
        {
            ["client_id"] = config.GoogleClientId,
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = address,
        };
        if (config.GoogleClientSecret.Length > 0) values["client_secret"] = config.GoogleClientSecret;
        try
        {
            using FormUrlEncodedContent content = new(values);
            using HttpResponseMessage response = await _http.PostAsync(config.GoogleTokenUrl, content, cancel).ConfigureAwait(false);
            JsonNode? answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
            if (response.IsSuccessStatusCode && (string?)answer?["id_token"] is string token) return token;
            Log.Error($"Google sign-in failed: {(int)response.StatusCode} {answer?["error"]} {answer?["error_description"]}");
        }
        catch (JsonException ex) { Log.Error("Google sign-in gave an unreadable answer", ex); }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new FirebaseException(FirebaseProblem.Offline, Loc.T("No internet connection. Try again later."));
        }
        throw new FirebaseException(FirebaseProblem.Unavailable, Loc.T("Signing in with Google did not work. See the log for details."));
    }

    private static string Form(Dictionary<string, string> values) =>
        string.Join('&', values.Select(v => $"{v.Key}={Uri.EscapeDataString(v.Value)}"));

    private static string RandomText() => Base64Url(RandomNumberGenerator.GetBytes(32));
    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
