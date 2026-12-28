# Ti Toolbox

[Tiếng Việt](README.md) | English

Ti Toolbox sets up Windows faster: install many apps in one go, switch Windows features on and off, and open Windows Settings pages quickly.

[Discord](https://discord.gg/VPP2HYTmg) · [GitHub](https://github.com/VuHoang0504)

![The Ti Toolbox home page, in Vietnamese](docs/home.png)

## Features

- **Software:** pick from 251 apps in 10 categories, such as Browsers, Development and Games, and install them with one button. Choose a category, search, or show only installed apps.
- **Favorites:** star the apps you use most to find them again quickly. Needs an account.
- **General Configuration:** 26 switches for Windows Update, AI features, file sharing, location, hibernation, Game Bar and more.
- **Interface Tweaks:** 28 options for the Start menu, context menu, File Explorer, animations and lock screen.
- **Windows Settings:** 18 shortcuts to Windows Settings pages.
- **Accounts:** sign in with Google or email to keep your favorites, theme and language on every PC. The app also works without signing in.
- **Languages and themes:** English, Vietnamese and Simplified Chinese; light or dark.

![The Software page, in Vietnamese](docs/software.png)

## Requirements

- 64-bit Windows 11, or Windows 10 version 2004 or later.
- Administrator rights, because the app changes Windows settings.
- winget, to install apps. It comes with Windows 11 and current Windows 10.

## Use

Open `TiToolbox.exe` in the app folder (`publish` if you build it yourself) and choose **Yes** when Windows asks for administrator rights. The one-file version needs nothing else.

The `.exe` is not digitally signed, so Windows SmartScreen may warn when it was downloaded from the internet. Only run a copy from a source you trust.

## Before you change settings

- This is version 0.1.0. Create a Windows restore point before changing many settings.
- If a change fails halfway, the app puts the earlier values back and says why.
- The app asks before turning off Windows Update, System Restore, Windows Hello or CPU idling.
- Some changes need Explorer or the PC to restart, or a new sign-in. The app tells you.
- **Restart Explorer** closes folder windows and stops file copies that are still running.

## Build

Built with C#, .NET 10 and WinUI 3. Needs the .NET 10 SDK or later.

```powershell
dotnet test tests\TiToolbox.Core.Tests
dotnet build src\TiToolbox                               # Debug: no administrator rights, most toggles locked
dotnet publish src\TiToolbox -c Release -o publish       # Release: asks for administrator rights
dotnet publish src\TiToolbox -c Release -p:PublishProfile=OneFile   # one file to share: dist\TiToolbox.exe
```

To use the `publish` version on another PC, copy the whole folder. The file in `dist` holds everything, including the `firebase.json` on your PC when you build, so people can sign in right away. It unpacks itself at the first start, which takes longer.

## Turn on online accounts (Firebase)

The free **Spark** plan is enough; no payment card is needed.

1. Create a project at [console.firebase.google.com](https://console.firebase.google.com).
2. Under **Authentication → Sign-in method**, enable **Email/Password**.
3. Under **Firestore Database**, choose **Create database**, keep the name `(default)` and pick **production mode**.
4. On Firestore's **Rules** tab, replace everything with the content of `firestore.rules` and choose **Publish**. Do not skip this: the rules keep each person's data to themselves.
5. In **Project settings**, add a **Web app** if there is none, and copy `projectId` and `apiKey` into `Assets\firebase.json`. If that file is missing, copy `firebase.example.json` first.

The `apiKey` only names the project, so it may be in the app. Never put a **service account** file in the app or on GitHub. With an empty `firebase.json`, accounts stay on each PC.

**Add the "Continue with Google" button** (optional):

1. In Firebase, open **Authentication → Sign-in method → Add new provider → Google**, enable it, pick a support email and choose **Save**.
2. Open [Google Cloud: Clients](https://console.cloud.google.com/auth/clients), pick the same project, choose **Create client** and the type **Desktop app**.
3. Copy the **Client ID** (it ends in `.apps.googleusercontent.com`) to `googleClientId`, and the **Client secret** to `googleClientSecret`, in `firebase.json`. While `googleClientId` is empty, the button is hidden.
4. Under **Audience** on that site, the status must be **In production**. With **Testing**, only the test users you list can sign in.

People sign in with their own browser, so the app never sees their Google password. Google requires the client secret to complete a sign-in, but does not treat it as a secret for the type **Desktop app**, because anyone with the app can read it. Still, keep `firebase.json` off GitHub.

## Change the links and apps

Edit these in `src\TiToolbox\Assets` and publish again, or edit the copies in `publish\Assets`.

- `links.json`: `https://` addresses for the GitHub and Discord cards. An empty one shows "Coming soon".
- `software.json`: the app list. Find an id with `winget search <name>`. `category` is one of the names on the Software page, such as `Browsers`.

| Field | Meaning |
| --- | --- |
| `name`, `id` | Shown name and exact winget id (required) |
| `source` | `winget` (default) or `msstore` |
| `icon` | PNG file name in `Assets\Apps`, without `.png`. Without it, the first letter is shown |
| `color` | Tile colour behind the logo or letter, such as `#4285F4` |
| `note` | Short line under the name |
| `detect` | Start of the name in Windows' installed apps, when winget does not recognise the app |
| `interactive` | `true` to show the app's own installer, for example to pick Visual Studio workloads |
| `runDownload` | `true` when winget only copies the installer, as for Roblox: Ti Toolbox starts it |
| `runAsUser` | `true` for installers that refuse administrator rights |

## Change or add a translation

The app is in English, Vietnamese and Simplified Chinese; people choose in Settings. `src\TiToolbox\Assets\Languages` has a file per language that maps each English text to its translation. Text that is missing there shows in English, and a test lists it. Keep places such as `{0}`. A new language also needs an entry in `AppLanguage` and `Loc.TagOf`, and in the list on the Settings page.

In code, write text as `Loc.T("Text")`; in XAML, `{services:T Key='Text'}`.

## Add a toggle

Add an entry to `src\TiToolbox.Core\Tweaks\TweakCatalog.cs`. `RegistryOperation` takes the value for on and for off; `null` means the value is absent. A toggle shows off when any operation with `Decides = true` is in its off state. For a feature that Windows leaves off, set `OffByDefault = true`, so a missing value also shows off. `Choices` shows a list instead of a switch. If a step fails, the engine puts every earlier value back.

To try toggles without changing Windows, start a Debug build with a stand-in for the registry, and delete that key afterwards. This covers toggles that only use the registry, not services or power settings. `TITOOLBOX_DATA` does the same for accounts and the log:

```powershell
$env:TITOOLBOX_DATA = "$env:TEMP\TiToolbox.try"
$env:TITOOLBOX_SANDBOX = 'Software\TiToolbox.Tests\try'
```

## Data

The change log stays on your PC, in `%LOCALAPPDATA%\TiToolbox`.

- **Online accounts** (when the build has a Firebase project): Google Firebase stores the email, hashed password, favorites, theme and language. Your PC keeps a copy for use without a connection. Signing in with Google stores no password. A forgotten password is reset by email. **Delete account** removes the data online and on the PC in use.
- **Accounts on this PC** (without a Firebase project): nothing is sent. Passwords are stored hashed, and a forgotten one can't be recovered.

Accounts separate people's preferences; they do not protect data from others who use the same Windows account.

See the full [privacy policy](PRIVACY.md#english).

## Credits

The layout is inspired by [Atlas Toolbox](https://github.com/Atlas-OS/atlas-toolbox); no code or artwork is taken from it. The GitHub and Discord icons on Home are from [Simple Icons](https://simpleicons.org) (CC0). App logos come from the apps and their publishers, and belong to their owners; Ti Toolbox is not affiliated with them.
