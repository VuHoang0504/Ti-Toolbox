using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace TiToolbox.Services;

public static class PageHelper
{
    /// <summary>Scrolls to a search result and gives it a visible keyboard focus.</summary>
    public static void ShowItem(ItemsControl list, object item)
    {
        if (list.ContainerFromItem(item) is not FrameworkElement container) return;
        container.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.3 });
        FirstFocusable(container)?.Focus(FocusState.Keyboard);
    }

    private static Control? FirstFocusable(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is Control { IsTabStop: true, IsEnabled: true, Visibility: Visibility.Visible } control) return control;
            if (FirstFocusable(child) is Control nested) return nested;
        }
        return null;
    }
}
