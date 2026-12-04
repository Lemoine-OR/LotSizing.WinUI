using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotSizing.Desktop;

internal static class TableAppearance
{
    public static CornerRadius Radius => new(6);

    public static Brush Surface(bool heading) =>
        (Brush)Application.Current.Resources[heading
            ? "SubtleFillColorSecondaryBrush"
            : "CardBackgroundFillColorDefaultBrush"];

    public static Grid Row(bool heading, double spacing = 12, double horizontalInset = 12)
    {
        return new Grid
        {
            Background = Surface(heading),
            CornerRadius = Radius,
            Padding = new Thickness(horizontalInset, 7, horizontalInset, 7),
            ColumnSpacing = spacing,
            RowSpacing = 4
        };
    }

    public static Border CellSurface(FrameworkElement child, bool heading, Thickness padding)
    {
        return new Border
        {
            Child = child,
            Background = Surface(heading),
            CornerRadius = Radius,
            Padding = padding
        };
    }
}
