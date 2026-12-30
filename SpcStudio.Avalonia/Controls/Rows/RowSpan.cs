using SpcStudio.Model;

namespace SpcStudio.Controls;

// One row of rows that follow one another with no gap, as its section shows it: how long it runs, or null where it takes whatever the other rows leave of a note or is a tail row,
// the row itself, and whether it is the tail row, which takes over at the note's key-off.
public readonly record struct RowSpan<TRow>(int? LengthTicks, TRow Row, bool IsTail = false) where TRow : struct, IOffsetRow<TRow>;
