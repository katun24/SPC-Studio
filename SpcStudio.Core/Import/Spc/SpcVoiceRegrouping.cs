using SpcStudio.Audio;
using SpcStudio.Model;

namespace SpcStudio.Import;

// The voices of a song whose driver picks them as it plays, chosen again so that each sample keeps to as few of them as it can: every key-on moved with
// its echo send, none cutting off another that is still heard.
public static class SpcVoiceRegrouping
{
    private const int SlotFrames = SpcTrace.PollFrames;
    private const int HomeSuit = 2;
    private const int SampleHomeSuit = 1;
    private const long MinKeyOnGapFrames = 40 * (long)DspPoint.SampleRate / 1000;

    // A trace with its blocks on voices chosen by their samples where its driver picked the voices as it played, and the trace itself where it did not.
    public static SpcTrace Regrouped(SpcTrace trace)
    {
        if (!trace.DoesDriverPickVoices)
        {
            return trace;
        }

        int[] voices = VoicesBySample(trace.Blocks);
        return trace with
        {
            Blocks = [.. trace.Blocks.Select((block, index) => block with { Voice = voices[index] })],
            EchoPath = EchoPathOnVoices(trace, voices),
        };
    }

    // The voice each block goes to, in key-on order.
    private static int[] VoicesBySample(IReadOnlyList<SpcTraceBlock> blocks)
    {
        int[] homes = HomesOf(blocks, PartsOf(blocks));
        var homesBySrcn = blocks.Select((block, index) => (block.Srcn, Home: homes[index])).ToLookup(entry => entry.Srcn, entry => entry.Home);
        var isHomeOfSrcn = homesBySrcn.ToDictionary(group => group.Key, group => group.ToHashSet());

        // How well a voice suits a block: best its own home, then one of its sample's others.
        int SuitOf(int index, int voice)
        {
            return voice == homes[index] ? HomeSuit : isHomeOfSrcn[blocks[index].Srcn].Contains(voice) ? SampleHomeSuit : 0;
        }

        int[] voices = FreeVoicesNearHome(blocks, SuitOf);
        SwapWhileBetter(blocks, voices, SuitOf);
        return voices;
    }

    // A voice for each block that no other is still heard on, the one of those that suits it best, one whose last key-on was too short a time ago coming last.
    private static int[] FreeVoicesNearHome(IReadOnlyList<SpcTraceBlock> blocks, Func<int, int, int> suitOf)
    {
        int[] voices = new int[blocks.Count];
        var lastBlocks = new SpcTraceBlock?[SnesDspRegister.VoiceCount];
        for (int index = 0; index < blocks.Count; index++)
        {
            long start = blocks[index].Start;
            int voice = Enumerable.Range(0, SnesDspRegister.VoiceCount)
                .Where(candidate => lastBlocks[candidate] is not { } last || last.End <= start)
                .OrderBy(candidate => lastBlocks[candidate] is { } last && TakenUntil(last) > start)
                .ThenByDescending(candidate => suitOf(index, candidate))
                .First();
            voices[index] = voice;
            lastBlocks[voice] = blocks[index];
        }

        return voices;
    }

    // When a voice can take another block after one: the block's end, or a little after its key-on where it ends sooner.
    private static long TakenUntil(SpcTraceBlock block)
    {
        return Math.Max(block.End, block.Start + MinKeyOnGapFrames);
    }

    // Swaps stretches between two voices, for every two of them, until no swap leaves the blocks on voices that suit them better.
    private static void SwapWhileBetter(IReadOnlyList<SpcTraceBlock> blocks, int[] voices, Func<int, int, int> suitOf)
    {
        bool hasSwapped = true;
        while (hasSwapped)
        {
            hasSwapped = false;
            for (int voice = 0; voice < SnesDspRegister.VoiceCount; voice++)
            {
                for (int other = voice + 1; other < SnesDspRegister.VoiceCount; other++)
                {
                    hasSwapped |= HasSwappedStretches(blocks, voices, voice, other, suitOf);
                }
            }
        }
    }

    // Swaps every stretch between two voices that suits its blocks better the other way round, and answers whether there was one.
    private static bool HasSwappedStretches(IReadOnlyList<SpcTraceBlock> blocks, int[] voices, int voice, int other, Func<int, int, int> suitOf)
    {
        bool hasSwapped = false;
        foreach (var stretch in StretchesOf(blocks, voices, voice, other))
        {
            if (stretch.Sum(index => suitOf(index, voice + other - voices[index]) - suitOf(index, voices[index])) <= 0)
            {
                continue;
            }

            hasSwapped = true;
            foreach (int index in stretch)
            {
                voices[index] = voice + other - voices[index];
            }
        }

        return hasSwapped;
    }

