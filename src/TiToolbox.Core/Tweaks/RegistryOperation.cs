using Microsoft.Win32;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tweaks;

public enum Hive { Machine, User }

/// <summary>Sets a registry value. A null target means the value is absent.</summary>
public sealed class RegistryOperation(Hive hive, string path, string name, object? on, object? off) : TweakOperation
{
    public override bool RequiresAdmin =>
        hive == Hive.Machine || path.Contains(@"\Policies\", StringComparison.OrdinalIgnoreCase);

    public override bool Matches(bool isOn)
    {
        object? target = isOn ? on : off;
        object? current = Read(out _);
        return target is null ? current is null : target.Equals(current);
    }

    public override void Apply(bool isOn)
    {
        object? target = isOn ? on : off;
        Write(target, target is string ? RegistryValueKind.String : RegistryValueKind.DWord);
    }

    public override Action Capture()
    {
        object? value = Read(out RegistryValueKind kind);
        Log.Info($"  before: {hive}\\{path} [{name}] = {value ?? "(absent)"}");
        return () => Write(value, kind);
    }

    private object? Read(out RegistryValueKind kind)
    {
        kind = RegistryValueKind.Unknown;
        using RegistryKey root = RegistryRoot.Open(hive);
        using RegistryKey? key = root.OpenSubKey(path);
        object? value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is not null) kind = key!.GetValueKind(name);
        return value;
    }

    private void Write(object? value, RegistryValueKind kind)
    {
        using RegistryKey root = RegistryRoot.Open(hive);
        if (value is null)
        {
            // Open read-only first: nothing to delete must not need write access.
            using (RegistryKey? existing = root.OpenSubKey(path))
            {
                if (existing?.GetValue(name) is null) return;
            }
            using RegistryKey? key = root.OpenSubKey(path, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
            return;
        }
        using RegistryKey target = root.CreateSubKey(path, writable: true);
        target.SetValue(name, value, kind);
    }
}
