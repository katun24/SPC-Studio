using System.Collections.Immutable;

namespace SpcStudio.Model;

// The straight stretches a note's pitch bend rows play, and the rows that hold them once some have been changed, split or joined.
public static class BendStretches
{
    // The stretches a note of a length plays of its rows in order, a row sliding for longer than a ramp can last holding the pitch over the rest of itself.
    public static List<BendStretch> PlayedOn(ImmutableArray<BendRow> rows, int noteLengthTicks)
    {
        var stretches = new List<BendStretch>(rows.Length);
        int startTicks = 0;
        foreach (var (rowIndex, rowLengthTicks) in AutoRows.PlayedLengthsOn(rows, noteLengthTicks))
        {
            int slideTicks = rows[rowIndex].IsOff ? 0 : BendRow.StretchTicksOf(rowLengthTicks, noteLengthTicks - startTicks);
            if (slideTicks > 0)
            {
                stretches.Add(new BendStretch(rowIndex, slideTicks, rows[rowIndex].OffsetSemitones));
            }

            int heldTicks = rowLengthTicks - slideTicks;
            if (heldTicks > 0)
            {
                int heardTicks = Math.Min(heldTicks, noteLengthTicks - startTicks - slideTicks);
                stretches.Add(new BendStretch(rowIndex, heardTicks, 0, heldTicks - heardTicks));
            }

            startTicks += rowLengthTicks;
        }

        return stretches;
    }

    // The stretches with the one at an index parted in two after some ticks, the first part sliding by some semitones and the second by the rest.
    public static List<BendStretch> WithStretchParted(IReadOnlyList<BendStretch> stretches, int stretchIndex, int ticksInFront, int semitonesInFront)
    {
        var parted = stretches[stretchIndex];
        var partInFront = parted with { LengthTicks = ticksInFront, OffsetSemitones = semitonesInFront, UnheardTicks = 0 };
        var partBehind = parted with { LengthTicks = parted.LengthTicks - ticksInFront, OffsetSemitones = parted.OffsetSemitones - semitonesInFront };
        return [.. stretches.Take(stretchIndex), partInFront, partBehind, .. stretches.Skip(stretchIndex + 1)];
    }

    // The stretches with the one at an index joined to the one in front of it, on the auto row where either stood on it.
    public static List<BendStretch> WithStretchesJoined(ImmutableArray<BendRow> rows, IReadOnlyList<BendStretch> stretches, int stretchIndex)
    {
        var (inFront, behind) = (stretches[stretchIndex - 1], stretches[stretchIndex]);
        int joinedRowIndex = behind.RowIndex == AutoRows.AutoIndexOf(rows) ? behind.RowIndex : inFront.RowIndex;
        var joined = new BendStretch(joinedRowIndex, inFront.LengthTicks + behind.LengthTicks, inFront.OffsetSemitones + behind.OffsetSemitones, behind.UnheardTicks);
        return [.. stretches.Take(stretchIndex - 1), joined, .. stretches.Skip(stretchIndex + 1)];
    }

    // The rows that play stretches made from the ones a list of rows played, each row a stretch names holding its stretches, a row whose stretches have all gone leaving with them and a row the note
    // never reached staying as it was, or null where a stretch slides for longer than a ramp can last.
    public static ImmutableArray<BendRow>? RowsPlaying(ImmutableArray<BendRow> rows, IReadOnlyList<BendStretch> oldStretches, IReadOnlyList<BendStretch> newStretches)
    {
        if (newStretches.Any(stretch => !stretch.IsLevel && !PitchBend.LengthTicksRange.Contains(stretch.LengthTicks)))
        {
            return null;
        }

        var oldLengths = AutoRows.LengthsOf(rows);
        var newRows = new List<BendRow>();
        var newLengths = new List<int?>();
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            var stretchesOfRow = newStretches.Where(stretch => stretch.RowIndex == rowIndex).ToList();
            bool isAuto = oldLengths[rowIndex] is null;
            if (oldStretches.All(stretch => stretch.RowIndex != rowIndex))
            {
                newRows.Add(rows[rowIndex]);
                newLengths.Add(oldLengths[rowIndex]);
            }
            else if (isAuto && stretchesOfRow is [{ IsLevel: false, LengthTicks: PitchBend.MaxLengthTicks }, { IsLevel: true }])
            {
                newRows.Add(rows[rowIndex] with { OffsetSemitones = stretchesOfRow[0].OffsetSemitones });
                newLengths.Add(null);
            }
            else
            {
                newRows.AddRange(stretchesOfRow.Select(stretch => rows[rowIndex] with { OffsetSemitones = stretch.OffsetSemitones }));
                newLengths.AddRange(stretchesOfRow.Select((stretch, index) => isAuto && index == stretchesOfRow.Count - 1 ? (int?)null : RowTicksOf(stretch)));
            }
        }

        return AutoRows.WithLengths(newRows, newLengths);
    }

    // How long a row of its own plays a stretch: the ticks past the note's end with it where it holds the pitch.
    private static int RowTicksOf(BendStretch stretch)
    {
        return stretch.IsLevel ? stretch.LengthTicks + stretch.UnheardTicks : stretch.LengthTicks;
    }
}
