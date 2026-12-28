using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace TiToolbox.Core.Platform;

/// <summary>
/// The person signed in to the desktop. When UAC was answered with another administrator
/// account, HKCU belongs to that account, so per-user settings must go through this class.
/// </summary>
public static partial class InteractiveUser
{
    private static readonly Lazy<string?> OtherUserSid = new(FindOtherUserSid);

    public static bool IsElevated { get; } = CheckElevated();

    /// <summary>Opens the registry root holding the signed-in person's settings.</summary>
    public static RegistryKey OpenHive()
    {
        if (OtherUserSid.Value is string sid)
        {
            return Registry.Users.OpenSubKey(sid, writable: true)
                ?? throw new InvalidOperationException(Language.Loc.T("The signed-in user's settings are not loaded."));
        }
        return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
    }

    private static bool CheckElevated()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static string? FindOtherUserSid()
    {
        try
        {
            using SafeAccessTokenHandle token = OpenShellToken(TokenQuery);
            using WindowsIdentity shell = new(token.DangerousGetHandle());
            using WindowsIdentity current = WindowsIdentity.GetCurrent();
            return shell.User == current.User ? null : shell.User?.Value;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException)
        {
            Log.Error("Could not identify the desktop user; using the current account", ex);
            return null;
        }
    }

    /// <summary>Runs a program without administrator rights, as the signed-in person.</summary>
    public static async Task<int> RunUnelevatedAsync(string fileName, string arguments, bool showWindow = false)
    {
        using SafeAccessTokenHandle token = CopyShellToken();
        using SafeProcessHandle process = StartAs(token, fileName, arguments, showWindow);
        return await Task.Run(() =>
        {
            _ = WaitForSingleObject(process, uint.MaxValue);
            return GetExitCodeProcess(process, out int code) ? code : throw new Win32Exception();
        }).ConfigureAwait(false);
    }

    /// <summary>Closes the taskbar, desktop and folder windows, and waits until the desktop is back.</summary>
    public static async Task RestartExplorerAsync()
    {
        // Without Explorer there is nobody to copy these rights from, so they are taken first.
        using SafeAccessTokenHandle token = CopyShellToken();
        Log.Info("Restarting Explorer");
        await Task.Run(() =>
        {
            using Process self = Process.GetCurrentProcess();
            foreach (Process explorer in Process.GetProcessesByName("explorer"))
            {
                using (explorer)
                {
                    if (explorer.SessionId != self.SessionId) continue;
                    try
                    {
                        explorer.Kill();
                        explorer.WaitForExit(5000);
                    }
                    catch (InvalidOperationException) { } // it closed by itself
                }
            }
        }).ConfigureAwait(false);

        // Windows normally starts it again by itself.
        if (!await DesktopAppearsAsync(TimeSpan.FromSeconds(6)).ConfigureAwait(false))
        {
            Log.Info("Windows did not start Explorer again; starting it");
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            if (IsElevated) StartAs(token, path, "", showWindow: true).Dispose();
            else Process.Start(path).Dispose();
            if (!await DesktopAppearsAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false))
                throw new InvalidOperationException(Language.Loc.T("The Windows desktop is not running."));
        }

        try
        {
            // Shortcut icons are cached; this makes Explorer draw them again.
            string refresh = Path.Combine(Environment.SystemDirectory, "ie4uinit.exe");
            if (IsElevated) StartAs(token, refresh, "-show", showWindow: false).Dispose();
            else Process.Start(refresh, "-show").Dispose();
        }
        catch (Win32Exception ex)
        {
            Log.Error("Could not refresh the icon cache", ex);
        }
    }

    private static async Task<bool> DesktopAppearsAsync(TimeSpan limit)
    {
        for (Stopwatch waited = Stopwatch.StartNew(); waited.Elapsed < limit; await Task.Delay(200).ConfigureAwait(false))
        {
            if (GetShellWindow() != IntPtr.Zero) return true;
        }
        return false;
    }

    private static SafeAccessTokenHandle CopyShellToken()
    {
        using SafeAccessTokenHandle shellToken = OpenShellToken(TokenDuplicate | TokenQuery);
        const uint access = 0x0001 | 0x0002 | 0x0008 | 0x0080 | 0x0100; // assign, duplicate, query, adjust default, adjust session
        return DuplicateTokenEx(shellToken, access, IntPtr.Zero, 2, 1, out SafeAccessTokenHandle copy) ? copy : throw new Win32Exception();
    }

    private static SafeProcessHandle StartAs(SafeAccessTokenHandle token, string fileName, string arguments, bool showWindow)
    {
        StartupInfo startup = new() { Size = Marshal.SizeOf<StartupInfo>(), Flags = 1, ShowWindow = (short)(showWindow ? 1 : 0) };
        StringBuilder commandLine = new($"\"{fileName}\" {arguments}");
        if (!CreateEnvironmentBlock(out IntPtr environment, token, false)) throw new Win32Exception();
        try
        {
            const uint noWindowUnicode = 0x08000000 | 0x00000400;
            if (!CreateProcessWithTokenW(token, 0, null, commandLine, noWindowUnicode, environment,
                    Environment.SystemDirectory, ref startup, out ProcessInformation info)) throw new Win32Exception();
            CloseHandle(info.Thread);
            return new SafeProcessHandle(info.Process, ownsHandle: true);
        }
        finally
        {
            DestroyEnvironmentBlock(environment);
        }
    }

    private static SafeAccessTokenHandle OpenShellToken(uint access)
    {
        IntPtr window = GetShellWindow();
        if (window == IntPtr.Zero) throw new InvalidOperationException(Language.Loc.T("The Windows desktop is not running."));
        _ = GetWindowThreadProcessId(window, out int processId);
        using Process shell = Process.GetProcessById(processId);
        if (!OpenProcessToken(shell.SafeHandle, access, out SafeAccessTokenHandle token)) throw new Win32Exception();
        return token;
    }

    private const uint TokenDuplicate = 0x0002;
    private const uint TokenQuery = 0x0008;

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public short ShowWindow, Reserved2Size;
        public IntPtr Reserved2, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DuplicateTokenEx(SafeAccessTokenHandle token, uint access, IntPtr attributes, int level, int type, out SafeAccessTokenHandle newToken);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(SafeAccessTokenHandle token, uint logonFlags, string? application, StringBuilder commandLine,
        uint creationFlags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInformation info);
    [DllImport("userenv.dll", SetLastError = true)] private static extern bool CreateEnvironmentBlock(out IntPtr environment, SafeAccessTokenHandle token, bool inherit);
    [DllImport("userenv.dll")] private static extern bool DestroyEnvironmentBlock(IntPtr environment);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(SafeProcessHandle process, out int exitCode);
}
