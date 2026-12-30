using System.Collections.Immutable;

namespace SpcStudio.Model;

// A note's bend nodes as a list of draggable joints - its start and its end, and every place between them where one of its pitch bend rows ends and the next begins - and the note that results from
// editing one.
public static class BendNodes
{
    // The rows of a note with a node on its start and one on its end alone: one row holding the pitch.
    private static readonly ImmutableArray<BendRow> LevelRows = [new BendRow(OffsetRows.FirstOffsetTicks, 0)];

    // The nodes of a note in time order - opening on its start and closing on its end or on the end of a ramp past it - or empty where it holds no pitch bend rows.
    public static ImmutableArray<BendNode> NodesOf(Note note)
    {
        if (note.BendRows.IsEmpty)
        {
            return [];
        }

        var nodes = new List<BendNode> { new(0, note.Semitone) };
        foreach (var stretch in BendStretches.PlayedOn(note.BendRows, note.LengthTicks))
        {
            nodes.Add(new BendNode(nodes[^1].Tick + stretch.LengthTicks, nodes[^1].Semitone + stretch.OffsetSemitones));
        }

        return [.. nodes];
    }

    // The rows of a note of a length with a node at each tick that stands inside one holding the pitch, no rows holding the pitch over the whole note first.
    public static ImmutableArray<BendRow> WithLevelNodesAt(ImmutableArray<BendRow> rows, IReadOnlyCollection<int> ticks, int noteLengthTicks)
    {
        var nodedRows = rows.IsEmpty && ticks.Any(tick => IsTickOnNote(tick, noteLengthTicks)) ? LevelRows : rows;
        foreach (int tick in ticks)
        {
            var stretches = BendStretches.PlayedOn(nodedRows, noteLengthTicks);
            if (StretchAround(stretches, tick) is var (stretchIndex, ticksInFront) && stretches[stretchIndex].IsLevel)
            {
                nodedRows = BendStretches.RowsPlaying(nodedRows, stretches, BendStretches.WithStretchParted(stretches, stretchIndex, ticksInFront, 0)) ?? nodedRows;
            }
        }

        return nodedRows;
    }

    // Whether a tick from a note's start is one a node can stand on: the note's start, its end or anywhere between.
    public static bool IsTickOnNote(int tick, int noteLengthTicks)
    {
        return tick >= 0 && tick <= noteLengthTicks;
    }

    // The ticks from a note's start a node can be moved between: a tick clear of the node either side, the start node free to run left to the song's own start and the last node free to run right.
    public static (int Lowest, int Highest) TickRangeOf(Note note, int nodeIndex)
    {
        return TickRangeAmong(note, NodesOf(note), nodeIndex);
    }

    // Whether a node stands beside a level stretch too long for a ramp, which holds it on its row.
    public static bool IsNodeHeldOnRow(Note note, int nodeIndex)
    {
        if (!TryGetNodes(note, nodeIndex, out var nodes))
        {
            return false;
        }

        return IsLevelStretchTooLongForRamp(nodes, nodeIndex - 1) || IsLevelStretchTooLongForRamp(nodes, nodeIndex);
    }

    // The note that results from dragging a node to a tick from the note's start and a semitone - along its row alone where that leaves it held on its row
    // - having been as far left as a tick since the press, or null where the drag cannot take it there.
    public static Note? WithNodeDragged(Note note, int nodeIndex, int tick, int semitone, int leftmostTick)
    {
        if (!TryGetNodes(note, nodeIndex, out var nodes))
        {
            return null;
        }

        if (WithNodeAt(note, nodeIndex, tick, nodes[nodeIndex].Semitone, leftmostTick) is Note movedAlongRow && IsNodeHeldOnRow(movedAlongRow, nodeIndex))
        {
            return movedAlongRow;
        }

        return WithNodeAt(note, nodeIndex, tick, semitone, leftmostTick);
    }

    // The note that results from taking one node off, the path running straight from the node in front of it to the one behind it - or, for the start or the end of a note holding no other node, the
    // note left without rows at the other one's pitch - or null where the start or the end has others beside it or the two stretches joined slide for longer than a ramp can last.
    public static Note? WithNodeRemoved(Note note, int nodeIndex)
    {
        if (!TryGetNodes(note, nodeIndex, out var nodes))
        {
            return null;
        }

        if (nodeIndex > 0 && nodeIndex < nodes.Length - 1)
        {
            var stretches = BendStretches.PlayedOn(note.BendRows, note.LengthTicks);
            return WithStretches(note, stretches, BendStretches.WithStretchesJoined(note.BendRows, stretches, nodeIndex));
        }

        if (nodes.Length > 2)
        {
            return null;
        }

        return note with { Semitone = nodes[nodes.Length - 1 - nodeIndex].Semitone, BendRows = [] };
    }

    // The note that results from putting a new node on a note's path at a tick from its start, on the row nearest the path there, with the new node's
    // index, or null where the tick is outside the note or already holds a node. A note with no nodes gets one on its start and one on its end with it,
    // and a node put on a note's end cuts off a ramp running past it.
    public static (Note Note, int NodeIndex)? WithNodeInserted(Note note, int tick)
    {
        if (!IsTickOnNote(tick, note.LengthTicks) || NodesOf(note).Any(node => node.Tick == tick))
        {
            return null;
        }

        var nodedNote = note.BendRows.IsEmpty ? note with { BendRows = LevelRows } : note;
        var stretches = BendStretches.PlayedOn(nodedNote.BendRows, note.LengthTicks);
        if (StretchAround(stretches, tick) is var (stretchIndex, ticksInFront))
        {
            var newStretches = BendStretches.WithStretchParted(stretches, stretchIndex, ticksInFront, SemitonesAfter(stretches[stretchIndex], ticksInFront));
            if (tick == note.LengthTicks)
            {
                newStretches.RemoveAt(stretchIndex + 1);
            }

            if (WithStretches(nodedNote, stretches, newStretches) is not Note partedNote)
            {
                return null;
            }

            nodedNote = partedNote;
        }

        return (nodedNote, NodesOf(nodedNote).IndexOf(NodesOf(nodedNote).First(node => node.Tick == tick)));
    }

