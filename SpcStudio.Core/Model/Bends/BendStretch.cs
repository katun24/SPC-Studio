namespace SpcStudio.Model;

// One straight stretch of the pitch path a note's bend rows play, from one node to the next: which row plays it, its ticks, the semitones it slides by, none where it holds the pitch, and the ticks
// of a row holding the pitch that the note's end leaves unheard.
public readonly record struct BendStretch(int RowIndex, int LengthTicks, int OffsetSemitones, int UnheardTicks = 0)
{
    // Whether the stretch holds the pitch rather than sliding it.
    public bool IsLevel
    {
        get
        {
            return OffsetSemitones == 0;
        }
    }
}
