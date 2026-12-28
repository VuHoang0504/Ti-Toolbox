using Microsoft.UI.Xaml;
using TiToolbox.Core.Accounts;
using TiToolbox.Core.Platform;
using TiToolbox.Core.Software;
using TiToolbox.Services;

namespace TiToolbox;

public partial class App : Application
{
    public static MainWindow Window { get; private set; } = null!;
    public static Session Session { get; } = new(OpenAccounts());
    public static TweakList Tweaks { get; } = new();
    public static SoftwareInstaller Software { get; } = new(new WingetService());

    /// <summary>Accounts are online when firebase.json names a project, and on this PC otherwise.</summary>
    private static IAccountStore OpenAccounts()
    {
        LocalAccountStore local = new(Path.Combine(AppPaths.Data, "accounts.json"));
        FirebaseConfig? config = FirebaseConfig.Load(Path.Combine(AppContext.BaseDirectory, "Assets", "firebase.json"));
#if DEBUG
        // The variables of the Firebase emulator, for trying accounts without a real project.
        if (Environment.GetEnvironmentVariable("FIREBASE_AUTH_EMULATOR_HOST") is string auth && Environment.GetEnvironmentVariable("FIRESTORE_EMULATOR_HOST") is string data)
        {
            config = new FirebaseConfig("demo-titoolbox", "demo-api-key")
            {
                AuthUrl = $"http://{auth}/identitytoolkit.googleapis.com",
                TokenUrl = $"http://{auth}/securetoken.googleapis.com",
                DataUrl = $"http://{data}",
                GoogleClientId = "demo",
                GoogleSignInUrl = $"http://{auth}/google/sign-in",
                GoogleTokenUrl = $"http://{auth}/google/token",
            };
        }
#endif
        if (config is null) return local;
        GoogleSignIn? google = config.GoogleClientId.Length == 0 ? null : new(config,
            address => Window.DispatcherQueue.TryEnqueue(async () => await Launcher.OpenAsync(address)));
        return new OnlineAccountStore(local, new FirebaseClient(config), Path.Combine(AppPaths.Data, "online.json"), google);
    }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Log.Error($"Unhandled: {e.Message}", e.Exception);
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
#if DEBUG
        // Lets every toggle be tried without changing Windows; see README.
        RegistryRoot.Sandbox = Environment.GetEnvironmentVariable("TITOOLBOX_SANDBOX");
        if (RegistryRoot.Sandbox is not null) Log.FilePath = Path.Combine(Path.GetTempPath(), "TiToolbox.sandbox.log");
#endif
        Window = new MainWindow();
        try { await Session.LoadAsync(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Could not load accounts", ex); }
        Window.ApplyTheme(Session.Theme);
        Window.ApplyLanguage(Session.Language);
        Window.ShowHome();
        Window.Activate();
        _ = Session.SyncAsync(read: true);
        await Tweaks.RefreshAsync();
    }
}
