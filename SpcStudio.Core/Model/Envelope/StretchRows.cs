using System.Collections.Immutable;

namespace SpcStudio.Model;

// A note's pitch bend, vibrato or tremolo both ways round: its rows, one following another over the whole note, and the chain of stretches they play, each with the ticks it waits.
public static class StretchRows
{
    // The stretches a note of a length plays of its rows, the ticks in which a row plays nothing becoming the delay of the stretch behind them.
    public static ImmutableArray<TStretch> PlayedOn<TRow, TStretch>(ImmutableArray<TRow> rows, int noteLengthTicks) where TRow : struct, IStretchRow<TRow, TStretch>
    {
        if (rows.IsDefaultOrEmpty)
        {
            return [];
        }

        var stretches = ImmutableArray.CreateBuilder<TStretch>(rows.Length);
        int startTicks = 0;
        int delayTicks = 0;
        foreach (var (rowIndex, rowLengthTicks) in AutoRows.PlayedLengthsOn(rows, noteLengthTicks))
        {
            var row = rows[rowIndex];
            if (row.IsOff)
            {
                delayTicks += rowLengthTicks;
            }
            else
            {
                int stretchTicks = TRow.StretchTicksOf(rowLengthTicks, noteLengthTicks - startTicks);
                stretches.Add(row.StretchOver(delayTicks, stretchTicks));
                delayTicks = rowLengthTicks - stretchTicks;
            }

            startTicks += rowLengthTicks;
        }

        return stretches.ToImmutable();
    }

    // The rows that play a chain of stretches on a note of a length, a stretch starting at or after the note's end left out with everything behind it.
    public static ImmutableArray<TRow> RowsOn<TRow, TStretch>(IEnumerable<TStretch> stretches, int noteLengthTicks)
        where TRow : struct, IStretchRow<TRow, TStretch>
        where TStretch : struct, INoteSweep
    {
        int endTicks = 0;
        var startedStretches = new List<TStretch>();
        foreach (var stretch in stretches)
        {
            int startTicks = endTicks + stretch.DelayTicks;
            if (startTicks >= noteLengthTicks)
            {
                break;
            }

            startedStretches.Add(stretch);
            endTicks = startTicks + TRow.StretchTicksOf(stretch.LengthTicks, noteLengthTicks - startTicks);
        }

        return RowsWithoutNote<TRow, TStretch>(startedStretches, doesLastRunToNoteEnd: endTicks == noteLengthTicks);
    }

    // The rows that play a whole chain of stretches on a note of any length, the last running on to the note's end or a row that plays nothing standing behind it.
    public static ImmutableArray<TRow> RowsWithoutNote<TRow, TStretch>(IReadOnlyList<TStretch> stretches, bool doesLastRunToNoteEnd)
        where TRow : struct, IStretchRow<TRow, TStretch>
        where TStretch : struct, INoteSweep
    {
        var rows = new List<TRow>();
        var lengths = new List<int?>();
        foreach (var stretch in stretches)
        {
            var row = TRow.Playing(stretch);
            AddRow(row.OffBeside(), stretch.DelayTicks);
            AddRow(row, stretch.LengthTicks);
        }

        if (rows.Count == 0)
        {
            return [];
        }

        if (doesLastRunToNoteEnd || rows[^1].IsOff)
        {
            lengths[^1] = null;
        }
        else
        {
            rows.Add(rows[^1].OffBeside());
            lengths.Add(null);
        }

        return AutoRows.WithLengths(rows, lengths);

        // Adds a row lasting some ticks, one that plays nothing lengthening the one in front of it where that plays nothing either.
        void AddRow(TRow row, int lengthTicks)
        {
            if (lengthTicks == 0)
            {
                return;
            }

            if (row.IsOff && rows.Count > 0 && rows[^1].IsOff)
            {
                lengths[^1] += lengthTicks;
                return;
            }

            rows.Add(row);
            lengths.Add(lengthTicks);
        }
    }
}
