using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// What a list of pitch bend rows is editing on one subject - a note's rows or an instrument's: the rows, how far their offsets may carry it, and where a write goes.
public interface IBendHost : IListHost<BendRow>
{
    // The offsets the row at an index of some rows can hold.
    ValueRange OffsetRange(ImmutableArray<BendRow> rows, int index);
}
