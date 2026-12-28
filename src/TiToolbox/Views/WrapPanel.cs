using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace TiToolbox.Views;

/// <summary>Puts its children side by side and starts a new row when one is full.</summary>
public sealed partial class WrapPanel : Panel
{
    public double Spacing { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in Children) child.Measure(new Size(available.Width, double.PositiveInfinity));
        return Place(available.Width, arrange: false);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Place(final.Width, arrange: true);
        return final;
    }

    private Size Place(double width, bool arrange)
    {
        double x = 0, y = 0, row = 0, widest = 0;
        foreach (UIElement child in Children)
        {
            Size size = child.DesiredSize;
            if (x > 0 && x + size.Width > width)
            {
                x = 0;
                y += row + Spacing;
                row = 0;
            }
            if (arrange) child.Arrange(new Rect(x, y, size.Width, size.Height));
            widest = Math.Max(widest, x + size.Width);
            x += size.Width + Spacing;
            row = Math.Max(row, size.Height);
        }
        return new Size(widest, y + row);
    }
}