    // The note that results from putting one node at a tick and a semitone, the drag having been as far left as a tick: the start node moving the note's
    // start, the node on its end moving the end, and a node past the end cutting the note wherever it has been back to the end or inside it.
    private static Note? WithNodeAt(Note note, int nodeIndex, int tick, int semitone, int leftmostTick)
    {
        if (!TryGetNodes(note, nodeIndex, out var nodes))
        {
            return null;
        }

        var (lowestTick, highestTick) = TickRangeAmong(note, nodes, nodeIndex);
        int moveTicks = Math.Clamp(tick, lowestTick, highestTick) - nodes[nodeIndex].Tick;
        int moveSemitones = Song.SemitoneRange.Clamp(semitone) - nodes[nodeIndex].Semitone;

        // The stretches on either side of the node, the one in front ending where the node goes and the one behind starting there.
        var stretches = BendStretches.PlayedOn(note.BendRows, note.LengthTicks);
        var movedStretches = stretches.ToList();
        if (nodeIndex > 0)
        {
            movedStretches[nodeIndex - 1] = LengthenedBy(stretches[nodeIndex - 1], moveTicks, moveSemitones);
        }

        if (nodeIndex < stretches.Count)
        {
            movedStretches[nodeIndex] = LengthenedBy(stretches[nodeIndex], -moveTicks, -moveSemitones);
        }

        if (nodeIndex == 0)
        {
            return WithStretches(
                note with { StartTick = note.StartTick + moveTicks, LengthTicks = note.LengthTicks - moveTicks, Semitone = note.Semitone + moveSemitones }, stretches, movedStretches);
        }

        // The note's length once the node has moved: the node's tick where it is on the end, and as far left as a node past the end has been inside it.
        int lengthTicks = note.LengthTicks;
        if (nodes[nodeIndex].Tick == note.LengthTicks)
        {
            lengthTicks += moveTicks;
        }
        else if (nodes[nodeIndex].Tick > note.LengthTicks)
        {
            lengthTicks = Math.Min(note.LengthTicks, Math.Max(leftmostTick, lowestTick));
        }

        return WithStretches(note with { LengthTicks = lengthTicks }, stretches, movedStretches);
    }

    // The ticks a node in a list of a note's nodes can be moved between.
    private static (int Lowest, int Highest) TickRangeAmong(Note note, ImmutableArray<BendNode> nodes, int nodeIndex)
    {
        if (nodeIndex == 0)
        {
            return (-note.StartTick, Math.Min(nodes[1].Tick, note.LengthTicks) - 1);
        }

        int highestTick = nodeIndex < nodes.Length - 1 ? nodes[nodeIndex + 1].Tick - 1 : int.MaxValue;
        return (nodes[nodeIndex - 1].Tick + 1, highestTick);
    }

    // Which stretch a tick from the note's start stands inside, clear of both its ends, and the ticks of it in front of that tick, or null where it stands inside none.
    private static (int StretchIndex, int TicksInFront)? StretchAround(IReadOnlyList<BendStretch> stretches, int tick)
    {
        int startTick = 0;
        for (int stretchIndex = 0; stretchIndex < stretches.Count; stretchIndex++)
        {
            int endTick = startTick + stretches[stretchIndex].LengthTicks;
            if (tick > startTick && tick < endTick)
            {
                return (stretchIndex, tick - startTick);
            }

            startTick = endTick;
        }

        return null;
    }

    // How many whole semitones a stretch has slid by after some of its ticks, a half one rounding away from where it started.
    private static int SemitonesAfter(BendStretch stretch, int ticks)
    {
        return (int)Math.Round(stretch.OffsetSemitones * ((double)ticks / stretch.LengthTicks), MidpointRounding.AwayFromZero);
    }

    // A stretch lasting some ticks longer and sliding some semitones further.
    private static BendStretch LengthenedBy(BendStretch stretch, int ticks, int semitones)
    {
        return stretch with { LengthTicks = stretch.LengthTicks + ticks, OffsetSemitones = stretch.OffsetSemitones + semitones };
    }

    // Whether the stretch from the node at an index to the one after it is level and longer than a ramp can be.
    private static bool IsLevelStretchTooLongForRamp(ImmutableArray<BendNode> nodes, int fromIndex)
    {
        if (fromIndex < 0 || fromIndex + 1 >= nodes.Length)
        {
            return false;
        }

        var (from, to) = (nodes[fromIndex], nodes[fromIndex + 1]);
        return from.Semitone == to.Semitone && to.Tick - from.Tick > PitchBend.MaxLengthTicks;
    }

    // A note's nodes, answering whether there is one at an index.
    private static bool TryGetNodes(Note note, int nodeIndex, out ImmutableArray<BendNode> nodes)
    {
        nodes = NodesOf(note);
        return nodeIndex >= 0 && nodeIndex < nodes.Length;
    }

    // A note holding the rows that play stretches made from the ones its own rows played, or null where no rows can or they would carry it off the roll.
    private static Note? WithStretches(Note note, IReadOnlyList<BendStretch> oldStretches, IReadOnlyList<BendStretch> newStretches)
    {
        if (BendStretches.RowsPlaying(note.BendRows, oldStretches, newStretches) is not { } rows || !BendChains.IsHeldOnRoll(rows, note.Semitone))
        {
            return null;
        }

        return note with { BendRows = rows };
    }
}
