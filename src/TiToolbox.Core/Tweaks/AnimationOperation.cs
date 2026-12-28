using System.Runtime.InteropServices;
using Microsoft.Win32;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tweaks;

/// <summary>
/// Animations inside windows, menus, lists and tooltips. Windows keeps them as bits among
/// unrelated ones in a single value, and needs to be told to use them right away.
/// </summary>
public sealed partial class AnimationOperation : TweakOperation
{
    private const string Path = @"Control Panel\Desktop";
    private const string Name = "UserPreferencesMask";

    private static readonly byte[] WindowsDefault = [0x9E, 0x1E, 0x07, 0x80, 0x12, 0, 0, 0];
    // Menus, combo boxes and list scrolling; selection and tooltips; (none); (none); window content.
    private static readonly byte[] AnimationBits = [0x0E, 0x0C, 0, 0, 0x02, 0, 0, 0];
    private static readonly uint[] LiveSettings = [0x1003, 0x1005, 0x1007, 0x1015, 0x1017, 0x1043];

    public override bool RequiresAdmin => false;

    public override bool Matches(bool on) => ShowsAnimations(Read() ?? WindowsDefault) == on;

    public override void Apply(bool on)
    {
        byte[] mask = Read() ?? [.. WindowsDefault];
        if (mask.Length < AnimationBits.Length) Array.Resize(ref mask, AnimationBits.Length);
        for (int i = 0; i < AnimationBits.Length; i++)
            mask[i] = (byte)(on ? mask[i] | AnimationBits[i] : mask[i] & ~AnimationBits[i]);
        Write(mask);
    }

    public override Action Capture()
    {
        byte[]? mask = Read();
        Log.Info($"  before: User\\{Path} [{Name}] = {(mask is null ? "(absent)" : Convert.ToHexString(mask))}");
        return () => Write(mask);
    }

    private static bool ShowsAnimations(byte[] mask) => mask.Length > 4 && (mask[4] & AnimationBits[4]) != 0;

    private static byte[]? Read()
    {
        using RegistryKey root = RegistryRoot.Open(Hive.User);
        using RegistryKey? key = root.OpenSubKey(Path);
        return key?.GetValue(Name) as byte[];
    }

    private static void Write(byte[]? mask)
    {
        using (RegistryKey root = RegistryRoot.Open(Hive.User))
        using (RegistryKey key = root.CreateSubKey(Path, writable: true))
        {
            if (mask is null) key.DeleteValue(Name, throwOnMissingValue: false);
            else key.SetValue(Name, mask, RegistryValueKind.Binary);
        }
        if (RegistryRoot.Sandbox is null) UseNow(ShowsAnimations(mask ?? WindowsDefault));
    }

    private static void UseNow(bool on)
    {
        // The registry already has the lasting value, so a failure here only delays the effect.
        foreach (uint setting in LiveSettings) _ = SystemParametersInfo(setting, 0, on ? 1 : 0, 0);
        AnimationInfo windows = new() { Size = Marshal.SizeOf<AnimationInfo>(), MinimizeAndMaximize = on ? 1 : 0 };
        _ = SystemParametersInfo(0x0049, (uint)windows.Size, ref windows, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AnimationInfo { public int Size, MinimizeAndMaximize; }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint size, nint value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint size, ref AnimationInfo value, uint flags);
}
