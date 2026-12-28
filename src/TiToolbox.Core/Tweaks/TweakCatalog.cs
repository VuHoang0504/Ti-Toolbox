namespace TiToolbox.Core.Tweaks;

/// <summary>Every toggle on the General Configuration and Interface Tweaks pages.</summary>
public static class TweakCatalog
{
    private const string Policies = @"SOFTWARE\Policies\Microsoft\Windows\";
    private const string CurrentVersion = @"SOFTWARE\Microsoft\Windows\CurrentVersion\";
    private const string ExplorerAdvanced = CurrentVersion + @"Explorer\Advanced";
    private const string WindowsUpdatePolicy = Policies + "WindowsUpdate";

    private static readonly Guid SleepGroup = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid SleepAfter = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
    private static readonly Guid ProcessorGroup = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid IdleDisable = new("5d76a2ca-e8c0-402f-a133-2158492d58ad");

    private static RegistryOperation Machine(string path, string name, object? on, object? off, bool decides = true) =>
        new(Hive.Machine, path, name, on, off) { Decides = decides };

    private static RegistryOperation User(string path, string name, object? on, object? off, bool decides = true) =>
        new(Hive.User, path, name, on, off) { Decides = decides };

    /// <summary>A feature that Windows leaves off, so any other value also means off.</summary>
    private static RegistryOperation UserOptIn(string path, string name, object? on, object? off) =>
        new(Hive.User, path, name, on, off) { OffByDefault = true };

    /// <summary>An item in the right-click menu, by the class id of the program part that adds it.</summary>
    private static Tweak MenuItem(string key, string name, string description, string id) =>
        new(key, name, description, TweakGroup.ContextMenu,
            Machine(CurrentVersion + @"Shell Extensions\Blocked", id, null, "")) { After = AfterChange.Explorer };

