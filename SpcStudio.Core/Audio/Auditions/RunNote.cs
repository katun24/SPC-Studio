namespace SpcStudio.Audio;

// One note of the note panel's run: what it keys on with, how many ticks after the run's first note it starts, whether the note before it in the run binds into it, and how many ticks after its own
// start its tail takes over where it is one the run ends on.
public sealed record RunNote(AuditionNote Note, int OffsetTicks, bool IsBoundFromPrevious, int? TailTick = null)
{
    // The lanes the note walks, which a note of a run has to have.
    public AuditionLanes Lanes
    {
        get
        {
            return Note.Lanes ?? throw new InvalidOperationException("A note of a run needs lanes to walk.");
        }
    }
}
