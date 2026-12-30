namespace SpcStudio.Audio;

// The loop of a song whose driver picks its voices as it plays: a length of time after which nearly every note comes back with its sample and its pitch at
// nearly the same moment, on any voice.
public static class SpcTolerantLoopSearch
{
    private const long MatchFrames = 20 * (long)DspPoint.SampleRate / 1000;
    private const long RoughMatchFrames = 2 * MatchFrames;
    private const double MinMatchedShare = 0.99;
    private const double MinRoughMatchedShare = 0.9;
    private const int RoughNoteCount = 64;
    private const int LastNoteCount = 5;
    private const int WindowNoteCount = 16;
    private const int MaxWindowMisses = 3;
    private const double MaxPitchOffsetSemitones = 0.9;
    private const double MinMovedShare = 0.02;

    // The frames a song ends at and goes back to and whether its notes come back on other voices, or null where no length of time brings nearly every note back up to the capture's end.
    public static (long Length, long Loop, bool IsOnOtherVoices)? FindLoop(IReadOnlyList<SpcTraceBlock> blocks, long captured)
    {
        if (blocks.Count < SpcLoopSearch.MinLoopEvents)
        {
            return null;
        }

        var blocksBySrcn = blocks.GroupBy(block => block.Srcn).ToDictionary(group => group.Key, group => group.ToArray());
        (long Length, long Loop, bool IsOnOtherVoices)? best = null;
        foreach (long roughPeriod in RoughPeriods(blocks, blocksBySrcn, captured))
        {
            if (RefinedPeriod(blocks, blocksBySrcn, roughPeriod, captured) is not { } period || LoopOfPeriod(blocks, blocksBySrcn, period, captured) is not { } found)
            {
                continue;
            }

            // A longer period has to reach clearly further back than a shorter one, whose double it may be.
            if (best is null || found.Loop < best.Value.Loop - SpcLoopSearch.MinLoopFrames)
            {
                best = found;
            }
        }

        return best;
    }

    // The lengths of time worth trying, shortest first: from each earlier playing of one of the last few notes to that note.
    private static List<long> RoughPeriods(IReadOnlyList<SpcTraceBlock> blocks, Dictionary<int, SpcTraceBlock[]> blocksBySrcn, long captured)
    {
        var distances = new SortedSet<long>();
        foreach (var lastNote in blocks.TakeLast(LastNoteCount))
        {
            foreach (var earlier in blocksBySrcn[lastNote.Srcn])
            {
                long distance = lastNote.Start - earlier.Start;
                if (distance >= SpcLoopSearch.MinLoopFrames && distance <= captured / 2 && IsSameNote(lastNote, earlier))
                {
                    distances.Add(distance);
                }
            }
        }

        var periods = new List<long>();
        foreach (long distance in distances)
        {
            if (periods.Count == 0 || distance - periods[^1] > MatchFrames)
            {
                periods.Add(distance);
            }
        }

        return periods;
    }

    // A length of time set to the middle of what a few notes of the last period came back after, or null where too few of them did.
    private static long? RefinedPeriod(IReadOnlyList<SpcTraceBlock> blocks, Dictionary<int, SpcTraceBlock[]> blocksBySrcn, long roughPeriod, long captured)
    {
        int firstIndex = FirstIndexFrom(blocks, captured - roughPeriod);
        int step = Math.Max(1, (blocks.Count - firstIndex) / RoughNoteCount);
        int triedCount = 0;
        var periods = new List<double>();
        for (int index = firstIndex; index < blocks.Count; index += step)
        {
            triedCount++;
            if (NearestPlaying(blocksBySrcn, blocks[index], blocks[index].Start - roughPeriod, RoughMatchFrames) is { } earlier)
            {
                periods.Add(blocks[index].Start - earlier.Start);
            }
        }

        if (periods.Count == 0 || periods.Count < triedCount * MinRoughMatchedShare)
        {
            return null;
        }

        return (long)SpcSwings.Percentile([.. periods], SpcSwings.MedianPercentile);
    }

    // The loop of a length of time: as far back from the capture's end as the notes go on coming back, or null where that is under two periods, too few notes
    // or too many that did not come back.
    private static (long Length, long Loop, bool IsOnOtherVoices)? LoopOfPeriod(IReadOnlyList<SpcTraceBlock> blocks, Dictionary<int, SpcTraceBlock[]> blocksBySrcn, long period, long captured)
    {
        var comparisons = ComparisonsBackToLoop(blocks, blocksBySrcn, period, captured);
        int loopAt = comparisons.FindLastIndex(comparison => comparison.IsMatched && comparison.IsOfEarlierPeriod);
        int comparedCount = loopAt + 1;
        if (comparedCount < SpcLoopSearch.MinLoopEvents || comparisons.Take(comparedCount).Count(comparison => comparison.IsMatched) < comparedCount * MinMatchedShare)
        {
            return null;
        }

        long loop = comparisons[loopAt].Frame;
        if (captured - loop < 2 * period)
        {
            return null;
        }

        return (SecondPeriodStart(blocks, blocksBySrcn, loop, period), loop, DoNotesMove(blocks, blocksBySrcn, loop, period, captured));
    }

