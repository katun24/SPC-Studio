namespace SpcStudio.Model;

// One stretch of a note played under p: where it starts, counted from where the one in front ended, how long it lasts, the rate and the extent $DE puts
// there, and how long $EA takes to widen it from nothing.
public readonly record struct NoteVibrato(int DelayTicks, int LengthTicks, int Rate, int Extent, int FadeTicks = SnesVibrato.MinFadeTicks)
    : ISweepStretch<VibratoState>
{
    // The whole state this puts in the driver's three bytes while it runs.
    public VibratoState State
    {
        get
        {
            return new(SnesSweep.DefaultDelay, Rate, Extent, FadeTicks);
        }
    }
}