    // The blocks on two voices as the shortest stretches that both voices are free between, as the blocks' indices.
    private static List<List<int>> StretchesOf(IReadOnlyList<SpcTraceBlock> blocks, int[] voices, int voice, int other)
    {
        var stretches = new List<List<int>>();
        long takenUntil = 0;
        for (int index = 0; index < blocks.Count; index++)
        {
            if (voices[index] != voice && voices[index] != other)
            {
                continue;
            }

            if (stretches.Count == 0 || blocks[index].Start >= takenUntil)
            {
                stretches.Add([]);
            }

            stretches[^1].Add(index);
            takenUntil = Math.Max(takenUntil, TakenUntil(blocks[index]));
        }

        return stretches;
    }

    // The blocks as parts of one sample each, as the blocks' indices: a block goes on in the part of its sample that has fallen silent and was last closest to it
    // in pitch, and starts a new part where all of them are still heard.
    private static List<List<int>> PartsOf(IReadOnlyList<SpcTraceBlock> blocks)
    {
        var partsBySrcn = new Dictionary<int, List<List<int>>>();
        for (int index = 0; index < blocks.Count; index++)
        {
            var block = blocks[index];
            if (!partsBySrcn.TryGetValue(block.Srcn, out var parts))
            {
                partsBySrcn[block.Srcn] = parts = [];
            }

            var silentPart = parts.Where(part => blocks[part[^1]].End <= block.Start)
                .MinBy(part => SpcPitchSwings.SemitonesApart(blocks[part[^1]].KeyOnPitch, block.KeyOnPitch));
            if (silentPart is null)
            {
                parts.Add([index]);
                continue;
            }

            silentPart.Add(index);
        }

        return [.. partsBySrcn.Values.SelectMany(parts => parts)];
    }

    // The home voice of each block: the parts, the one with the most blocks first, each on the voice where the fewest of its blocks meet another's, the one with
    // the fewest blocks of any alike.
    private static int[] HomesOf(IReadOnlyList<SpcTraceBlock> blocks, List<List<int>> parts)
    {
        int[] homes = new int[blocks.Count];
        var takenSlots = Enumerable.Range(0, SnesDspRegister.VoiceCount).Select(_ => new HashSet<long>()).ToArray();
        int[] blockCounts = new int[SnesDspRegister.VoiceCount];
        foreach (var part in parts.OrderByDescending(part => part.Count))
        {
            int home = Enumerable.Range(0, SnesDspRegister.VoiceCount)
                .OrderBy(voice => part.Count(index => SlotsOf(blocks[index]).Any(takenSlots[voice].Contains)))
                .ThenBy(voice => blockCounts[voice])
                .First();
            blockCounts[home] += part.Count;
            foreach (int index in part)
            {
                homes[index] = home;
                takenSlots[home].UnionWith(SlotsOf(blocks[index]));
            }
        }

        return homes;
    }

    // The short stretches of time a block is heard in, numbered from the song's start.
    private static IEnumerable<long> SlotsOf(SpcTraceBlock block)
    {
        for (long slot = block.Start / SlotFrames; slot * SlotFrames < block.End; slot++)
        {
            yield return slot;
        }
    }

    // The echo with each voice's send the one of the voice its block was played on, held from the block's end to the next one's start.
    private static List<SpcTraceEcho> EchoPathOnVoices(SpcTrace trace, int[] voices)
    {
        var playedBlocks = new SpcTraceBlock?[SnesDspRegister.VoiceCount];
        var path = new List<SpcTraceEcho>();
        int sends = 0;
        int echoIndex = 0;
        int blockIndex = 0;
        foreach (long frame in trace.EchoPath.Select(echo => echo.Frame).Union(trace.Blocks.Select(block => block.Start)).Order())
        {
            while (echoIndex + 1 < trace.EchoPath.Count && trace.EchoPath[echoIndex + 1].Frame <= frame)
            {
                echoIndex++;
            }

            for (; blockIndex < trace.Blocks.Count && trace.Blocks[blockIndex].Start <= frame; blockIndex++)
            {
                playedBlocks[voices[blockIndex]] = trace.Blocks[blockIndex];
            }

            var echo = trace.EchoPath[echoIndex];
            for (int voice = 0; voice < SnesDspRegister.VoiceCount; voice++)
            {
                if (playedBlocks[voice] is { } block && block.IsSoundingBetween(frame, frame))
                {
                    int voiceBit = SnesDspRegister.VoiceBit(voice);
                    sends = SnesDspRegister.HasVoiceBit(echo.Sends, block.Voice) ? sends | voiceBit : sends & ~voiceBit;
                }
            }

            SpcTrace.AddWhereMoved(path, echo with { Frame = frame, Sends = sends }, point => point.WithoutFrame);
        }

        return path;
    }
}