    // Whether more than a stray few of a loop's notes come back on no voice but others.
    private static bool DoNotesMove(IReadOnlyList<SpcTraceBlock> blocks, Dictionary<int, SpcTraceBlock[]> blocksBySrcn, long loop, long period, long captured)
    {
        int comingBackCount = 0;
        int movedCount = 0;
        for (int index = FirstIndexFrom(blocks, loop); index < FirstIndexFrom(blocks, captured - period - MatchFrames); index++)
        {
            var block = blocks[index];
            var playings = PlayingsNear(blocksBySrcn, block, block.Start + period, MatchFrames).ToList();
            comingBackCount += playings.Count > 0 ? 1 : 0;
            movedCount += playings.Count > 0 && playings.TrueForAll(playing => playing.Voice != block.Voice) ? 1 : 0;
        }

        return movedCount > comingBackCount * MinMovedShare;
    }

    // Each note held against the period after it and the one before it, from the capture's end back to where too many close together did not come back, those
    // from the first of them on left out; each one's frame is where it falls in the earlier of the two periods.
    private static List<(long Frame, bool IsMatched, bool IsOfEarlierPeriod)> ComparisonsBackToLoop(IReadOnlyList<SpcTraceBlock> blocks,
        Dictionary<int, SpcTraceBlock[]> blocksBySrcn, long period, long captured)
    {
        var comparisons = new List<(long Frame, bool IsMatched, bool IsOfEarlierPeriod)>();
        var recentMisses = new Queue<int>();
        int earlierIndex = FirstIndexFrom(blocks, captured - period - MatchFrames) - 1;
        int laterIndex = blocks.Count - 1;
        while (earlierIndex >= 0)
        {
            bool isOfEarlierPeriod = blocks[earlierIndex].Start >= blocks[laterIndex].Start - period;
            var block = isOfEarlierPeriod ? blocks[earlierIndex--] : blocks[laterIndex--];
            long otherPeriodFrame = isOfEarlierPeriod ? block.Start + period : block.Start - period;
            bool isMatched = NearestPlaying(blocksBySrcn, block, otherPeriodFrame, MatchFrames) is not null;
            if (!isMatched)
            {
                recentMisses.Enqueue(comparisons.Count);
            }

            comparisons.Add((Math.Min(block.Start, otherPeriodFrame), isMatched, isOfEarlierPeriod));
            while (recentMisses.Count > 0 && recentMisses.Peek() < comparisons.Count - WindowNoteCount)
            {
                recentMisses.Dequeue();
            }

            if (recentMisses.Count > MaxWindowMisses)
            {
                comparisons.RemoveRange(recentMisses.Peek(), comparisons.Count - recentMisses.Peek());
                break;
            }
        }

        return comparisons;
    }

    // The frame the loop starts over at: the earliest that any note of its first moment comes back at.
    private static long SecondPeriodStart(IReadOnlyList<SpcTraceBlock> blocks, Dictionary<int, SpcTraceBlock[]> blocksBySrcn, long loop, long period)
    {
        long secondStart = loop + period + MatchFrames;
        for (int index = FirstIndexFrom(blocks, loop); index < blocks.Count && blocks[index].Start <= loop + MatchFrames; index++)
        {
            if (NearestPlaying(blocksBySrcn, blocks[index], blocks[index].Start + period, MatchFrames) is { } next)
            {
                secondStart = Math.Min(secondStart, next.Start);
            }
        }

        return secondStart;
    }

    // The playing of a note's sample at its pitch that keyed on nearest to a frame, no further away than a limit, or null where there is none.
    private static SpcTraceBlock? NearestPlaying(Dictionary<int, SpcTraceBlock[]> blocksBySrcn, SpcTraceBlock note, long frame, long maxDistance)
    {
        return PlayingsNear(blocksBySrcn, note, frame, maxDistance).MinBy(playing => Math.Abs(playing.Start - frame));
    }

    // Every playing of a note's sample at its pitch that keyed on no further from a frame than a limit.
    private static IEnumerable<SpcTraceBlock> PlayingsNear(Dictionary<int, SpcTraceBlock[]> blocksBySrcn, SpcTraceBlock note, long frame, long maxDistance)
    {
        var sameSample = blocksBySrcn[note.Srcn];
        for (int index = FirstIndexFrom(sameSample, frame - maxDistance); index < sameSample.Length && sameSample[index].Start <= frame + maxDistance; index++)
        {
            if (IsSameNote(sameSample[index], note))
            {
                yield return sameSample[index];
            }
        }
    }

    // Whether two blocks on one sample keyed on at one note's pitch, which is read less than a semitone apart from one playing to the next.
    private static bool IsSameNote(SpcTraceBlock block, SpcTraceBlock other)
    {
        return SpcPitchSwings.SemitonesApart(block.KeyOnPitch, other.KeyOnPitch) < MaxPitchOffsetSemitones;
    }

    // The index of the first block that keyed on at or after a frame, or the count where none did.
    private static int FirstIndexFrom(IReadOnlyList<SpcTraceBlock> blocks, long frame)
    {
        int low = 0;
        int high = blocks.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (blocks[middle].Start < frame)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
