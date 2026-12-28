using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tweaks;

/// <summary>A setting of the active power plan while plugged in, and optionally on battery.</summary>
public sealed class PowerSettingOperation(Guid subgroup, Guid setting, uint on, uint off, bool battery) : TweakOperation
{
    /// <summary>Any value but the off value counts as on, such as another sleep timeout.</summary>
    public override bool Matches(bool isOn) => (PowerPlan.Read(PowerPlan.Active, subgroup, setting, false) != off) == isOn;

    public override void Apply(bool isOn)
    {
        Guid plan = PowerPlan.Active;
        PowerPlan.Write(plan, subgroup, setting, isOn ? on : off, false);
        if (battery) PowerPlan.Write(plan, subgroup, setting, isOn ? on : off, true);
        PowerPlan.Activate(plan);
    }

    public override Action Capture()
    {
        Guid plan = PowerPlan.Active;
        uint pluggedIn = PowerPlan.Read(plan, subgroup, setting, false);
        uint onBattery = PowerPlan.Read(plan, subgroup, setting, true);
        Log.Info($"  before: power {setting} = {pluggedIn} (battery {onBattery})");
        return () =>
        {
            PowerPlan.Write(plan, subgroup, setting, pluggedIn, false);
            if (battery) PowerPlan.Write(plan, subgroup, setting, onBattery, true);
            PowerPlan.Activate(plan);
        };
    }
}

/// <summary>On uses the Balanced plan; off uses High performance.</summary>
public sealed class PowerPlanOperation : TweakOperation
{
    private static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    private static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    private static readonly Guid NoSubgroup = new("fea3413e-7e05-4911-9a71-700331f1c294");
    private static readonly Guid Personality = new("245d8541-3943-4422-b025-13a784f679b7");
    private const uint HighPerformancePersonality = 1;

    public override bool Matches(bool on) =>
        (PowerPlan.Read(PowerPlan.Active, NoSubgroup, Personality, false) != HighPerformancePersonality) == on;

    public override void Apply(bool on)
    {
        Guid wanted = on ? Balanced : HighPerformance;
        // Some PCs hide the built-in plans; Windows can still copy them from their template.
        PowerPlan.Activate(PowerPlan.Exists(wanted) ? wanted : PowerPlan.Duplicate(wanted));
    }

    public override Action Capture()
    {
        Guid plan = PowerPlan.Active;
        Log.Info($"  before: power plan = {plan}");
        return () => PowerPlan.Activate(plan);
    }
}

public sealed class HibernationOperation : TweakOperation
{
    public override bool Matches(bool on)
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
        object? value = key?.GetValue("HibernateEnabled") ?? key?.GetValue("HibernateEnabledDefault");
        return (value is int enabled && enabled != 0) == on;
    }

    public override void Apply(bool on) => ProcessRunner.RunSystem("powercfg.exe", "/hibernate", on ? "on" : "off");

    public override Action Capture()
    {
        bool on = Matches(true);
        return () => Apply(on);
    }
}

internal static class PowerPlan
{
    public static Guid Active
    {
        get
        {
            Check(PowerGetActiveScheme(IntPtr.Zero, out IntPtr pointer));
            try { return Marshal.PtrToStructure<Guid>(pointer); }
            finally { Marshal.FreeHGlobal(pointer); }
        }
    }

    public static uint Read(Guid plan, Guid subgroup, Guid setting, bool battery)
    {
        Check(battery
            ? PowerReadDCValueIndex(IntPtr.Zero, plan, subgroup, setting, out uint value)
            : PowerReadACValueIndex(IntPtr.Zero, plan, subgroup, setting, out value));
        return value;
    }

    public static void Write(Guid plan, Guid subgroup, Guid setting, uint value, bool battery) => Check(battery
        ? PowerWriteDCValueIndex(IntPtr.Zero, plan, subgroup, setting, value)
        : PowerWriteACValueIndex(IntPtr.Zero, plan, subgroup, setting, value));

    public static void Activate(Guid plan) => Check(PowerSetActiveScheme(IntPtr.Zero, plan));

    public static bool Exists(Guid plan)
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
            $@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes\{plan}");
        return key is not null;
    }

    public static Guid Duplicate(Guid plan)
    {
        IntPtr pointer = IntPtr.Zero;
        Check(PowerDuplicateScheme(IntPtr.Zero, plan, ref pointer));
        try { return Marshal.PtrToStructure<Guid>(pointer); }
        finally { Marshal.FreeHGlobal(pointer); }
    }

    private static void Check(uint error)
    {
        if (error != 0) throw new Win32Exception((int)error);
    }

    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr plan);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, in Guid plan);
    [DllImport("powrprof.dll")] private static extern uint PowerDuplicateScheme(IntPtr root, in Guid source, ref IntPtr destination);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr root, in Guid plan, in Guid subgroup, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr root, in Guid plan, in Guid subgroup, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr root, in Guid plan, in Guid subgroup, in Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr root, in Guid plan, in Guid subgroup, in Guid setting, uint value);
}
