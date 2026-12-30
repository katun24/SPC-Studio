namespace SpcStudio.Model;

// The rules every vibrato, tremolo and pitch bend a note plays shares for where it sits.
public static class NoteSweep
{
    // Ticks from where a sweep's delay starts counting to where the next one begins counting.
    public static int SpanTicks<T>(T sweep) where T : struct, INoteSweep
    {
        return sweep.DelayTicks + sweep.LengthTicks;
    }
}
