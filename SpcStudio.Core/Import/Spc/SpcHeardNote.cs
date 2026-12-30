namespace SpcStudio.Import;

// What was heard of the end of a note a transcription wrote: how long the note is written where it is keyed on under the longest gate for as long as it sounded, and how many ticks after its start
// an envelope change set in that made it silent by itself, or null where none did.
public readonly record struct SpcHeardNote(int Channel, int StartTick, int LengthAtMaxGateTicks, int? SilencingOffsetTicks);
