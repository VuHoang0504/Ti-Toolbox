using Microsoft.Win32;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tweaks;

/// <summary>
/// The File and Printer Sharing firewall rules. Turning them on only opens private
/// networks, so files are never offered on public Wi-Fi.
/// </summary>
public sealed class FileSharingFirewallOperation : TweakOperation
{
    private const string Group = "@FirewallAPI.dll,-28502";
    private const string RulesPath = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules";

    public override bool Matches(bool on) => (ActiveRules().Count > 0) == on;

    public override void Apply(bool on) => ProcessRunner.RunPowerShell(on
        ? $"Get-NetFirewallRule -Group '{Group}' | Where-Object {{ \"$($_.Profile)\" -match 'Private' -and \"$($_.Profile)\" -notmatch 'Public|Any' }} | Enable-NetFirewallRule"
        : $"Get-NetFirewallRule -Group '{Group}' | Disable-NetFirewallRule");

    public override Action Capture()
    {
        List<string> active = ActiveRules();
        Log.Info($"  before: {active.Count} active file sharing firewall rules");
        return () =>
        {
            string restore = active.Count == 0 ? "" :
                "; Enable-NetFirewallRule -Name " + string.Join(",", active.Select(n => $"'{n.Replace("'", "''")}'"));
            ProcessRunner.RunPowerShell($"Get-NetFirewallRule -Group '{Group}' | Disable-NetFirewallRule{restore}");
        };
    }

    private static List<string> ActiveRules()
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(RulesPath);
        if (key is null) return [];
        return [.. key.GetValueNames().Where(name => key.GetValue(name) is string rule
            && rule.Contains("|EmbedCtxt=" + Group + "|", StringComparison.OrdinalIgnoreCase)
            && rule.Contains("|Active=TRUE|", StringComparison.OrdinalIgnoreCase))];
    }
}
