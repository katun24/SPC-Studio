using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// The pitch bend's rows - the note panel's or the instrument panel's: one row per stretch, each its Length and the semitones it slides the pitch by, none holding it.
public sealed class PitchBendRows : ClearableRows<BendRow, IBendHost>
{
    private const int OffsetField = 1;
    private const int FreshOffsetSemitones = 1;
    private const string OffsetLabel = "Offset";

    // Gives the section's buttons the pitch bend's tooltips.
    public PitchBendRows()
    {
        SectionTooltips = new RowSectionTooltips(Tooltips.AddPitchBendRow, Tooltips.ClearPitchBends);
    }

    protected override IReadOnlyList<string> FieldLabels { get; } = [FieldRows.LengthLabel, OffsetLabel];

    protected override BendRow FirstRow { get; } = new(OffsetRows.FirstOffsetTicks, FreshOffsetSemitones);

    // One subject's rows with one more, sliding up a semitone, or down one where there is no room above, or null where neither stays on the roll.
    protected override ImmutableArray<RowSpan<BendRow>>? WithRowAdded(IBendHost subject, ImmutableArray<RowSpan<BendRow>> chain, int? shortestSplitTicks)
    {
        if (base.WithRowAdded(subject, chain, shortestSplitTicks) is not { } withRowAdded)
        {
            return null;
        }

        return WithFreshOffsetAt(subject, withRowAdded, withRowAdded.Length - 1);
    }

    // The row '+' puts behind another: one sliding by a fresh row's semitone.
    protected override BendRow RowBehind(BendRow row)
    {
        return FirstRow;
    }

    // The most ticks a row may run, which where it slides is as long as a slide can last.
    protected override int MaxLengthTicksOf(BendRow row)
    {
        return BendChains.MaxLengthTicksOf(row);
    }

    // What the Offset field shows.
    protected override int RowFieldValue(BendRow row, int field)
    {
        return row.OffsetSemitones;
    }

    // What the Offset field of a row can hold on one subject.
    protected override ValueRange RowFieldRange(IBendHost subject, ImmutableArray<RowSpan<BendRow>> chain, int index, int field)
    {
        return subject.OffsetRange(RowsOf(chain), index);
    }

    // A row with its offset set.
    protected override BendRow WithRowFieldEdited(BendRow row, int field, int value)
    {
        return row with { OffsetSemitones = value };
    }

    // The offset a right-click puts a row back at, which is a fresh row's.
    protected override int ValueFieldBaseValue(IBendHost subject, ImmutableArray<RowSpan<BendRow>> chain, int index, int field)
    {
        return FreshOffsetAt(subject, chain, index);
    }

    // Whether a field cannot be edited: the auto row's Length, and the Offset of a row longer than a slide can last.
    protected override bool IsFieldLocked(ImmutableArray<RowSpan<BendRow>> chain, int index, int field)
    {
        return base.IsFieldLocked(chain, index, field) || (field == OffsetField && chain[index].LengthTicks > PitchBend.MaxLengthTicks);
    }

    // Whether a field is the offset, which takes a sign.
    protected override bool IsSignedField(int field)
    {
        return field == OffsetField;
    }

    // The rows with the one at an index sliding as a fresh row in its place does, or null where that would leave the roll.
    private ImmutableArray<RowSpan<BendRow>>? WithFreshOffsetAt(IBendHost subject, ImmutableArray<RowSpan<BendRow>> chain, int index)
    {
        int offsetSemitones = FreshOffsetAt(subject, chain, index);
        return RowFieldRange(subject, chain, index, OffsetField).Contains(offsetSemitones) ? WithFieldEdited(chain, index, OffsetField, offsetSemitones) : null;
    }

    // A fresh row's offset in the place of the row at an index: a semitone up, or a semitone down where there is no room above.
    private int FreshOffsetAt(IBendHost subject, ImmutableArray<RowSpan<BendRow>> chain, int index)
    {
        return RowFieldRange(subject, chain, index, OffsetField).Max >= FreshOffsetSemitones ? FreshOffsetSemitones : -FreshOffsetSemitones;
    }
}