    /// <summary>An entry in the File Explorer sidebar.</summary>
    private static Tweak SidebarItem(string key, string name, string description, string id) =>
        new(key, name, description, TweakGroup.FileExplorer,
            User(@"Software\Classes\CLSID\" + id, "System.IsPinnedToNameSpaceTree", 1, 0)) { After = AfterChange.Explorer };

    public static IReadOnlyList<Tweak> All { get; } = [.. General, .. Interface];

    private static Tweak[] Interface =>
    [
        new("ShortcutArrow", "Shortcut icon", "The arrow on the icons of shortcuts", TweakGroup.Interface,
            Machine(CurrentVersion + @"Explorer\Shell Icons", "29", null, Environment.SystemDirectory + @"\shell32.dll,-50"))
        {
            Choices = ("Default Windows", "No arrow"),
            After = AfterChange.Explorer,
        },
        new("Animations", "Animations", "Animations of windows, menus and the taskbar", TweakGroup.Interface,
            new AnimationOperation(),
            User(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "1", "0", decides: false),
            User(ExplorerAdvanced, "TaskbarAnimations", 1, 0, decides: false)) { After = AfterChange.Explorer },
        new("LockScreen", "Lock screen", "The picture shown before you enter your PIN or password", TweakGroup.Interface,
            Machine(Policies + "Personalization", "NoLockScreen", null, 1)),
        new("ShortcutText", "Shortcut text", "Add \"Shortcut\" to the name of new shortcuts", TweakGroup.Interface,
            User(CurrentVersion + @"Explorer\NamingTemplates", "ShortcutNameTemplate", null, "\"%s.lnk\"")) { After = AfterChange.Explorer },
        new("EdgeSwipe", "Edge swipe", "Swipe in from the edge of a touchscreen", TweakGroup.Interface,
            Machine(Policies + "EdgeUI", "AllowEdgeSwipe", null, 0)) { After = AfterChange.SignOut },
        new("SnapLayouts", "Snap layouts", "Show layouts when you point at the maximize button or drag a window to the top", TweakGroup.Interface,
            User(ExplorerAdvanced, "EnableSnapAssistFlyout", 1, 0),
            User(ExplorerAdvanced, "EnableSnapBar", 1, 0, decides: false)) { After = AfterChange.Explorer },
        new("RecentItems", "Recent items", "Recent files and folders in File Explorer, Start and Jump Lists", TweakGroup.Interface,
            User(CurrentVersion + @"Policies\Explorer", "NoRecentDocsHistory", null, 1),
            // Turning this off must not also erase the history, so both states only lift the policy.
            User(CurrentVersion + @"Policies\Explorer", "ClearRecentDocsOnExit", null, null, decides: false),
            User(CurrentVersion + "Explorer", "ShowRecent", 1, 0),
            User(CurrentVersion + "Explorer", "ShowFrequent", 1, 0, decides: false),
            User(ExplorerAdvanced, "Start_TrackDocs", 1, 0)) { After = AfterChange.Explorer },
        new("VerboseStatus", "Detailed status messages", "Show each step while Windows starts, signs in and shuts down", TweakGroup.Interface,
            new RegistryOperation(Hive.Machine, CurrentVersion + @"Policies\System", "verbosestatus", 1, null) { OffByDefault = true }),

        new("StartRecentlyAdded", "Recently added apps", "Show newly installed apps in Start", TweakGroup.StartMenu,
            Machine(Policies + "Explorer", "HideRecentlyAddedApps", null, 1),
            User(CurrentVersion + "Start", "ShowRecentList", 1, 0)) { After = AfterChange.Explorer },
        new("StartMostUsed", "Most used apps", "Count which apps you open and show the most used in Start", TweakGroup.StartMenu,
            User(CurrentVersion + @"Policies\Explorer", "NoInstrumentation", null, 1),
            User(ExplorerAdvanced, "Start_TrackProgs", 1, 0),
            UserOptIn(CurrentVersion + "Start", "ShowFrequentList", 1, 0)) { After = AfterChange.Explorer },
        new("StartSuggestions", "Tips and app suggestions", "Recommend tips, websites and new apps in Start", TweakGroup.StartMenu,
            User(ExplorerAdvanced, "Start_IrisRecommendations", 1, 0)) { After = AfterChange.Explorer },
        new("StartAccountNotifications", "Account notifications", "Microsoft account messages on your picture in Start", TweakGroup.StartMenu,
            User(ExplorerAdvanced, "Start_AccountNotifications", 1, 0)) { After = AfterChange.Explorer },

        new("ClassicMenu", "Classic context menu", "Open the full Windows 10 menu when you right-click", TweakGroup.ContextMenu,
            new RegistryKeyOperation(Hive.User, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", "InprocServer32")) { After = AfterChange.Explorer },
        MenuItem("MenuTerminal", "Open in Terminal", "Open Windows Terminal in the folder you right-click", "{9F156763-7844-4DC4-B2B1-901F640F5155}"),
        MenuItem("MenuNotepad", "Edit in Notepad", "Open the file you right-click in Notepad", "{CA6CC9F1-867A-481E-951E-A28C5E4F01EA}"),
        MenuItem("MenuShare", "Share in classic menu", "Send files to people and apps", "{e2bf9676-5f8f-435c-97eb-11607a5bedf7}"),
        MenuItem("MenuCast", "Cast to Device", "Play media on a TV or another device", "{7AD84985-87B4-4a16-BE58-8B72A5B390F7}"),
        MenuItem("MenuLibrary", "Include in library", "Add folders to Documents, Pictures and other libraries", "{3dad6c5d-2167-4cae-9914-f99e41c12cfa}"),
        MenuItem("MenuPreviousVersions", "Restore previous versions", "Bring back older copies of files. Off also hides its tab in Properties", "{596AB062-B4D2-4215-9F74-E9109B0A8153}"),

        new("FileExtensions", "File name extensions", "Show endings such as .txt and .exe", TweakGroup.FileExplorer,
            UserOptIn(ExplorerAdvanced, "HideFileExt", 0, 1)) { After = AfterChange.Explorer },
        new("HiddenFiles", "Hidden files", "Show hidden files, folders and drives", TweakGroup.FileExplorer,
            UserOptIn(ExplorerAdvanced, "Hidden", 1, 2)) { After = AfterChange.Explorer },
        new("CompactView", "Compact view", "Less space between files", TweakGroup.FileExplorer,
            UserOptIn(ExplorerAdvanced, "UseCompactMode", 1, 0)) { After = AfterChange.Explorer },
        new("ItemCheckBoxes", "Item check boxes", "Select files by ticking them", TweakGroup.FileExplorer,
            UserOptIn(ExplorerAdvanced, "AutoCheckSelect", 1, 0)) { After = AfterChange.Explorer },
        new("OpenToThisPc", "Open to This PC", "Start File Explorer in This PC instead of Home", TweakGroup.FileExplorer,
            UserOptIn(ExplorerAdvanced, "LaunchTo", 1, 2)),
        new("FolderTypeDetection", "Automatic folder type", "Choose a layout by folder content. Off opens large folders faster", TweakGroup.FileExplorer,
            User(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType", null, "NotSpecified")) { After = AfterChange.Explorer },
        new("SyncNotifications", "Sync provider notifications", "OneDrive tips and offers in File Explorer", TweakGroup.FileExplorer,
            User(ExplorerAdvanced, "ShowSyncProviderNotifications", 1, 0)) { After = AfterChange.Explorer },
        SidebarItem("SidebarHome", "Home in navigation pane", "Show Home in the File Explorer sidebar", "{f874310e-b6b7-47dc-bc84-b9e6b38f5903}"),
        SidebarItem("SidebarGallery", "Gallery in navigation pane", "Show Gallery in the File Explorer sidebar", "{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}"),
    ];

    private static Tweak[] General =>
    [
        new("Copilot", "Microsoft Copilot", "Copilot in Windows and its taskbar button. The Copilot app is not uninstalled", TweakGroup.AiFeatures,
            User(Policies + "WindowsCopilot", "TurnOffWindowsCopilot", null, 1),
            User(CurrentVersion + @"Explorer\Advanced", "ShowCopilotButton", 1, 0, decides: false)) { After = AfterChange.SignOut },
        new("Recall", "Recall", "Allow Recall to save snapshots of your screen", TweakGroup.AiFeatures,
            Machine(Policies + "WindowsAI", "DisableAIDataAnalysis", null, 1)) { After = AfterChange.Restart },
        new("ClickToDo", "Click to Do", "AI actions for text and images on your screen", TweakGroup.AiFeatures,
            Machine(Policies + "WindowsAI", "DisableClickToDo", null, 1)) { After = AfterChange.SignOut },

        new("FileSharing", "File sharing", "Share files and printers with other PCs on private networks", TweakGroup.FileSharing,
            new ServiceOperation("LanmanServer", ServiceStart.Automatic),
            new FileSharingFirewallOperation()),
        new("NetworkNavigationPane", "Network in navigation pane", "Show Network in the File Explorer sidebar", TweakGroup.FileSharing,
            User(@"Software\Classes\CLSID\{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", "System.IsPinnedToNameSpaceTree", 1, 0)) { After = AfterChange.SignOut },
        new("GiveAccessTo", "Give access to menu", "Show Give access to when you right-click a folder", TweakGroup.FileSharing,
            Machine(CurrentVersion + @"Shell Extensions\Blocked", "{f81e9010-6ea4-11ce-a7ff-00aa003ca9f6}", null, "")) { After = AfterChange.SignOut },

        new("WindowsUpdate", "Windows Update service", "The service that finds and installs Windows updates", TweakGroup.WindowsUpdate,
            new ServiceOperation("wuauserv", ServiceStart.Manual, startNow: false))
        {
            OffWarning = "Your PC will stop receiving security updates, and Microsoft Store downloads may fail. Windows may also turn this service back on by itself.",
        },
        new("DeferUpdates", "Defer updates", "Wait 180 days for feature updates and 7 days for quality updates", TweakGroup.WindowsUpdate,
            Machine(WindowsUpdatePolicy, "DeferFeatureUpdates", 1, null),
            Machine(WindowsUpdatePolicy, "DeferFeatureUpdatesPeriodInDays", 180, null, decides: false),
            Machine(WindowsUpdatePolicy, "DeferQualityUpdates", 1, null, decides: false),
            Machine(WindowsUpdatePolicy, "DeferQualityUpdatesPeriodInDays", 7, null, decides: false)),

        new("BackgroundApps", "Background apps", "Let Microsoft Store apps run in the background", TweakGroup.General,
            User(CurrentVersion + "BackgroundAccessApplications", "GlobalUserDisabled", null, 1),
            User(CurrentVersion + "Search", "BackgroundAppGlobalToggle", null, 0, decides: false),
            Machine(Policies + "AppPrivacy", "LetAppsRunInBackground", null, 2)) { After = AfterChange.SignOut },
        new("SearchIndexing", "Search indexing", "Index files for faster search results", TweakGroup.General,
            new ServiceOperation("WSearch", ServiceStart.Automatic)),
        new("GameBar", "FSO and Game Bar", "Fullscreen Optimizations and Game Bar recording", TweakGroup.General,
            Machine(Policies + "GameDVR", "AllowGameDVR", null, 0),
            User(@"System\GameConfigStore", "GameDVR_Enabled", 1, 0),
            User(@"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 0, 1, decides: false),
            User(@"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 0, 1, decides: false),
            User(@"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 0, 2, decides: false),
            User(CurrentVersion + "GameDVR", "AppCaptureEnabled", 1, 0, decides: false),
            Machine(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", "__COMPAT_LAYER", null, "~ DISABLEDXMAXIMIZEDWINDOWEDMODE", decides: false))
            { After = AfterChange.Restart },
        new("AutomaticUpdates", "Automatic updates", "Download and install updates without asking", TweakGroup.General,
            Machine(WindowsUpdatePolicy + @"\AU", "AUOptions", null, 2)),
        new("DeliveryOptimization", "Delivery optimization", "Exchange update downloads with other PCs", TweakGroup.General,
            Machine(Policies + "DeliveryOptimization", "DODownloadMode", null, 0)),
        new("Hibernation", "Hibernation", "Hibernate and Fast Startup", TweakGroup.General,
            new HibernationOperation()),
        new("Location", "Location", "Location services for Windows and apps", TweakGroup.General,
            Machine(Policies + "LocationAndSensors", "DisableLocation", null, 1),
            new ServiceOperation("lfsvc", ServiceStart.Manual, startNow: false)),
        new("PhoneLink", "Phone link and mobile devices", "Link phones and continue tasks across devices", TweakGroup.General,
            Machine(Policies + "System", "EnableMmx", null, 0)) { After = AfterChange.Restart },
        new("PowerSaving", "Power saving", "On uses the Balanced power plan, off uses High performance", TweakGroup.General,
            new PowerPlanOperation()),
        new("Sleep", "Automatic sleep", "Put the PC to sleep after 30 minutes without use", TweakGroup.General,
            new PowerSettingOperation(SleepGroup, SleepAfter, 1800, 0, battery: true)),
        new("SystemRestore", "System Restore", "Create and use restore points", TweakGroup.General,
            Machine(@"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableSR", null, 1))
        {
            OffWarning = "You will not be able to undo a bad driver or update with a restore point.",
        },
        new("UpdateNotifications", "Update notifications", "Notifications about updates and restarts", TweakGroup.General,
            Machine(WindowsUpdatePolicy, "SetUpdateNotificationLevel", null, 2),
            Machine(WindowsUpdatePolicy, "SetAutoRestartNotificationDisable", null, 1, decides: false),
            Machine(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "RestartNotificationsAllowed2", null, 0, decides: false)),
        new("WebSearch", "Start Menu web search", "Show Bing results and highlights in the Start Menu", TweakGroup.General,
            User(Policies + "Explorer", "DisableSearchBoxSuggestions", null, 1),
            User(CurrentVersion + "Search", "BingSearchEnabled", null, 0),
            Machine(Policies + "Windows Search", "DisableWebSearch", null, 1),
            Machine(Policies + "Windows Search", "ConnectedSearchUseWeb", null, 0, decides: false),
            Machine(Policies + "Windows Search", "EnableDynamicContentInWSB", null, 0, decides: false)) { After = AfterChange.SignOut },
        new("Widgets", "Desktop widgets", "News, weather and other widgets", TweakGroup.General,
            Machine(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", null, 0),
            Machine(Policies + "Windows Feeds", "EnableFeeds", null, 0, decides: false)) { After = AfterChange.SignOut },
        new("Spotlight", "Windows Spotlight", "Rotating pictures and tips on the lock screen and desktop", TweakGroup.General,
            User(Policies + "CloudContent", "DisableWindowsSpotlightFeatures", null, 1),
            User(Policies + "CloudContent", "DisableWindowsSpotlightWindowsWelcomeExperience", null, 1, decides: false),
            User(Policies + "CloudContent", "DisableWindowsSpotlightOnActionCenter", null, 1, decides: false),
            User(Policies + "CloudContent", "DisableWindowsSpotlightOnSettings", null, 1, decides: false)) { After = AfterChange.SignOut },
        new("StoreArchiving", "Microsoft Store archiving", "Archive apps you rarely use to free up space", TweakGroup.General,
            Machine(Policies + "Appx", "AllowAutomaticAppArchiving", null, 0)),
        new("CpuIdle", "CPU idling", "Let the processor rest between tasks while plugged in", TweakGroup.General,
            new PowerSettingOperation(ProcessorGroup, IdleDisable, 0, 1, battery: false))
        {
            OffWarning = "The processor will always run at full load, use more power and run hotter. On processors with Hyper-Threading or SMT, performance usually gets worse. Task Manager will show 100% usage.",
        },
        new("WindowsHello", "Windows Hello", "Sign in with your face or fingerprint", TweakGroup.General,
            Machine(@"SOFTWARE\Policies\Microsoft\Biometrics", "Enabled", null, 0))
        {
            OffWarning = "Face and fingerprint sign-in will stop working. Make sure you know your PIN or password first.",
            After = AfterChange.Restart,
        },
    ];
}
