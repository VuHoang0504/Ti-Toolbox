using CommunityToolkit.Mvvm.ComponentModel;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;
using TiToolbox.Core.Tweaks;

namespace TiToolbox.Services;

public sealed partial class TweakItem(Tweak tweak) : ObservableObject
{
    public Tweak Tweak { get; } = tweak;
    public string Name => Loc.T(Tweak.Name);
    public string Description => Loc.T(Tweak.Description);
    /// <summary>Names to choose from, on first, when this is not a plain switch.</summary>
    public string[]? Choices => Tweak.Choices is var (on, off) ? [Loc.T(on), Loc.T(off)] : null;
    public bool IsChoice => Tweak.Choices is not null;
    public bool IsSwitch => !IsChoice;
    public int ChoiceIndex => IsOn ? 0 : 1;

    public string? OffWarning => Tweak.OffWarning is string warning ? Loc.T(warning) : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChoiceIndex))]
    public partial bool IsOn { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    public partial bool IsBusy { get; set; } = true;

    /// <summary>False when Windows does not have this feature or its state can't be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    public partial bool IsAvailable { get; set; } = true;

    public bool CanChange => !IsBusy && IsAvailable && (!Tweak.RequiresAdmin || InteractiveUser.IsElevated || RegistryRoot.Sandbox is not null);

    /// <summary>Makes the switch show the real state again after a refused change.</summary>
    public void ShowRealState()
    {
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(ChoiceIndex));
    }
}

/// <summary>The toggles and their live state.</summary>
public sealed partial class TweakList : ObservableObject
{
    private readonly TweakEngine _engine = new();

    public TweakItem[] Items { get; } = [.. TweakCatalog.All.Select(t => new TweakItem(t))];

    /// <summary>What the user still has to do for earlier changes to take effect.</summary>
    [ObservableProperty]
    public partial AfterChange Pending { get; set; }

    public async Task RestartExplorerAsync()
    {
        await InteractiveUser.RestartExplorerAsync();
        if (Pending == AfterChange.Explorer) Pending = AfterChange.None;
    }

    public async Task RefreshAsync()
    {
        foreach (TweakItem item in Items)
        {
            try
            {
                item.IsOn = await _engine.IsOnAsync(item.Tweak);
                item.IsAvailable = true;
            }
            catch (Exception ex)
            {
                Log.Error($"Could not read {item.Tweak.Key}", ex);
                item.IsAvailable = false;
            }
            item.IsBusy = false;
        }
    }

    /// <summary>Changes one toggle for the user, asking first when turning it off has a cost.</summary>
    public async Task ChangeAsync(TweakItem item, bool on)
    {
        if (!on && item.OffWarning is string warning &&
            !await Dialogs.ConfirmAsync(Loc.F("Turn off {0}?", item.Name), warning, Loc.T("Turn off")))
        {
            item.ShowRealState();
            return;
        }
        if (await ApplyAsync(item, on) is string error) await Dialogs.ShowAsync(Loc.F("Could not change {0}", item.Name), error);
    }

    /// <summary>Applies without asking. Returns the reason when it failed.</summary>
    public async Task<string?> ApplyAsync(TweakItem item, bool on)
    {
        item.IsBusy = true;
        TweakResult result = await _engine.SetAsync(item.Tweak, on);
        if (result.Succeeded && item.Tweak.After > Pending) Pending = item.Tweak.After;
        // Changing the power plan also changes other toggles, so all are read again.
        await RefreshAsync();
        item.ShowRealState();
        return result.Error;
    }
}
