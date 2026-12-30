namespace SpcStudio.Model;

// One row of a note's pitch bend: the tick it takes over at, and the semitones it slides the note by, none holding the pitch where it is.
public readonly record struct BendRow(int OffsetTicks, int OffsetSemitones) : IStretchRow<BendRow, PitchBend>
{
    // Whether the row holds the pitch rather than sliding it.
    public bool IsOff
    {
        get
        {
            return OffsetSemitones == 0;
        }
    }

    // How long the ramp of a row lasts: the whole row, past the note's end too, up to the longest a ramp can last, the pitch being held over the rest.
    public static int StretchTicksOf(int rowLengthTicks, int noteTicksLeft)
    {
        return Math.Min(rowLengthTicks, PitchBend.MaxLengthTicks);
    }

    // The row that plays a bend's ramp, not yet standing anywhere.
    public static BendRow Playing(PitchBend bend)
    {
        return new(OffsetRows.FirstOffsetTicks, bend.OffsetSemitones);
    }

    // The row that holds the pitch beside this one.
    public BendRow OffBeside()
    {
        return this with { OffsetSemitones = 0 };
    }

    // The bend this row plays, waiting some ticks and lasting others.
    public PitchBend StretchOver(int delayTicks, int lengthTicks)
    {
        return new(delayTicks, lengthTicks, OffsetSemitones);
    }

    // The same row taking over at another tick.
    public BendRow WithOffsetTicks(int offsetTicks)
    {
        return this with { OffsetTicks = offsetTicks };
    }
}
