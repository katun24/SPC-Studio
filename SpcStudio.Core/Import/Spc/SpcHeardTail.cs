namespace SpcStudio.Import;

// Where the tail of a note a transcription wrote was heard to start: the ticks after the note's start, the grid's step there, and the ticks up to the channel's next note.
public readonly record struct SpcHeardTail(int Channel, int StartTick, double HeardTicks, int StepTicks, int LimitTicks);
