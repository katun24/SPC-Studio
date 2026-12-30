using System.Collections.Immutable;

namespace SpcStudio.Model;

// What a note's pitch bend rows come to on the note: the bends it plays of them, the rows it holds of its instrument's, and how far they reach.
public static class BendChains
{
    // The bends a note at a pitch and of a length plays of its rows, everything from the first that would carry it off the roll on left out.
    public static ImmutableArray<PitchBend> PlayedOn(ImmutableArray<BendRow> rows, int semitone, int noteLengthTicks)
    {
        return PitchBend.WithinRoll(StretchRows.PlayedOn<BendRow, PitchBend>(rows, noteLengthTicks), semitone);
    }

    // The part of an instrument's bends a note of a length plays wherever it sits, which is what the note's row has to leave room for.
    public static ImmutableArray<PitchBend> PlayableOn(Instrument instrument, int noteLengthTicks)
    {
        return PitchBend.Playable(StretchRows.PlayedOn<BendRow, PitchBend>(instrument.BendRows, noteLengthTicks), noteLengthTicks, instrument.IsHeld);
    }

    // The rows a note standing on its instrument's rung holds: the instrument's as they are where the note plays every bend of them and all of them stay on the roll, and otherwise ones that play as
    // many as it can.
    public static ImmutableArray<BendRow> HeldByNote(ImmutableArray<BendRow> instrumentRows, int semitone, int noteLengthTicks, bool isHeld)
    {
        if (instrumentRows.IsEmpty)
        {
            return instrumentRows;
        }

        var bends = StretchRows.PlayedOn<BendRow, PitchBend>(instrumentRows, noteLengthTicks);
        var carriedBends = PitchBend.Carried(bends, semitone, noteLengthTicks, isHeld);
        if (carriedBends.Length == bends.Length && IsHeldOnRoll(instrumentRows, semitone))
        {
            return instrumentRows;
        }

        return StretchRows.RowsOn<BendRow, PitchBend>(carriedBends, noteLengthTicks);
    }

    // The rows of a note cut to an earlier end, a ramp that starts in front of the new end keeping its slope.
    public static ImmutableArray<BendRow> CutToLength(Note note, int lengthTicks)
    {
        int endTicks = 0;
        foreach (var bend in note.Bends)
        {
            int rampStartTicks = endTicks + bend.DelayTicks;
            endTicks = rampStartTicks + bend.LengthTicks;
            if (rampStartTicks < lengthTicks && endTicks > lengthTicks)
            {
                return StretchRows.RowsOn<BendRow, PitchBend>(note.Bends, lengthTicks);
            }
        }

        return AutoRows.CutToSpan(note.BendRows, 0, note.LengthTicks, lengthTicks, rows => rows);
    }

    // The longest a row that is not the auto row may be: as long as a ramp can last where it slides, and as long as any row otherwise.
    public static int MaxLengthTicksOf(BendRow row)
    {
        return row.IsOff ? AutoRows.MaxTotalTicks : PitchBend.MaxLengthTicks;
    }

    // Whether a note at a pitch stays on the roll whichever of its rows it plays.
    public static bool IsHeldOnRoll(ImmutableArray<BendRow> rows, int semitone)
    {
        return StartsHeldIn(Song.SemitoneRange, rows).Contains(semitone);
    }

    // The pitches a note can start from while every pitch its rows can carry it to stays inside a band.
    public static ValueRange StartsHeldIn(ValueRange band, ImmutableArray<BendRow> rows)
    {
        var (lowestSemitones, highestSemitones) = Reach(rows);
        return band.HoldingReach(lowestSemitones, highestSemitones);
    }

    // The lowest and the highest pitch rows can reach, in semitones from the note's own: with every row played, and with the auto row skipped as a note too short for it
    // does.
    public static (int Lowest, int Highest) Reach(ImmutableArray<BendRow> rows)
    {
        var reaches = OffsetsAsPlayed(rows).Select(offsets => PitchBend.Reach(offsets)).ToList();
        return (reaches.Min(reach => reach.Lowest), reaches.Max(reach => reach.Highest));
    }

    // The offsets the row at an index can hold on a note at a pitch: those that keep every pitch the note can reach inside the roll.
    public static ValueRange OffsetRangeOn(ImmutableArray<BendRow> rows, int rowIndex, int semitone)
    {
        return OffsetRangeOf(rows, rowIndex, (offsetsInFront, reachBehind) =>
        {
            int startSemitone = semitone + offsetsInFront.Sum();
            return Song.SemitoneRange.HoldingReach(startSemitone + reachBehind.Lowest, startSemitone + reachBehind.Highest);
        });
    }

    // The offsets the row at an index can hold on rows with no pitch of their own: those that keep all of them no wider than the roll.
    public static ValueRange OffsetRangeAnywhere(ImmutableArray<BendRow> rows, int rowIndex)
    {
        return OffsetRangeOf(rows, rowIndex, (offsetsInFront, reachBehind) =>
        {
            int startSemitones = offsetsInFront.Sum();
            var reachInFront = PitchBend.Reach(offsetsInFront);
            return new(
                reachInFront.Highest - PitchBend.MaxReachSemitones - startSemitones - reachBehind.Lowest, PitchBend.MaxReachSemitones + reachInFront.Lowest - startSemitones - reachBehind.Highest);
        });
    }

    // The offsets the row at an index can hold however many ticks the auto row is left, given what the offsets in front of it and the reach of the ones behind it allow it.
    private static ValueRange OffsetRangeOf(
        ImmutableArray<BendRow> rows, int rowIndex, Func<ImmutableArray<int>, (int Lowest, int Highest), ValueRange> rangeBetween)
    {
        IEnumerable<ImmutableArray<int>> playedOffsets = rowIndex == AutoRows.AutoIndexOf(rows) ? [OffsetsOf(rows)] : OffsetsAsPlayed(rows);
        return ValueRange.SharedBy([.. playedOffsets.Select(offsets => rangeBetween(offsets[..rowIndex], PitchBend.Reach(offsets[(rowIndex + 1)..])))]);
    }

    // The offsets of rows as a note long enough for every one of them slides by them, and as a note that leaves the auto row no ticks does, sliding by nothing there.
    private static ImmutableArray<int>[] OffsetsAsPlayed(ImmutableArray<BendRow> rows)
    {
        var offsets = OffsetsOf(rows);
        return rows.IsEmpty ? [offsets] : [offsets, offsets.SetItem(AutoRows.AutoIndexOf(rows), 0)];
    }

    // The offset of each row.
    private static ImmutableArray<int> OffsetsOf(ImmutableArray<BendRow> rows)
    {
        return [.. rows.Select(row => row.OffsetSemitones)];
    }
}
