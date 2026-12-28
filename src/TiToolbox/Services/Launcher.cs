using System.ComponentModel;
using System.Diagnostics;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;

namespace TiToolbox.Services;

public static class Launcher
{
    public static async Task OpenAsync(string address)
    {
        try
        {
            // Explorer opens web pages in the user's normal browser session instead of
            // starting the browser with this app's administrator rights.
            ProcessStartInfo start = address.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                // Without the quotes, Explorer stops at the first "=" or ",". It also cuts off addresses of about 260 characters.
                ? new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{new Uri(address).AbsoluteUri}\"")
                : new(address) { UseShellExecute = true };
            Process.Start(start)?.Dispose();
        }
        catch (Win32Exception ex)
        {
            Log.Error($"Could not open {address}", ex);
            await Dialogs.ShowAsync(Loc.T("Could not open this page"), ex.Message);
        }
    }
}
