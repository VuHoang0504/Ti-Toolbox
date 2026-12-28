using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;
using TiToolbox.Core.Software;
using Windows.UI;

namespace TiToolbox.Services;

public sealed partial class SoftwareItem(SoftwareApp app) : ObservableObject
{
    public SoftwareApp App { get; } = app;
    public string Name => App.Name;
    public string Initial => App.Name[..1].ToUpperInvariant();
    public Visibility InitialVisibility => App.Icon is null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Under the name: how the installation goes, or else what the app is.</summary>
    public string Detail => StatusText.Length > 0 ? StatusText : App.Note is string note ? Loc.T(note) : "";
    public Visibility DetailVisibility => Detail.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The whole text, because the card cuts off long lines.</summary>
    public string Tip => string.Join('\n', new[] { Name, App.Note is string note ? Loc.T(note) : "", StatusText }.Where(t => t.Length > 0));
    public Brush? TileBrush { get; } = app.Icon is not null && app.Color is null ? null : new SolidColorBrush(ParseColor(app.Color ?? ""));
    public double IconSize => App.Color is null ? 32 : 24;
    public ImageSource? Icon { get; } = app.Icon is null ? null
        : new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = 32,
            UriSource = new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "Apps", Path.GetFileName(app.Icon) + ".png")) };

    public bool IsInstalled { get; set; }

    /// <summary>Marked by the person who is signed in.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteGlyph), nameof(FavoriteLabel))]
    public partial bool IsFavorite { get; set; }

    public string FavoriteGlyph => IsFavorite ? "\uE735" : "\uE734";
    public string FavoriteLabel => IsFavorite ? Loc.F("Remove {0} from favorites", Name) : Loc.F("Add {0} to favorites", Name);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(Detail), nameof(DetailVisibility), nameof(Tip))]
    public partial LocText? Status { get; set; }

    public string StatusText => Status?.ToString() ?? "";

    private static Color ParseColor(string hex) =>
        hex.Length == 7 && uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint rgb)
            ? Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : Colors.SlateGray;
}

/// <summary>The app list and the running installation, which continues while other pages are open.</summary>
public sealed partial class SoftwareInstaller : ObservableObject
{
    private readonly WingetService _winget;
    private bool _checked;
    private bool _stopRequested;

    /// <summary>True once it is known which apps are on this PC.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public SoftwareItem[] Items { get; }
    public string? CatalogError { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    public partial bool WingetMissing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    public partial LocText[] Progress { get; set; } = [];

    public string ProgressText => string.Join(", ", Progress.Select(p => p.ToString()));

    [ObservableProperty]
    public partial bool IsStopping { get; set; }

    public int SelectedCount => Items.Count(i => i.IsSelected);
    public bool CanInstall => !IsInstalling && !WingetMissing && SelectedCount > 0;

    public SoftwareInstaller(WingetService winget)
    {
        _winget = winget;
        try
        {
            Items = [.. SoftwareCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Assets", "software.json")).Select(a => new SoftwareItem(a))];
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            Log.Error("software.json could not be loaded", ex);
            Items = [];
            CatalogError = ex.Message;
        }
        foreach (SoftwareItem item in Items)
        {
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(SoftwareItem.IsSelected)) return;
                OnPropertyChanged(nameof(SelectedCount));
                OnPropertyChanged(nameof(CanInstall));
            };
        }
    }

    /// <summary>Looks for winget and marks the apps already on this PC.</summary>
    public async Task CheckAsync(bool force = false)
    {
        if (_checked && !force) return;
        _checked = true;
        WingetMissing = !await _winget.IsAvailableAsync();
        if (WingetMissing) return;
        IReadOnlySet<string> installed = await _winget.GetInstalledIdsAsync();
        IReadOnlyList<string> names = await Task.Run(WingetService.GetInstalledNames);
        foreach (SoftwareItem item in Items)
        {
            if (!WingetService.IsInstalled(item.App, installed, names)) continue;
            item.IsInstalled = true;
            item.Status ??= new LocText("Installed");
        }
        IsChecked = true;
    }

    public async Task InstallSelectedAsync()
    {
        if (!CanInstall) return;
        List<SoftwareItem> queue = [.. Items.Where(i => i.IsSelected)];
        IsInstalling = true;
        _stopRequested = false;
        int failed = 0, finished = 0;
        foreach (SoftwareItem item in queue) item.Status = new LocText("Waiting");
        try
        {
            foreach (SoftwareItem item in queue)
            {
                if (_stopRequested)
                {
                    item.Status = null;
                    continue;
                }
                Progress = [new LocText("Installing {0} ({1} of {2})", item.Name, finished + 1, queue.Count)];
                item.Status = new LocText("Installing");
                item.IsInstalling = true;
                InstallResult result = await _winget.InstallAsync(item.App);
                item.IsInstalling = false;
                item.Status = result.Message;
                finished++;
                if (result.Outcome == InstallOutcome.Failed) failed++;
                else
                {
                    item.IsSelected = false;
                    item.IsInstalled = true;
                }
            }
        }
        finally
        {
            IsInstalling = false;
            IsStopping = false;
        }
        int skipped = queue.Count - finished;
        List<LocText> summary = [new("{0} ready", finished - failed)];
        if (failed > 0) summary.Add(new LocText("{0} failed", failed));
        if (skipped > 0) summary.Add(new LocText("{0} skipped", skipped));
        Progress = [.. summary];
    }

    /// <summary>Lets the current installer finish, because stopping one midway can leave a broken app.</summary>
    public void StopAfterCurrent()
    {
        _stopRequested = true;
        IsStopping = true;
    }
}
