namespace SpcStudio.Model;

// One row of a note's tremolo: the tick it takes over at, the rate and the amount $E5 puts there, and whether it is off, its values then kept but unheard.
public readonly record struct TremoloRow(int OffsetTicks, int Rate, int Amount) : IStretchRow<TremoloRow, NoteTremolo>
{
    public bool IsOff { get; init; }

    // The value one of the two holds.
    public int this[TremoloSetting setting]
    {
        get
        {
            return setting == TremoloSetting.Rate ? Rate : Amount;
        }
    }

    // The row that plays a stretch, not yet standing anywhere.
    public static TremoloRow Playing(NoteTremolo stretch)
    {
        return new(OffsetRows.FirstOffsetTicks, stretch.Rate, stretch.Amount);
    }

    // The stretch this row plays, waiting some ticks and lasting others.
    public NoteTremolo StretchOver(int delayTicks, int lengthTicks)
    {
        return new(delayTicks, lengthTicks, Rate, Amount);
    }

    // The row standing beside this one where nothing sweeps, off and showing the same rate and amount.
    public TremoloRow OffBeside()
    {
        return this with { IsOff = true };
    }

    // The same row taking over at another tick.
    public TremoloRow WithOffsetTicks(int offsetTicks)
    {
        return this with { OffsetTicks = offsetTicks };
    }
}
