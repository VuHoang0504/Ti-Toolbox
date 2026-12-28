using System.ComponentModel;
using System.Text.Json;
using Microsoft.Win32;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Software;

public enum InstallOutcome { Installed, AlreadyInstalled, RestartRequired, Failed }

public sealed record InstallResult(InstallOutcome Outcome, LocText Message);

public sealed class WingetService
{
    private const int NoApplicableUpgrade = unchecked((int)0x8A15002B);
    private const int AlreadyInstalled = unchecked((int)0x8A150061);
    private const int ProhibitsElevation = unchecked((int)0x8A150056);

    private static readonly string Executable = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");

    public async Task<bool> IsAvailableAsync()
    {
        try { return (await ProcessRunner.RunAsync(Executable, ["--version"], TimeSpan.FromSeconds(20))).ExitCode == 0; }
        catch (Exception ex) when (ex is Win32Exception or TimeoutException) { return false; }
    }

    /// <summary>Ids of installed apps winget recognises. Empty when the list can't be read.</summary>
    public async Task<IReadOnlySet<string>> GetInstalledIdsAsync()
    {
        string file = Path.Combine(Path.GetTempPath(), $"titoolbox-{Guid.NewGuid():N}.json");
        try
        {
            await ProcessRunner.RunAsync(Executable,
                ["export", "-o", file, "--accept-source-agreements", "--disable-interactivity"], TimeSpan.FromMinutes(1));
            return File.Exists(file) ? ParseExport(await File.ReadAllTextAsync(file)) : new HashSet<string>();
        }
        catch (Exception ex) when (ex is Win32Exception or TimeoutException or IOException or JsonException)
        {
            Log.Error("Could not list installed apps", ex);
            return new HashSet<string>();
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>Names in Windows' list of installed apps, for this PC and the signed-in person.</summary>
    public static IReadOnlyList<string> GetInstalledNames()
    {
        List<string> names = [];
        try
        {
            foreach (RegistryView view in (RegistryView[])[RegistryView.Registry64, RegistryView.Registry32])
            {
                using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                AddNames(machine, names);
            }
            using RegistryKey user = InteractiveUser.OpenHive();
            AddNames(user, names);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            Log.Error("Could not read the installed apps", ex);
        }
        return names;
    }

    private static void AddNames(RegistryKey root, List<string> names)
    {
        using RegistryKey? list = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
        foreach (string id in list?.GetSubKeyNames() ?? [])
        {
            using RegistryKey? app = list!.OpenSubKey(id);
            if (app?.GetValue("DisplayName") is string name) names.Add(name);
        }
    }

    public static bool IsInstalled(SoftwareApp app, IReadOnlySet<string> ids, IEnumerable<string> names) =>
        ids.Contains(app.Id) || (app.Detect is string start && names.Any(n => n.StartsWith(start, StringComparison.OrdinalIgnoreCase)));

    public static IReadOnlySet<string> ParseExport(string json)
    {
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        using JsonDocument document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("Sources", out JsonElement sources)) return ids;
        foreach (JsonElement source in sources.EnumerateArray())
        {
            if (!source.TryGetProperty("Packages", out JsonElement packages)) continue;
            foreach (JsonElement package in packages.EnumerateArray())
            {
                if (package.TryGetProperty("PackageIdentifier", out JsonElement id) && id.GetString() is string value) ids.Add(value);
            }
        }
        return ids;
    }

    public static string[] InstallArguments(SoftwareApp app) =>
        ["install", "--exact", "--id", app.Id, "--source", app.Source, app.Interactive ? "--interactive" : "--silent",
            "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
            .. app.Location is string folder ? (string[])["--location", Environment.ExpandEnvironmentVariables(folder)] : []];

    private static string CommandLine(string[] arguments) =>
        string.Join(' ', arguments.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));

    public async Task<InstallResult> InstallAsync(SoftwareApp app)
    {
        string[] arguments = InstallArguments(app);
        try
        {
            Log.Info($"Installing {app.Id}");
            int exitCode;
            if (app.RunDownload)
            {
                exitCode = await DownloadAndRunAsync(app);
            }
            else if (app.RunAsUser && InteractiveUser.IsElevated)
            {
                exitCode = await InteractiveUser.RunUnelevatedAsync(Executable, CommandLine(arguments));
            }
            else
            {
                ProcessResult result = await ProcessRunner.RunAsync(Executable, arguments);
                exitCode = result.ExitCode;
                if (exitCode != 0) Log.Info(result.Output);
                if (exitCode == ProhibitsElevation && InteractiveUser.IsElevated)
                    exitCode = await InteractiveUser.RunUnelevatedAsync(Executable, CommandLine(arguments));
            }
            Log.Info($"{app.Id} exited 0x{exitCode:X8}");
            return Describe(exitCode);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Log.Error($"Installing {app.Id} failed", ex);
            return new InstallResult(InstallOutcome.Failed, new LocText(ex.Message));
        }
    }

    /// <summary>Has winget fetch the installer and check its hash, then starts it.</summary>
    private static async Task<int> DownloadAndRunAsync(SoftwareApp app)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("titoolbox-");
        try
        {
            ProcessResult download = await ProcessRunner.RunAsync(Executable, ["download", "--exact", "--id", app.Id, "--source", app.Source,
                "--download-directory", folder.FullName, "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity"]);
            if (download.ExitCode != 0)
            {
                Log.Info(download.Output);
                return download.ExitCode;
            }
            string installer = folder.GetFiles("*.exe").FirstOrDefault()?.FullName
                ?? throw new InvalidOperationException(Loc.T("The download has no installer."));
            return app.RunAsUser && InteractiveUser.IsElevated
                ? await InteractiveUser.RunUnelevatedAsync(installer, "", showWindow: true)
                : (await ProcessRunner.RunAsync(installer, [])).ExitCode;
        }
        finally
        {
            try { folder.Delete(recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Info($"{folder.FullName} is still in use"); }
        }
    }

    public static InstallResult Describe(int exitCode) => exitCode switch
    {
        0 => new(InstallOutcome.Installed, new LocText("Installed")),
        NoApplicableUpgrade or AlreadyInstalled => new(InstallOutcome.AlreadyInstalled, new LocText("Already installed")),
        unchecked((int)0x8A150109) or 3010 => new(InstallOutcome.RestartRequired, new LocText("Installed. Restart to finish")),
        _ => new(InstallOutcome.Failed, unchecked((uint)exitCode) switch
        {
            0x8A150008 => new LocText("Download failed. Check your connection"),
            0x8A150010 => new LocText("No installer for this PC"),
            0x8A150011 => new LocText("Stopped: the download did not match its published hash"),
            0x8A150014 => new LocText("Not found in winget"),
            0x8A15010C => new LocText("Installation was cancelled"),
            uint code => new LocText("Failed ({0})", $"0x{code:X8}"),
        }),
    };
}
