namespace SpcStudio.Model;

// One row of a note's vibrato: the tick it takes over at, the rate and the extent $DE puts there, how long $EA takes to widen it from nothing, and whether it is off, its values then kept but unheard.
public readonly record struct VibratoRow(int OffsetTicks, int Rate, int Extent, int FadeTicks = SnesVibrato.MinFadeTicks) : IStretchRow<VibratoRow, NoteVibrato>
{
    public bool IsOff { get; init; }

    // Whether the row widens into its extent, which one that is off never does.
    public bool IsFading
    {
        get
        {
            return !IsOff && FadeTicks != SnesVibrato.MinFadeTicks;
        }
    }

    // The value one of the three holds.
    public int this[VibratoSetting setting]
    {
        get
        {
            return setting switch
            {
                VibratoSetting.Rate => Rate,
                VibratoSetting.Extent => Extent,
                _ => FadeTicks,
            };
        }
    }

    // The row that plays a stretch, not yet standing anywhere.
    public static VibratoRow Playing(NoteVibrato stretch)
    {
        return new(OffsetRows.FirstOffsetTicks, stretch.Rate, stretch.Extent, stretch.FadeTicks);
    }

    // The stretch this row plays, waiting some ticks and lasting others.
    public NoteVibrato StretchOver(int delayTicks, int lengthTicks)
    {
        return new(delayTicks, lengthTicks, Rate, Extent, FadeTicks);
    }

    // The row standing beside this one where nothing sweeps, off and showing the same rate and extent with no fade.
    public VibratoRow OffBeside()
    {
        return this with { IsOff = true, FadeTicks = SnesVibrato.MinFadeTicks };
    }

    // The same row taking over at another tick.
    public VibratoRow WithOffsetTicks(int offsetTicks)
    {
        return this with { OffsetTicks = offsetTicks };
    }
}
