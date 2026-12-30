namespace SpcStudio.Import;

// A note that keyed on with a block writing only the envelope armed instead of its key-off: the length it was written with and the q of its last byte, and the events the block held.
public sealed record MmlKeyOffBlockNote(int Tick, int LengthTicks, int Quantization, IReadOnlyList<MmlEvent> BlockEvents, int Line) : MmlEvent(Tick, Line);
