using System.Collections.Immutable;

namespace SpcStudio.Model;

// The rules of a section's rows as a note or an instrument holds them, one of which, the auto row, takes whatever the others leave of the note: the rows in front of it count from the note's
// start, the rows behind it count back from the note's end with a tick below 0, and the auto row is the last that does not.
public static class AutoRows
{
    public const int MinLengthTicks = 1;
    public const int MaxTotalTicks = 9999;
    private const int NoAutoRowIndex = -1;

    // How long an instrument's auto row runs where nothing gives it a length and rows stand behind it.
    private const int AutoTicksWithoutNote = 2 * SnesTiming.TicksPerQuarterNote;

    // How long the auto row runs where nothing gives it a length and it is the last row.
    private const int LastAutoTicksWithoutNote = 1;

    // Which row is the auto row, or a row before the first where every row counts back from the end.
    public static int AutoIndexOf<TRow>(ImmutableArray<TRow> rows) where TRow : struct, IOffsetRow<TRow>
    {
        return SortedSearch.CountLeading(rows, IsCountedFromStart) - 1;
    }

    // How many rows are written as the auto row, which is one in every list a note can hold.
    public static int CountAutoRows<TRow>(ImmutableArray<TRow> rows) where TRow : struct, IOffsetRow<TRow>
    {
        return Enumerable.Range(0, rows.Length).Count(rowIndex => IsCountedFromStart(rows[rowIndex]) && (rowIndex + 1 == rows.Length || !IsCountedFromStart(rows[rowIndex + 1])));
    }

    // Each row's own length, or null for the auto row.
    public static ImmutableArray<int?> LengthsOf<TRow>(ImmutableArray<TRow> rows) where TRow : struct, IOffsetRow<TRow>
    {
        int autoIndex = AutoIndexOf(rows);
        return [.. Enumerable.Range(0, rows.Length).Select(rowIndex => rowIndex == autoIndex ? (int?)null : EndOffsetTicksOf(rows, rowIndex) - rows[rowIndex].OffsetTicks)];
    }

    // The rows standing one after another at the given lengths, the one with none being the auto row.
    public static ImmutableArray<TRow> WithLengths<TRow>(IReadOnlyList<TRow> rows, IReadOnlyList<int?> lengths) where TRow : struct, IOffsetRow<TRow>
    {
        var placedRows = ImmutableArray.CreateBuilder<TRow>(rows.Count);
        int offsetTicks = OffsetRows.FirstOffsetTicks;
        for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            placedRows.Add(rows[rowIndex].WithOffsetTicks(offsetTicks));
            offsetTicks = lengths[rowIndex] is int lengthTicks ? offsetTicks + lengthTicks : -lengths.Skip(rowIndex + 1).Sum(laterLengthTicks => laterLengthTicks.GetValueOrDefault());
        }

