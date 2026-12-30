using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// The rows of a list that follow one another with no gap - the envelope's, the amplify's, the channel volume's, the pan's, the pitch bend's, the vibrato's and the tremolo's: each row's Length first,
// one of them the auto row, which takes whatever the others leave of a note. Editing a Length changes that row alone; a right-click on one makes its row the auto row; '+' splits a note's last row in
// half, or adds a row behind an instrument's last; and the auto row taken off makes the row before it the auto row, or the first row's the row after it. A tail row, which only the
// envelope's can end on, stands behind all of them and has no part in any of that: it takes over at the note's key-off and shows no length.
public abstract class SpanRows<TRow, THost> : EntryRows<RowSpan<TRow>, THost> where TRow : struct, IOffsetRow<TRow> where THost : IListHost<TRow>
{
    protected const int SpanLengthField = 0;
    private const int EndedAutoRowTicks = SnesTiming.TicksPerQuarterNote;
    private const string AutoLengthText = "auto";
    private const int LoneRowCount = 1;

    // One subject's rows as spans.
    protected override ImmutableArray<RowSpan<TRow>> ChainOf(THost subject)
    {
        return SpansOf(subject.Chain);
    }

    // Rows as spans: each row's own length, or none for the auto row.
    protected static ImmutableArray<RowSpan<TRow>> SpansOf(ImmutableArray<TRow> rows)
    {
        return [.. rows.Zip(AutoRows.LengthsOf(rows), (row, lengthTicks) => new RowSpan<TRow>(lengthTicks, row))];
    }

    // Writes spans onto one subject as rows, answering whether it wrote them.
    protected override bool WriteChain(THost subject, ImmutableArray<RowSpan<TRow>> chain)
    {
        return subject.Write(RowsOf(chain));
    }

    // Spans as a subject with a length of its own holds them, which is every one of them whether or not it is long enough for them.
    protected override ImmutableArray<RowSpan<TRow>> FittedTo(THost subject, ImmutableArray<RowSpan<TRow>> chain)
    {
        return WithTailSpan(SpansOf(RowsOf(chain)), TailSpanOf(chain));
    }

    // Whether a subject's own spans are the same as others: their tail rows the same, and the rest span for span or, where the last of the others is the auto row, the ones of them its
    // length reaches.
    protected override bool PlaysSame(THost subject, ImmutableArray<RowSpan<TRow>> first, ImmutableArray<RowSpan<TRow>> second)
    {
        if (base.PlaysSame(subject, first, second))
        {
            return true;
        }

        if (TailSpanOf(first) != TailSpanOf(second))
        {
            return false;
        }

        var firstNormalSpans = NormalSpansOf(first);
        var secondNormalSpans = NormalSpansOf(second);
        return firstNormalSpans.SequenceEqual(secondNormalSpans)
            || (subject.HasOwnLength && secondNormalSpans is [.., { LengthTicks: null }] && firstNormalSpans.SequenceEqual(SpansOf(AutoRows.PlayedOn(RowsOf(second), subject.CapacityTicks))));
    }

    // One subject's spans with a row added in front of its tail row, or null where there is no room for one.
    protected override ImmutableArray<RowSpan<TRow>>? WithRowAdded(THost subject, ImmutableArray<RowSpan<TRow>> chain, int? shortestSplitTicks)
    {
        return WithNormalRowAdded(subject, NormalSpansOf(chain), shortestSplitTicks) is { } withRowAdded ? WithTailSpan(withRowAdded, TailSpanOf(chain)) : null;
    }

    // The spans in front of the tail row.
    protected static ImmutableArray<RowSpan<TRow>> NormalSpansOf(ImmutableArray<RowSpan<TRow>> chain)
    {
        return [.. chain.Where(span => !span.IsTail)];
    }

    // The tail row of the spans, or null where they have none.
    protected static RowSpan<TRow>? TailSpanOf(ImmutableArray<RowSpan<TRow>> chain)
    {
        return chain is [.., { IsTail: true } tailSpan] ? tailSpan : null;
    }

    // One subject's spans with the last split where it has a length of its own, at half the shortest row split with it, or with a row added behind the last where it has none, or null
    // where neither fits or there is no row to split.
    protected virtual ImmutableArray<RowSpan<TRow>>? WithNormalRowAdded(THost subject, ImmutableArray<RowSpan<TRow>> chain, int? shortestSplitTicks)
    {
        if (chain.IsEmpty)
        {
            return null;
        }

        if (!subject.HasOwnLength)
        {
            return WithRowBehindLast(chain);
        }

        if (SplitRowTicks(subject, chain) is not int lastLengthTicks || FirstHalfTicks(lastLengthTicks, shortestSplitTicks) is not int firstHalfTicks)
        {
            return null;
        }

        var lastSpan = chain[^1];
        var (firstHalf, secondHalf) = SplitRow(lastSpan.Row, lastLengthTicks, firstHalfTicks);

        // The first half's length, no longer than its row may be and no shorter than what the most the second half's row may be leaves it.
        int firstLengthTicks = Math.Min(Math.Max(firstHalfTicks, lastSpan.LengthTicks - MaxLengthTicksOf(secondHalf) ?? firstHalfTicks), MaxLengthTicksOf(firstHalf));
        if (IsAuto(lastSpan) && firstLengthTicks > RoomTicks(chain))
        {
            return null;
        }

        return [.. chain.RemoveAt(chain.Length - 1), new RowSpan<TRow>(firstLengthTicks, firstHalf), new RowSpan<TRow>(lastSpan.LengthTicks - firstLengthTicks, secondHalf)];
    }

