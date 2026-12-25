using Avalonia.Input;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// Which side of a block on the time axis - a note on the roll or a unit on a lane - a press takes hold of to resize it.
public static class BlockSides
{
    private const double MaxGrabShareOfWidth = 0.25;

    // The side of a block a left press at a horizontal position takes hold of, or null in its middle, outside it or with a modifier key held.
    public static BlockSide? SideAt(double x, int startTick, int lengthTicks, KeyModifiers modifiers)
    {
        double left = RollMetrics.XOfTick(startTick);
        double right = RollMetrics.XOfTick(startTick + lengthTicks);
        if (modifiers != KeyModifiers.None || x < left || x > right)
        {
            return null;
        }

        double grabWidth = Math.Min(Space.Px6, (right - left) * MaxGrabShareOfWidth);
        if (x <= left + grabWidth)
        {
            return BlockSide.Left;
        }

        return x >= right - grabWidth ? BlockSide.Right : null;
    }

    // The cursor shown where a press takes hold of a side: the resize one, or the plain one where it takes hold of none.
    public static Cursor? CursorOver(BlockSide? side)
    {
        return side is null ? null : AppCursors.HorizontalResize;
    }
}
