using SpcStudio.Model;

namespace SpcStudio.Controls;

// What an envelope graph turns its rows' ticks into seconds through: the tempo map, the tick the key-on falls on in it, the length of the note the rows are drawn on and how many ticks after its start
// the tail row takes over.
public readonly record struct RowGraphTiming(TempoMap Tempos, int KeyOnTick, int NoteLengthTicks, int TailTick);