    // The ticks the last row in front of the tail row runs, which is the row '+' splits, or null where there is none or it has no length to split.
    protected override int? SplitRowTicks(THost subject, ImmutableArray<RowSpan<TRow>> chain)
    {
        var normalSpans = NormalSpansOf(chain);
        if (normalSpans.IsEmpty || !subject.HasOwnLength)
        {
            return null;
        }

        return normalSpans[^1].LengthTicks ?? AutoRows.AutoTicksOn(RowsOf(chain), subject.CapacityTicks);
    }

    // The two rows a row running a number of ticks becomes when '+' splits it a number of ticks in: itself and the row '+' puts behind it, unless a kind of row says otherwise.
    protected virtual (TRow FirstHalf, TRow SecondHalf) SplitRow(TRow row, int lengthTicks, int firstHalfTicks)
    {
        return (row, RowBehind(row));
    }

    // The two rows the auto row becomes when '+' gives it a length: itself and the row '+' puts behind it, unless a kind of row says otherwise.
    protected virtual (TRow Ending, TRow Auto) SplitAutoRow(TRow row)
    {
        return (row, RowBehind(row));
    }

    // The row '+' puts behind another: a copy of it, unless a kind of row says otherwise.
    protected virtual TRow RowBehind(TRow row)
    {
        return row;
    }

    // The most ticks a row that is not the auto row may run: as many as all of them together, unless a kind of row says otherwise.
    protected virtual int MaxLengthTicksOf(TRow row)
    {
        return AutoRows.MaxTotalTicks;
    }

    // A row's length, which the auto row has none of, or a field standing after it.
    protected override int FieldValue(RowSpan<TRow> entry, int field)
    {
        return field == SpanLengthField ? entry.LengthTicks.GetValueOrDefault() : RowFieldValue(entry.Row, field);
    }

    // What a field standing after the Length shows; there is none unless a kind of row has one.
    protected virtual int RowFieldValue(TRow row, int field)
    {
        return 0;
    }

    // A row's length, or the word the auto row has in its place.
    protected override string FieldText(RowSpan<TRow> entry, int field)
    {
        return field == SpanLengthField && IsAuto(entry) ? AutoLengthText : base.FieldText(entry, field);
    }

    // What a row's length can be, which is as much as the row may run and the other rows' lengths leave of the most they can add up to, and never less than it is, or what a field
    // standing after it can hold.
    protected override ValueRange FieldRange(THost subject, ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        if (field != SpanLengthField)
        {
            return RowFieldRange(subject, chain, index, field);
        }

        int lengthTicks = FieldValue(chain[index], field);
        return new(AutoRows.MinLengthTicks, Math.Max(lengthTicks, Math.Min(MaxLengthTicksOf(chain[index].Row), RoomTicks(chain) + lengthTicks)));
    }

    // What a field standing after the Length can hold; there is none unless a kind of row has one.
    protected virtual ValueRange RowFieldRange(THost subject, ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        return new(0, 0);
    }

    // The spans with one row's length set, unchanged for the auto row, or with a field standing after it set.
    protected override ImmutableArray<RowSpan<TRow>> WithFieldEdited(ImmutableArray<RowSpan<TRow>> chain, int index, int field, int value)
    {
        if (field != SpanLengthField)
        {
            return chain.SetItem(index, chain[index] with { Row = WithRowFieldEdited(chain[index].Row, field, value) });
        }

        return IsAuto(chain[index]) ? chain : chain.SetItem(index, chain[index] with { LengthTicks = value });
    }

    // A row with a field standing after the Length set; there is none unless a kind of row has one.
    protected virtual TRow WithRowFieldEdited(TRow row, int field, int value)
    {
        return row;
    }

    // The spans a right-click on a Length leaves on each subject: its row the auto row, and the one that was given the length it ran there, or a fixed one where the subject has no length.
    protected override Func<THost, ImmutableArray<RowSpan<TRow>>>? WithFieldReset(IReadOnlyList<THost> members, ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        if (field != SpanLengthField)
        {
            return null;
        }

        return subject => WithAutoRowAt(subject, chain, index);
    }

    // The value a right-click puts a field standing after the Length back at; there is none unless a kind of row has one.
    protected override int ValueFieldBaseValue(THost subject, ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        return 0;
    }

    // A row's length is a tick count.
    protected override bool IsTickCountField(int field)
    {
        return field == SpanLengthField;
    }

    // The auto row's length cannot be edited.
    protected override bool IsFieldLocked(ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        return field == SpanLengthField && IsAuto(chain[index]);
    }

