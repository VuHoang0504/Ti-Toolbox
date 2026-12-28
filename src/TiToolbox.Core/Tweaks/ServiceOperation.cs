using Microsoft.Win32;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tweaks;

public enum ServiceStart { Automatic = 2, Manual = 3, Disabled = 4 }

/// <summary>Off disables and stops a Windows service; on restores its start type.</summary>
public sealed class ServiceOperation(string service, ServiceStart onStart, bool startNow = true) : TweakOperation
{
    public override bool Matches(bool on) => (ReadStart() == (int)ServiceStart.Disabled) != on;

    public override void Apply(bool on)
    {
        Configure(on ? onStart : ServiceStart.Disabled);
        if (on)
        {
            if (startNow) TrySc("start");
        }
        else
        {
            TrySc("stop");
        }
    }

    public override Action Capture()
    {
        int start = ReadStart() ?? throw new InvalidOperationException(Language.Loc.F("The {0} service is not installed on this PC.", service));
        Log.Info($"  before: service {service} start = {start}");
        return () =>
        {
            Configure((ServiceStart)start);
            if (start == (int)ServiceStart.Automatic) TrySc("start");
        };
    }

    private void Configure(ServiceStart start) => ProcessRunner.RunSystem("sc.exe", "config", service, "start=",
        start switch { ServiceStart.Automatic => "auto", ServiceStart.Manual => "demand", _ => "disabled" });

    /// <summary>Starting a running service or stopping a stopped one fails harmlessly.</summary>
    private void TrySc(string verb)
    {
        try { ProcessRunner.RunSystem("sc.exe", verb, service); }
        catch (InvalidOperationException ex) { Log.Info($"  sc {verb} {service}: {ex.Message}"); }
    }

    private int? ReadStart()
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{service}");
        return key?.GetValue("Start") as int?;
    }
}
