using Microsoft.Win32;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tweaks;

/// <summary>A feature that is on while an otherwise empty registry key exists.</summary>
public sealed class RegistryKeyOperation(Hive hive, string parent, string name) : TweakOperation
{
    private string FullPath => $@"{parent}\{name}";

    public override bool RequiresAdmin => hive == Hive.Machine;

    public override bool Matches(bool on)
    {
        using RegistryKey root = RegistryRoot.Open(hive);
        using RegistryKey? key = root.OpenSubKey(FullPath);
        return key is not null == on;
    }

    public override void Apply(bool on)
    {
        using RegistryKey root = RegistryRoot.Open(hive);
        if (on)
        {
            using RegistryKey key = root.CreateSubKey(FullPath, writable: true);
            key.SetValue("", "");
            return;
        }
        root.DeleteSubKey(FullPath, throwOnMissingSubKey: false);
        bool empty;
        using (RegistryKey? above = root.OpenSubKey(parent)) empty = above is { SubKeyCount: 0, ValueCount: 0 };
        if (empty) root.DeleteSubKey(parent, throwOnMissingSubKey: false);
    }

    public override Action Capture()
    {
        bool existed = Matches(true);
        Log.Info($"  before: {hive}\\{FullPath} {(existed ? "exists" : "(absent)")}");
        return () => Apply(existed);
    }
}
