namespace SpcStudio.Model;

// What the rules of rows played as a chain of stretches need of one row, a pitch bend's, a vibrato's or a tremolo's: whether it is off, and the stretch it plays where it is not.
public interface IStretchRow<TRow, TStretch> : IOffsetRow<TRow> where TRow : struct, IStretchRow<TRow, TStretch>
{
    public bool IsOff { get; }

    // How long the stretch of a row lasts, given the ticks the note has left where the row takes over: the whole row, cut at the note's end, unless a kind of row says otherwise.
    public static virtual int StretchTicksOf(int rowLengthTicks, int noteTicksLeft)
    {
        return Math.Min(rowLengthTicks, noteTicksLeft);
    }

    // The row that plays a stretch, not yet standing anywhere.
    public static abstract TRow Playing(TStretch stretch);

    // The row that stands beside this one where the note plays nothing of the kind.
    public TRow OffBeside();

    // The stretch this row plays, waiting some ticks and lasting others.
    public TStretch StretchOver(int delayTicks, int lengthTicks);
}
