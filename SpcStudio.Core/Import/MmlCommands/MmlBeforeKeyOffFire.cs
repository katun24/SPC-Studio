namespace SpcStudio.Import;

// The tick a remote code type 2 or 5 ran its block at inside a note, counted by the driver from the note's key-off, and the events the block held.
public sealed record MmlBeforeKeyOffFire(int Tick, IReadOnlyList<MmlEvent> BlockEvents, int Line) : MmlEvent(Tick, Line);
