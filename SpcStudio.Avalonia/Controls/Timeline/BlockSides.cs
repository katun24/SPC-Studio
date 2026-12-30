using Avalonia.Input;
using SpcStudio.Model;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// Which side of a block on the time axis - a note on the roll, a unit on a lane or a selection on a waveform - a press takes hold of to resize it.
public static class BlockSides
{
    private const double GrabReach = Space.Px4;
    private const double MaxGrabShareOfWidth = 0.25;

    // The block and its side a left press at a horizontal position takes hold of - of the block under the pointer, or where there is none of the nearest of
    // some blocks within reach - or null where it takes hold of none.
    public static (TBlock Block, BlockSide Side)? GrabbedAt<TBlock>(double x, TBlock? blockUnderPointer, IEnumerable<TBlock> blocksBesidePointer, KeyModifiers modifiers)
        where TBlock : struct, ILaneUnit<TBlock>
    {
        if ((blockUnderPointer ?? GrabDistance.Nearest(blocksBesidePointer, block => DistanceOutside(x, block), GrabReach)) is not TBlock grabbed)
        {
            return null;
        }

        var (left, right) = EdgesOf(grabbed);
        return SideBetween(x, left, right, modifiers) is BlockSide side ? (grabbed, side) : null;
    }

    // The side of a block drawn between two horizontal positions a left press at a third takes hold of, a little inside the block or outside it, or null in
    // its middle, further away or with a modifier key held.
    public static BlockSide? SideBetween(double x, double left, double right, KeyModifiers modifiers)
    {
        if (modifiers != KeyModifiers.None || x < left - GrabReach || x > right + GrabReach)
        {
            return null;
        }

        double reachInside = Math.Min(GrabReach, (right - left) * MaxGrabShareOfWidth);
        if (x <= left + reachInside)
        {
            return BlockSide.Left;
        }

        return x >= right - reachInside ? BlockSide.Right : null;
    }

    // The cursor shown where a press takes hold of a side: the resize one, or the plain one where it takes hold of none.
    public static Cursor? CursorOver(BlockSide? side)
    {
        return side is null ? null : AppCursors.HorizontalResize;
    }

    // How far a horizontal position stands outside a block, below zero inside it.
    private static double DistanceOutside<TBlock>(double x, TBlock block) where TBlock : struct, ILaneUnit<TBlock>
    {
        var (left, right) = EdgesOf(block);
        return Math.Max(left - x, x - right);
    }

    // The horizontal positions a block is drawn between.
    private static (double Left, double Right) EdgesOf<TBlock>(TBlock block) where TBlock : struct, ILaneUnit<TBlock>
    {
        return (RollMetrics.XOfTick(block.StartTick), RollMetrics.XOfTick(block.EndTick()));
    }
}
