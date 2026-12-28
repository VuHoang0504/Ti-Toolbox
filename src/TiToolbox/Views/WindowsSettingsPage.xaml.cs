using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TiToolbox.Services;

namespace TiToolbox.Views;

public sealed partial class WindowsSettingsPage : Page
{
    public WindowsSettingsPage()
    {
        InitializeComponent();
        LinkList.ItemsSource = SettingsLinks.All;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is SettingsLink link) Loaded += (_, _) => PageHelper.ShowItem(LinkList, link);
    }

    private async void OnLinkClicked(object? sender, EventArgs e) =>
        await Launcher.OpenAsync((string)((FrameworkElement)sender!).Tag);
}
