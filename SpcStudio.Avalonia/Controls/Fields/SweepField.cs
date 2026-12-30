using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// One of a sweep's own values on a row: its label, how its value is read and written, and the range it may hold on the row at an index of the rows it is in.
public sealed record SweepField<TRow>(string Label, Func<TRow, int> ValueOf, Func<TRow, int, TRow> WithValue, Func<ImmutableArray<TRow>, int, ValueRange> RangeIn)
{
    // Whether the other rows leave the field of the row at an index nothing to hold, which disables it; null for a field that they never do.
    public Func<ImmutableArray<TRow>, int, bool>? IsLocked { get; init; }
}
