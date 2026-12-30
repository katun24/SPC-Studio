namespace SpcStudio.Model;

// One stretch of a note played under $E5: where it starts, counted from where the one in front ended, how long it lasts, and the rate and the amount the command puts there.
public readonly record struct NoteTremolo(int DelayTicks, int LengthTicks, int Rate, int Amount) : ISweepStretch<TremoloState>
{
    // The whole state this puts in the driver's three bytes while it runs.
    public TremoloState State
    {
        get
        {
            return new(SnesSweep.DefaultDelay, Rate, Amount);
        }
    }
}
