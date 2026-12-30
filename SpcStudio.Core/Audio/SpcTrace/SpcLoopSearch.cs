namespace SpcStudio.Audio;

// Where a song read off an .spc ends and where it goes back to.
public static class SpcLoopSearch
{
    internal const long MinLoopFrames = 2 * (long)DspPoint.SampleRate;
    internal const int MinLoopEvents = 64;

    // The frame the song ends at, the one it goes back to and whether its notes come back on other voices: a loop whose key-ons repeat exactly where there is one, one whose notes nearly all come back
    // on any voice otherwise, or the capture's own end and no loop.
    public static (long Length, long? Loop, bool IsOnOtherVoices) FindLoop(IReadOnlyList<long> events, IReadOnlyList<ulong> signatures, IReadOnlyList<SpcTraceBlock> blocks, long captured)
    {
        if (ExactLoop(events, signatures) is { } exact)
        {
            return (exact.Length, exact.Loop, false);
        }

        if (SpcTolerantLoopSearch.FindLoop(blocks, captured) is { } tolerant)
        {
            return tolerant;
        }

        return (captured, null, false);
    }

    // The longest tail of key-ons that only repeats, as the frames it ends and starts at, or null where none does.
    private static (long Length, long Loop)? ExactLoop(IReadOnlyList<long> events, IReadOnlyList<ulong> signatures)
    {
        int count = events.Count;
        int bestAt = count;
        int bestPeriod = 0;
        for (int period = 1; period <= count / 2; period++)
        {
            int at = count - period;
            while (at > 0 && signatures[at - 1] == signatures[at - 1 + period])
            {
                at--;
            }

            int tail = count - at;
            if (tail < 2 * period || tail < MinLoopEvents || events[at + period] - events[at] < MinLoopFrames || at >= bestAt)
            {
                continue;
            }

            bestAt = at;
            bestPeriod = period;
        }

        if (bestPeriod == 0)
        {
            return null;
        }

        return (events[bestAt + bestPeriod], events[bestAt]);
    }
}
