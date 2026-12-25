using SpcStudio.Model;

namespace SpcStudio.Controls;

// The snap arithmetic a block is placed, moved and resized by along the time axis - a note on the roll and a unit on a lane alike.
public static class SnapSpan
{
    // A block stretched from its resize start to the cursor's tick, ending at the end of the cursor's snap step and dragging the start left with a
    // cursor taken before it, no shorter than one snap step or the block's own length.
    public static (int Start, int Length) ResizedToTick(Song song, int tick, ref int resizeStart, int ownLength)
    {
        int shortest = Math.Min(song.SnapTicks, ownLength);

        if (tick < resizeStart)
        {
            resizeStart = tick < 0 ? 0 : song.SnapDown(tick);
        }

        int end = song.SnapDown(tick) + song.SnapTicks;
        return (resizeStart, Math.Max(end - resizeStart, shortest));
    }

    // A length changed by a drag's delta, held to one snap step or to its own length where that is shorter.
    public static int Lengthened(Song song, int ownLength, int delta)
    {
        return Math.Max(ownLength + delta, Math.Min(song.SnapTicks, ownLength));
    }

    // How far a drag from one horizontal position to another carries one side of a block, in ticks: to the snap position nearest where
    // the drag has it, or nowhere while it is no further from where it was.
    public static int SideMoveTicks(Song song, int start, int length, BlockSide side, double fromX, double toX)
    {
        int sideTick = side == BlockSide.Left ? start : start + length;
        double sideX = RollMetrics.XOfTick(sideTick);
        double draggedX = sideX + toX - fromX;
        int snappedTick = RollMetrics.SnappedTickAtX(song, draggedX);
        bool isNearestWhereItWas = Math.Abs(draggedX - sideX) <= Math.Abs(draggedX - RollMetrics.XOfTick(snappedTick));
        return isNearestWhereItWas ? 0 : snappedTick - sideTick;
    }

    // A block with one side moved by some ticks and the other left where it is, no shorter than one snap step or the block's own length.
    public static (int Start, int Length) WithSideMoved(Song song, int start, int length, BlockSide side, int movedTicks)
    {
        if (side == BlockSide.Right)
        {
            return (start, Lengthened(song, length, movedTicks));
        }

        int newLength = Lengthened(song, length, -movedTicks);
        return (start + length - newLength, newLength);
    }

    // How far a selection laid down again under the cursor moves: its anchor to the cursor's snap step, and no member before the start of the song.
    public static int OffsetToCursor(Song song, int tick, int anchorStart, int earliest)
    {
        return Math.Max(song.SnapDown(tick) - anchorStart, -earliest);
    }
}