    // A row can be taken off wherever another stands to be the auto row, and a tail row always.
    protected override bool CanRemoveRow(ImmutableArray<RowSpan<TRow>> chain, int index)
    {
        return chain[index].IsTail || !IsRowAlone(NormalSpansOf(chain).Length);
    }

    // The spans with one row taken off, the auto row taken off making the row before it the auto row - or for the first row, the row after it where there is one.
    protected override ImmutableArray<RowSpan<TRow>> WithRowRemoved(ImmutableArray<RowSpan<TRow>> chain, int index)
    {
        if (!IsAuto(chain[index]) || IsRowAlone(NormalSpansOf(chain).Length))
        {
            return chain.RemoveAt(index);
        }

        int heirIndex = index == OffsetRows.FirstRowIndex ? index + 1 : index - 1;
        return chain.SetItem(heirIndex, chain[heirIndex] with { LengthTicks = null }).RemoveAt(index);
    }

    // What the revert button leaves of the spans: the first row alone, which is then the auto row, or none where there is only a tail row.
    protected override ImmutableArray<RowSpan<TRow>> RevertedChain(ImmutableArray<RowSpan<TRow>> chain)
    {
        return [.. NormalSpansOf(chain).Take(LoneRowCount).Select(span => span with { LengthTicks = null })];
    }

    // No count where there is one row, which is not shown as a list.
    protected override int? BannerRowCount(int rowCount)
    {
        return IsRowAlone(rowCount) ? null : rowCount;
    }

    // Whether there is one row alone, which nothing can take over from.
    protected static bool IsRowAlone(int rowCount)
    {
        return rowCount == LoneRowCount;
    }

    // The spans in front of the tail row as rows, each standing where its own and the others' lengths put it.
    protected static ImmutableArray<TRow> RowsOf(ImmutableArray<RowSpan<TRow>> chain)
    {
        var normalSpans = NormalSpansOf(chain);
        return AutoRows.WithLengths([.. normalSpans.Select(span => span.Row)], [.. normalSpans.Select(span => span.LengthTicks)]);
    }

    // Spans with a tail row behind them, where there is one.
    protected static ImmutableArray<RowSpan<TRow>> WithTailSpan(ImmutableArray<RowSpan<TRow>> normalSpans, RowSpan<TRow>? tailSpan)
    {
        return tailSpan is { } tail ? normalSpans.Add(tail) : normalSpans;
    }

    // An instrument's spans with a row behind the last, as long as it where its row may be, or, where the last is the auto row, that row given a length and a new auto row; null where the lengths
    // would add up to too much.
    private ImmutableArray<RowSpan<TRow>>? WithRowBehindLast(ImmutableArray<RowSpan<TRow>> chain)
    {
        var lastSpan = chain[^1];
        if ((lastSpan.LengthTicks ?? EndedAutoRowTicks) > RoomTicks(chain))
        {
            return null;
        }

        if (lastSpan.LengthTicks is int lastLengthTicks)
        {
            var addedRow = RowBehind(lastSpan.Row);
            return chain.Add(new RowSpan<TRow>(Math.Min(lastLengthTicks, MaxLengthTicksOf(addedRow)), addedRow));
        }

        var (ending, auto) = SplitAutoRow(lastSpan.Row);
        return [.. chain.RemoveAt(chain.Length - 1), new RowSpan<TRow>(EndedAutoRowTicks, ending), new RowSpan<TRow>(null, auto)];
    }

    // The spans with another row the auto row, held to the room there is: the one that was given the length it runs on the subject, a tick where it is silent there and no more than its row
    // may run, or a fixed length where the subject has none.
    private ImmutableArray<RowSpan<TRow>> WithAutoRowAt(THost subject, ImmutableArray<RowSpan<TRow>> chain, int index)
    {
        var rows = RowsOf(chain);
        int oldAutoIndex = AutoRows.AutoIndexOf(rows);
        if (oldAutoIndex == index)
        {
            return chain;
        }

        int oldAutoTicks = subject.HasOwnLength ? Math.Max(AutoRows.MinLengthTicks, AutoRows.AutoTicksOn(rows, subject.CapacityTicks)) : EndedAutoRowTicks;
        var withNewAuto = chain.SetItem(index, chain[index] with { LengthTicks = null });
        int mostTicks = Math.Min(MaxLengthTicksOf(rows[oldAutoIndex]), Math.Max(AutoRows.MinLengthTicks, RoomTicks(chain) + chain[index].LengthTicks.GetValueOrDefault()));
        return withNewAuto.SetItem(oldAutoIndex, chain[oldAutoIndex] with { LengthTicks = Math.Min(oldAutoTicks, mostTicks) });
    }

    // The ticks the rows' lengths can still grow by together.
    private static int RoomTicks(ImmutableArray<RowSpan<TRow>> chain)
    {
        return AutoRows.MaxTotalTicks - AutoRows.FixedTicksOf(RowsOf(chain));
    }

    // Whether a row is the auto row.
    private static bool IsAuto(RowSpan<TRow> span)
    {
        return !span.IsTail && span.LengthTicks is null;
    }
}
