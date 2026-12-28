using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TiToolbox.Core.Language;
using TiToolbox.Core.Platform;
using TiToolbox.Core.Tweaks;
using TiToolbox.Services;

namespace TiToolbox.Views;

public sealed record GroupCard(string EnglishName, string EnglishDescription, string Glyph, TweakGroup Group, TweakGroup Root = TweakGroup.General)
{
    public string Name => Loc.T(EnglishName);
    public string Description => Loc.T(EnglishDescription);
}

/// <summary>Toggles of one group of General Configuration or Interface Tweaks. Opened with a group, or with a toggle to point out.</summary>
public sealed partial class ConfigPage : Page
{
    private static readonly GroupCard[] Groups =
    [
        new("AI Features", "Copilot, Recall and Click to Do", "\uE99A", TweakGroup.AiFeatures),
        new("File Sharing", "Sharing files and folders with other PCs", "\uEC27", TweakGroup.FileSharing),
        new("Windows Update", "The update service and update delays", "\uE895", TweakGroup.WindowsUpdate),
        new("Start Menu", "Recent apps, suggestions and notifications", "\uE71D", TweakGroup.StartMenu, TweakGroup.Interface),
        new("Context Menu", "The menu that opens when you right-click", "\uE8FD", TweakGroup.ContextMenu, TweakGroup.Interface),
        new("File Explorer", "Files, folders and the sidebar", "\uEC50", TweakGroup.FileExplorer, TweakGroup.Interface),
    ];

    public TweakGroup Group { get; private set; }

    public ConfigPage() => InitializeComponent();

    public static string PathOf(TweakGroup group) =>
        group == RootOf(group) ? NameOf(group) : $"{NameOf(RootOf(group))} / {NameOf(group)}";

    /// <summary>The menu page a group belongs to: General or Interface.</summary>
    public static TweakGroup RootOf(TweakGroup group) => Groups.FirstOrDefault(g => g.Group == group)?.Root ?? group;

    /// <summary>The group that a navigation parameter opens.</summary>
    public static TweakGroup GroupOf(object parameter) =>
        parameter is TweakItem item ? item.Tweak.Group : Enum.Parse<TweakGroup>((string)parameter);

    private static string NameOf(TweakGroup group) => group switch
    {
        TweakGroup.General => Loc.T("General Configuration"),
        TweakGroup.Interface => Loc.T("Interface Tweaks"),
        _ => Groups.First(g => g.Group == group).Name,
    };

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        TweakItem? target = e.Parameter as TweakItem;
        Group = GroupOf(e.Parameter);
        TweakGroup root = RootOf(Group);
        bool isRoot = Group == root;

        Breadcrumb.ItemsSource = isRoot ? new[] { NameOf(root) } : new[] { NameOf(root), NameOf(Group) };
        GroupList.ItemsSource = isRoot ? Groups.Where(g => g.Root == root).ToList() : null;
        ToggleList.ItemsSource = App.Tweaks.Items.Where(i => i.Tweak.Group == Group).ToList();
        ExplorerCard.Visibility = root == TweakGroup.Interface ? Visibility.Visible : Visibility.Collapsed;
        AdminNotice.Visibility = InteractiveUser.IsElevated ? Visibility.Collapsed : Visibility.Visible;
        ShowPending();
        App.Tweaks.PropertyChanged += OnTweaksChanged;
        if (target is not null) Loaded += (_, _) => PageHelper.ShowItem(ToggleList, target);
        // Another program may have changed a setting since the page was last open.
        await App.Tweaks.RefreshAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => App.Tweaks.PropertyChanged -= OnTweaksChanged;

    private void OnTweaksChanged(object? sender, PropertyChangedEventArgs e) => ShowPending();

    private void ShowPending()
    {
        PendingNotice.Visibility = App.Tweaks.Pending == AfterChange.None ? Visibility.Collapsed : Visibility.Visible;
        PendingNotice.Title = App.Tweaks.Pending switch
        {
            AfterChange.Restart => Loc.T("Restart your PC to finish applying your changes."),
            AfterChange.Explorer => Loc.T("Restart Explorer to finish applying your changes."),
            _ => Loc.T("Sign out of Windows and back in to finish applying your changes."),
        };
    }

    private async void OnToggled(object sender, RoutedEventArgs e)
    {
        ToggleSwitch toggle = (ToggleSwitch)sender;
        // Showing a state that was read from Windows also raises this event.
        if (toggle.Tag is not TweakItem item || !item.CanChange || toggle.IsOn == item.IsOn) return;
        await App.Tweaks.ChangeAsync(item, toggle.IsOn);
    }

    private async void OnChosen(object sender, SelectionChangedEventArgs e)
    {
        ComboBox box = (ComboBox)sender;
        // Filling the list and showing the state that was read also raise this event.
        if (box.Tag is not TweakItem item || !item.CanChange || box.SelectedIndex < 0 || box.SelectedIndex == item.ChoiceIndex) return;
        await App.Tweaks.ChangeAsync(item, box.SelectedIndex == 0);
    }

    private async void OnRestartExplorer(object sender, RoutedEventArgs e)
    {
        if (!await Dialogs.ConfirmAsync(Loc.T("Restart Explorer?"),
                Loc.T("Open folder windows will close, and file copies that are still running will stop. The taskbar disappears for a moment."),
                Loc.T("Restart Explorer"))) return;
        RestartButton.IsEnabled = false;
        try
        {
            await App.Tweaks.RestartExplorerAsync();
        }
        catch (Exception ex)
        {
            Log.Error("Could not restart Explorer", ex);
            await Dialogs.ShowAsync(Loc.T("Could not restart Explorer"), ex.Message);
        }
        RestartButton.IsEnabled = true;
    }

    private void OnGroupClicked(object? sender, EventArgs e) =>
        Frame.Navigate(typeof(ConfigPage), ((GroupCard)((FrameworkElement)sender!).Tag).Group.ToString());

    private void OnBreadcrumbClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (args.Index == 0 && Group != RootOf(Group)) Frame.Navigate(typeof(ConfigPage), RootOf(Group).ToString());
    }
}
