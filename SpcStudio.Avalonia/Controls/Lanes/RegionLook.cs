using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace SpcStudio.Controls;

// What a lane's region is drawn with, all from one cell brush: the band under its lines, its lines and the value's text.
public sealed record RegionLook(IBrush Band, Pen Line, IBrush Text)
{
    public const double BandOpacity = 0.22;
    private const double LineThickness = 1.4;
    private const double LineOpacity = 0.75;

    // How far a line along the top or the foot of the lane is drawn in, so the whole of its stroke shows.
    public const double LineEdgeInset = LineThickness / 2;

    // The look of a region drawn in a cell brush.
    public static RegionLook Of(IBrush cell)
    {
        return new RegionLook(WithOpacity(cell, BandOpacity), new Pen(WithOpacity(cell, LineOpacity), LineThickness), cell);
    }

    // The same brush's color at a lower opacity.
    private static IBrush WithOpacity(IBrush brush, double opacity)
    {
        return new ImmutableSolidColorBrush(brush is ISolidColorBrush solid ? solid.Color : Colors.Transparent, opacity);
    }
}
