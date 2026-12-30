using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// A sweep's rows - the vibrato's or the tremolo's, the note panel's or the instrument panel's: one row per stretch, each a check box that turns it on or off, its Length and the sweep's own values,
// which a row that is off keeps and shows disabled.
public sealed class SweepRows<TRow> : ClearableRows<TRow, IListHost<TRow>> where TRow : struct, IOffsetRow<TRow>
{
    // The fields standing after the Length, in the order they stand.
    public required IReadOnlyList<SweepField<TRow>> Fields { get; init; }

    public required TRow FreshRow { get; init; }

    // The row '+' puts behind another, on whether that one is or not.
    public required Func<TRow, TRow> FreshRowBehind { get; init; }

    public required Func<TRow, bool> IsOff { get; init; }

    // Rows with the one at an index turned off or on.
    public required Func<ImmutableArray<TRow>, int, bool, ImmutableArray<TRow>> WithRowOff { get; init; }

    // The fields' labels, in the order they stand.
    protected override IReadOnlyList<string> FieldLabels
    {
        get
        {
            return [FieldRows.LengthLabel, .. Fields.Select(field => field.Label)];
        }
    }

    // The check box in front of every row, ticked where the row is on.
    protected override RowChoice? LeadingChoice
    {
        get
        {
            return new RowChoice(new FieldColumn(FieldRows.NoLabel, FieldRows.CheckBoxWidth), BuildOnBox, (control, span) => ((CheckBox)control).IsChecked = !IsOff(span.Row));
        }
    }

    // The row '+' puts in an empty section.
    protected override TRow FirstRow
    {
        get
        {
            return FreshRow;
        }
    }

    // The row '+' puts behind another.
    protected override TRow RowBehind(TRow row)
    {
        return FreshRowBehind(row);
    }

    // What one of a row's own fields shows.
    protected override int RowFieldValue(TRow row, int field)
    {
        return FieldAt(field).ValueOf(row);
    }

    // What one of a row's own fields can hold, given the rows it is in.
    protected override ValueRange RowFieldRange(IListHost<TRow> subject, ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        return FieldAt(field).RangeIn(RowsInOrder(chain), index);
    }

    // A row with one of its own fields set.
    protected override TRow WithRowFieldEdited(TRow row, int field, int value)
    {
        return FieldAt(field).WithValue(row, value);
    }

    // The value a right-click puts one of a row's own fields back at, which is what a fresh row in its place would hold.
    protected override int ValueFieldBaseValue(IListHost<TRow> subject, ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        return RowFieldValue(index == OffsetRows.FirstRowIndex ? FreshRow : FreshRowBehind(chain[index - 1].Row), field);
    }

    // Whether a field cannot be edited: the auto row's Length, and a row's own fields while it is off or the other rows leave them nothing to hold.
    protected override bool IsFieldLocked(ImmutableArray<RowSpan<TRow>> chain, int index, int field)
    {
        if (field == SpanLengthField)
        {
            return base.IsFieldLocked(chain, index, field);
        }

        return IsOff(chain[index].Row) || FieldAt(field).IsLocked?.Invoke(RowsInOrder(chain), index) == true;
    }

    // The rows of a chain as they stand, for what one row's values leave the others, which no row's place on the note decides.
    private static ImmutableArray<TRow> RowsInOrder(ImmutableArray<RowSpan<TRow>> chain)
    {
        return [.. chain.Select(span => span.Row)];
    }

    // The one of a row's own fields standing at a place in the row, the Length standing in front of them.
    private SweepField<TRow> FieldAt(int field)
    {
        return Fields[field - (SpanLengthField + 1)];
    }

    // One row's check box, out of the tab order as the panels' other check boxes are.
    private CheckBox BuildOnBox()
    {
        var box = FieldRows.BuildCheckBox();
        box.Focusable = false;
        box.IsCheckedChanged += OnOnBoxChanged;
        FieldResets.ResetsTo(box, () => true);
        return box;
    }

    // Turns one row on or off as its check box is ticked or cleared.
    private void OnOnBoxChanged(object? sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender!;
        CommitChoice(box, (chain, index) => [.. chain.Zip(WithRowOff(RowsInOrder(chain), index, box.IsChecked != true), (span, row) => span with { Row = row })]);
    }
}
