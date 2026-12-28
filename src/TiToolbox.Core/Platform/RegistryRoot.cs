using Microsoft.Win32;
using TiToolbox.Core.Tweaks;

namespace TiToolbox.Core.Platform;

/// <summary>Where toggles read and write the registry.</summary>
public static class RegistryRoot
{
    /// <summary>
    /// For tests: a key under HKEY_CURRENT_USER that stands in for the real registry, so
    /// every toggle can be switched without changing Windows.
    /// </summary>
    public static string? Sandbox { get; set; }

    public static RegistryKey Open(Hive hive)
    {
        if (Sandbox is string sandbox) return Registry.CurrentUser.CreateSubKey($@"{sandbox}\{hive}", writable: true);
        return hive == Hive.Machine
            ? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
            : InteractiveUser.OpenHive();
    }
}