        return placedRows.MoveToImmutable();
    }

    // The ticks every row but the auto row takes together.
    public static int FixedTicksOf<TRow>(ImmutableArray<TRow> rows) where TRow : struct, IOffsetRow<TRow>
    {
        return rows[AutoIndexOf(rows)].OffsetTicks + TicksBehindAuto(rows);
    }

    // The ticks the auto row runs on a note of a length, none where the other rows leave it nothing.
    public static int AutoTicksOn<TRow>(ImmutableArray<TRow> rows, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        return Math.Max(0, noteLengthTicks - FixedTicksOf(rows));
    }

    // How long a note has to be to play every row of an instrument's, the auto row as long as it runs where nothing gives it a length, and no time where there are no rows.
    public static int TicksWithoutNote<TRow>(ImmutableArray<TRow> rows) where TRow : struct, IOffsetRow<TRow>
    {
        if (rows.IsEmpty)
        {
            return 0;
        }

        return FixedTicksOf(rows) + (TicksBehindAuto(rows) == 0 ? LastAutoTicksWithoutNote : AutoTicksWithoutNote);
    }

    // How long an instrument's rows run in front of a tail row, the auto row as long as it runs where nothing gives it a length and rows stand behind it.
    public static int TicksInFrontOfTail<TRow>(ImmutableArray<TRow> rows) where TRow : struct, IOffsetRow<TRow>
    {
        return FixedTicksOf(rows) + AutoTicksWithoutNote;
    }

    // The tick each row takes over at on a note of a length, counted from the note's start, whether or not the note reaches it.
    public static ImmutableArray<int> StartTicksOn<TRow>(ImmutableArray<TRow> rows, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        int rowsEndTicks = Math.Max(noteLengthTicks, FixedTicksOf(rows));
        return [.. rows.Select(row => IsCountedFromStart(row) ? row.OffsetTicks : rowsEndTicks + row.OffsetTicks)];
    }

    // Which rows a note of a length plays: every one taking over before its end, but for an auto row left no ticks.
    public static IEnumerable<int> IndexesPlayedOn<TRow>(ImmutableArray<TRow> rows, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        int silentIndex = AutoTicksOn(rows, noteLengthTicks) == 0 ? AutoIndexOf(rows) : NoAutoRowIndex;
        var startTicks = StartTicksOn(rows, noteLengthTicks);
        return Enumerable.Range(0, rows.Length).Where(rowIndex => rowIndex != silentIndex && startTicks[rowIndex] < noteLengthTicks);
    }

    // Which rows a note of a length plays and the ticks each of them runs for, the auto row what the others leave it and any other its own length, past the note's end too.
    public static IEnumerable<(int RowIndex, int LengthTicks)> PlayedLengthsOn<TRow>(ImmutableArray<TRow> rows, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        var lengths = LengthsOf(rows);
        int autoTicks = AutoTicksOn(rows, noteLengthTicks);
        return IndexesPlayedOn(rows, noteLengthTicks).Select(rowIndex => (rowIndex, lengths[rowIndex] ?? autoTicks));
    }

    // The rows a note of a length plays, each at the tick from the note's start it takes over at.
    public static ImmutableArray<TRow> PlayedOn<TRow>(ImmutableArray<TRow> rows, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        if (rows.IsDefaultOrEmpty)
        {
            return [];
        }

        if (IsCountedFromStart(rows[^1]) && rows[^1].OffsetTicks < noteLengthTicks)
        {
            return rows;
        }

        var startTicks = StartTicksOn(rows, noteLengthTicks);
        return [.. IndexesPlayedOn(rows, noteLengthTicks).Select(rowIndex => rows[rowIndex].WithOffsetTicks(startTicks[rowIndex]))];
    }

    // The rows a note plays: its own, or the first of its instrument's alone where it holds none, as a note of its length plays them.
    public static ImmutableArray<TRow> PlayedByNote<TRow>(ImmutableArray<TRow> ownRows, ImmutableArray<TRow> instrumentRows, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        return PlayedOn(OffsetRows.OwnOrFirstOf(ownRows, instrumentRows), noteLengthTicks);
    }

    // The rows of a note cut down to a later start or an earlier end, what is heard staying where it was: the rows it played, moved to the new start as given and cut at the new end, the auto
    // row staying the auto row where it is still heard and the last row becoming it otherwise.
    public static ImmutableArray<TRow> CutToSpan<TRow>(ImmutableArray<TRow> rows, int startMoveTicks, int oldLengthTicks, int newLengthTicks, Func<ImmutableArray<TRow>, ImmutableArray<TRow>> moveHead)
        where TRow : struct, IOffsetRow<TRow>
    {
        if (rows.IsDefaultOrEmpty || (startMoveTicks == 0 && newLengthTicks == oldLengthTicks))
        {
            return rows;
        }

        int autoStartTicks = rows[AutoIndexOf(rows)].OffsetTicks - startMoveTicks;
        int autoEndTicks = autoStartTicks + AutoTicksOn(rows, oldLengthTicks);
        var cutRows = PlayedOn(moveHead(PlayedOn(rows, oldLengthTicks)), newLengthTicks);
        bool isAutoHeard = autoEndTicks > Math.Max(autoStartTicks, 0) && autoStartTicks < newLengthTicks;
        int autoIndex = isAutoHeard ? OffsetRows.InForceIndexAt(cutRows, Math.Max(autoStartTicks, 0)) : cutRows.Length - 1;
        return CountedBackBehind(cutRows, autoIndex, newLengthTicks);
    }

    // Rows all counted from the start of a note of a length, with every one taking over at or after a tick into it counted back from its end instead, the one in front of them becoming the auto row.
    public static ImmutableArray<TRow> CountedBackFrom<TRow>(ImmutableArray<TRow> rows, int fromOffsetTicks, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        return CountedBackBehind(rows, OffsetRows.InForceIndexAt(rows, fromOffsetTicks - 1), noteLengthTicks);
    }

    // Rows all counted from the start of a note of a length, with every one behind an index counted back from its end instead.
    private static ImmutableArray<TRow> CountedBackBehind<TRow>(ImmutableArray<TRow> rows, int autoIndex, int noteLengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        return [.. rows.Select((row, rowIndex) => rowIndex > autoIndex ? row.WithOffsetTicks(row.OffsetTicks - noteLengthTicks) : row)];
    }

    // Whether a row counts from the note's start rather than back from its end.
    private static bool IsCountedFromStart<TRow>(TRow row) where TRow : struct, IOffsetRow<TRow>
    {
        return row.OffsetTicks >= OffsetRows.FirstOffsetTicks;
    }

    // The ticks the rows behind the auto row take together.
    private static int TicksBehindAuto<TRow>(ImmutableArray<TRow> rows) where TRow : struct, IOffsetRow<TRow>
    {
        int firstBehindIndex = AutoIndexOf(rows) + 1;
        return firstBehindIndex < rows.Length ? -rows[firstBehindIndex].OffsetTicks : 0;
    }

    // Where a row ends, counted from the same end of the note as its own offset: at the next row, or for the last at the note's end.
    private static int EndOffsetTicksOf<TRow>(ImmutableArray<TRow> rows, int rowIndex) where TRow : struct, IOffsetRow<TRow>
    {
        return rowIndex + 1 < rows.Length ? rows[rowIndex + 1].OffsetTicks : 0;
    }
}
