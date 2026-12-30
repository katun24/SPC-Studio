using System.Collections.Immutable;

namespace SpcStudio.Model;

// One $DD on a note: the ticks before its ramp starts and the ticks it runs for, and the semitones it moves, each counted from where the bend in front of it ended.
public readonly record struct PitchBend(int DelayTicks, int LengthTicks, int OffsetSemitones) : INoteSweep
{
    public const int MinDelayTicks = 0;
    public const int MaxDelayByte = 255;
    public const int MinLengthTicks = 1;
    public const int MaxLengthTicks = 255;
    public const int MaxReachSemitones = Song.HighestSemitone - Song.LowestSemitone;

    public static readonly ValueRange DelayRange = new(MinDelayTicks, MaxDelayByte);
    public static readonly ValueRange LengthTicksRange = new(MinLengthTicks, MaxLengthTicks);

    // The ramp the driver sets a bend out on when it reads it at a 16-bit note value, towards a target note value over the bend's length.
    public static SnesFade RampFrom(int noteValue16, int targetNoteValue, int lengthTicks)
    {
        return SnesFade.SetOutFrom(noteValue16).FadingTo(targetNoteValue, lengthTicks);
    }

    // Semitones from a note's own pitch to where the bend at an index starts ramping: the offsets of everything in front of it.
    public static int OffsetBefore(ImmutableArray<PitchBend> bends, int bendIndex)
    {
        int offsetSemitones = 0;
        for (int index = 0; index < bendIndex && index < bends.Length; index++)
        {
            offsetSemitones += bends[index].OffsetSemitones;
        }

        return offsetSemitones;
    }

    // The lowest and the highest pitch slides one after another reach, in semitones from wherever they start, both zero where there are none.
    public static (int Lowest, int Highest) Reach(IEnumerable<int> offsets)
    {
        int pitchSemitones = 0;
        int lowestSemitones = 0;
        int highestSemitones = 0;
        foreach (int offsetSemitones in offsets)
        {
            pitchSemitones += offsetSemitones;
            lowestSemitones = Math.Min(lowestSemitones, pitchSemitones);
            highestSemitones = Math.Max(highestSemitones, pitchSemitones);
        }

        return (lowestSemitones, highestSemitones);
    }

    // The pitches a chain of bends can start from while every pitch it carries the note to stays inside a band.
    public static ValueRange StartsHeldIn(ValueRange band, IEnumerable<PitchBend> bends)
    {
        var (lowestSemitones, highestSemitones) = Reach(bends.Select(bend => bend.OffsetSemitones));
        return band.HoldingReach(lowestSemitones, highestSemitones);
    }

    // Where in a note each bend of the chain is written and the delay and length bytes it carries there, for as many bends at the head of the chain as the note can hold,
    // each placed where the note's last piece still cuts it where it would with no bend, given what a last piece cuts it at, wherever it can be.
    public static ImmutableArray<BendPlacement> Placements(
        ImmutableArray<PitchBend> bends, int noteLengthTicks, int? writtenTicks = null, IEnumerable<int>? breakTicks = null,
        Func<int, (int? GateCutTick, int? WaitCutTick)>? cutTicksOfLastPiece = null)
    {
        return PlacementsFrom(bends, noteLengthTicks, writtenTicks, breakTicks, null, cutTicksOfLastPiece);
    }

    // Where in a note each bend of the chain is written and the bytes it carries, the first armed at the key-on by a pitch envelope, for as many bends at
    // the head of the chain as the note can hold - none where the envelope cannot play the first.
    public static ImmutableArray<BendPlacement> PlacementsUnderPitchEnvelope(
        ImmutableArray<PitchBend> bends, int noteLengthTicks, int? writtenTicks, IEnumerable<int> breakTicks, Func<int, (int? GateCutTick, int? WaitCutTick)>? cutTicksOfLastPiece = null)
    {
        return PlacementsFrom(bends, noteLengthTicks, writtenTicks, breakTicks, BendWalk.KeyOnPiece, cutTicksOfLastPiece);
    }

    // Where in a note each bend of the chain is written and the bytes it carries, the first armed behind the piece given where one is, each where the note's
    // cuts stay where its pieces with no bend make them wherever it can be.
    private static ImmutableArray<BendPlacement> PlacementsFrom(
        ImmutableArray<PitchBend> bends, int noteLengthTicks, int? writtenTicks, IEnumerable<int>? breakTicks, int? firstPieceStart,
        Func<int, (int? GateCutTick, int? WaitCutTick)>? cutTicksOfLastPiece)
    {
        if (bends.IsDefaultOrEmpty)
        {
            return [];
        }

        int writtenEndTick = writtenTicks ?? noteLengthTicks;
        var breakTickList = (breakTicks ?? []).ToList();
        var placedBends = new List<PlacedBend>(bends.Length);
        var isCutKept = CutKeptTest(breakTickList, writtenEndTick, noteLengthTicks, cutTicksOfLastPiece);
        int previousEndTick = 0;
        foreach (var bend in bends)
        {
            int armTick = Math.Clamp(previousEndTick + bend.DelayTicks, 0, noteLengthTicks - 1);
            int endTick = armTick + bend.LengthTicks;
            bool isFullLength = bend.LengthTicks == MaxLengthTicks;

            // The bend placed behind the ones already placed, or null where it cannot be.
            int? requiredPieceStart = placedBends.Count == 0 ? firstPieceStart : null;
            var placement = Place(armTick, endTick, isFullLength, placedBends, breakTickList, writtenEndTick, noteLengthTicks, requiredPieceStart, isCutKept);
            if (placement is null && placedBends.Count > 0 && placedBends[^1].IsFullLength)
            {
                placedBends[^1] = placedBends[^1] with { IsFullLength = false };
                placement = Place(armTick, endTick, isFullLength, placedBends, breakTickList, writtenEndTick, noteLengthTicks, requiredPieceStart, isCutKept);
                if (placement is null)
                {
                    placedBends[^1] = placedBends[^1] with { IsFullLength = true };
                }
            }

            if (placement is null)
            {
                break;
            }

            placedBends.Add(placement.Value);
            previousEndTick = endTick;
        }

        var layout = LayoutWith(breakTickList, placedBends, null, writtenEndTick, noteLengthTicks);
        return [.. placedBends.Select(placed => new BendPlacement(placed.PieceStart, placed.DelayByte, StepsOf(layout, placed).LengthByte))];
    }

    // The part of an instrument's chain a note at a pitch and a length plays: everything in front of the first bend that would carry it
    // out of the roll or could not be placed where the driver reads it on its tick.
    public static ImmutableArray<PitchBend> Carried(ImmutableArray<PitchBend> bends, int semitone, int noteLengthTicks, bool isHeld = false)
    {
        return WithinRoll(Playable(bends, noteLengthTicks, isHeld), semitone);
    }

    // The part of a chain a note at a pitch plays without leaving the roll: everything in front of the first bend that would carry it out.
    public static ImmutableArray<PitchBend> WithinRoll(ImmutableArray<PitchBend> bends, int semitone)
    {
        int keptCount = bends.Length;
        int pitchSemitone = semitone;
        for (int index = 0; index < keptCount; index++)
        {
            pitchSemitone += bends[index].OffsetSemitones;
            if (pitchSemitone < Song.LowestSemitone || pitchSemitone > Song.HighestSemitone)
            {
                keptCount = index;
                break;
            }
        }

        return FirstBends(bends, keptCount);
    }

    // The part of a chain a note of a length plays wherever it sits: everything in front of the first bend that could not be placed where the driver reads it on its tick.
    public static ImmutableArray<PitchBend> Playable(ImmutableArray<PitchBend> bends, int noteLengthTicks, bool isHeld = false)
    {
        // Where a held note's pieces end, a tick short of the note.
        int? writtenTicks = isHeld && noteLengthTicks > 1 ? noteLengthTicks - 1 : null;

        int placedCount = Placements(bends, noteLengthTicks, writtenTicks).Length;
        return FirstBends(bends, placedCount);
    }

    // The first bends of a chain, the whole chain where the count reaches its end.
    private static ImmutableArray<PitchBend> FirstBends(ImmutableArray<PitchBend> bends, int keptCount)
    {
        if (keptCount >= bends.Length)
        {
            return bends;
        }

        if (keptCount == 0)
        {
            return [];
        }

        return ImmutableArray.Create(bends, 0, keptCount);
    }

    // Whether a layout cuts the note where its pieces with no bend do, given what a last piece cuts it at, or null where nothing asks it to.
    private static Func<BendWalk.Layout, bool>? CutKeptTest(
        List<int> breakTicks, int writtenEndTick, int noteLengthTicks, Func<int, (int? GateCutTick, int? WaitCutTick)>? cutTicksOfLastPiece)
    {
        if (cutTicksOfLastPiece is null)
        {
            return null;
        }

        var unbentCutTicks = cutTicksOfLastPiece(LayoutWith(breakTicks, [], null, writtenEndTick, noteLengthTicks).LastPieceTicks);
        return layout => cutTicksOfLastPiece(layout.LastPieceTicks) == unbentCutTicks;
    }

    // The piece and the delay byte for one bend behind those already placed, armed behind the piece given where one is, where the note's cuts stay put
    // wherever a test asks that and some piece keeps them, or null where the note has none that plays it on its tick.
    private static PlacedBend? Place(
        int armTick, int endTick, bool isFullLength, List<PlacedBend> placedBends, List<int> breakTicks, int writtenEndTick, int noteLengthTicks, int? requiredPieceStart,
        Func<BendWalk.Layout, bool>? isCutKept)
    {
        var layout = LayoutWith(breakTicks, placedBends, null, writtenEndTick, noteLengthTicks);
        int firstStepTick = FirstStepTick(layout, armTick, placedBends);
        List<int> candidatePieceStarts = requiredPieceStart is int pieceStartGiven ? [pieceStartGiven] : CandidatePieceStarts(layout, placedBends, firstStepTick, writtenEndTick);
        var placement = BestPlacement(candidatePieceStarts, armTick, endTick, isFullLength, placedBends, breakTicks, writtenEndTick, noteLengthTicks, isCutKept);
        if (placement is null && isCutKept is not null)
        {
            return BestPlacement(candidatePieceStarts, armTick, endTick, isFullLength, placedBends, breakTicks, writtenEndTick, noteLengthTicks, null);
        }

        return placement;
    }

    // Of the pieces given, the one a bend behind those already placed is played from on its tick that leaves the ramp in front longest, among the ones a
    // test of the layout passes where there is one, or null where none plays it there.
    private static PlacedBend? BestPlacement(
        List<int> candidatePieceStarts, int armTick, int endTick, bool isFullLength, List<PlacedBend> placedBends, List<int> breakTicks, int writtenEndTick,
        int noteLengthTicks, Func<BendWalk.Layout, bool>? isLayoutAllowed)
    {
        PlacedBend? bestPlacement = null;
        int bestLastStepInFront = -1;
        foreach (int pieceStart in candidatePieceStarts)
        {
            var trialLayout = LayoutWith(breakTicks, placedBends, pieceStart, writtenEndTick, noteLengthTicks);
            int stepTick = FirstStepTick(trialLayout, armTick, placedBends);
            if (pieceStart >= stepTick || (isLayoutAllowed is not null && !isLayoutAllowed(trialLayout)))
            {
                continue;
            }

            var undelayedBend = new PlacedBend(stepTick, endTick, pieceStart, 0, isFullLength);
            var (undelayedRamps, undelayedStoppedAt) = BendWalk.WalkChain(trialLayout, WrittenChain(trialLayout, placedBends, undelayedBend));
            if (!IsNewBendPlayed(undelayedRamps, undelayedStoppedAt, placedBends))
            {
                continue;
            }

            int readTick = undelayedRamps[placedBends.Count].ReadTick;
            if (readTick > stepTick)
            {
                continue;
            }

            int delayByte = trialLayout.SteppableTicksBetween(readTick, stepTick - 1);
            if (delayByte > MaxDelayByte)
            {
                continue;
            }

            var candidate = new PlacedBend(stepTick, endTick, pieceStart, delayByte, isFullLength);
            var (ramps, stoppedAt) = BendWalk.WalkChain(trialLayout, WrittenChain(trialLayout, placedBends, candidate));
            if (!IsNewBendPlayed(ramps, stoppedAt, placedBends) || ramps[placedBends.Count].FirstStepTick != stepTick)
            {
                continue;
            }

            int lastStepInFront = placedBends.Count == 0 ? 0 : ramps[placedBends.Count - 1].LastStepTick;
            if (lastStepInFront > bestLastStepInFront)
            {
                bestPlacement = candidate;
                bestLastStepInFront = lastStepInFront;
            }
        }

        return bestPlacement;
    }

    // The pieces a bend whose ramp first steps on a tick may be written behind: the one starting on the tick in front of that step, then every earlier one
    // back to the piece the bend in front sits behind.
    private static List<int> CandidatePieceStarts(BendWalk.Layout layout, List<PlacedBend> placedBends, int firstStepTick, int writtenEndTick)
    {
        int lowestPieceStart = placedBends.Count == 0 ? 0 : placedBends[^1].PieceStart;
        int pieceBeforeFirstStep = firstStepTick - 1;
        var candidatePieceStarts = new List<int>();
        if (pieceBeforeFirstStep >= lowestPieceStart && pieceBeforeFirstStep < writtenEndTick)
        {
            candidatePieceStarts.Add(pieceBeforeFirstStep);
        }

        for (int pieceIndex = layout.PieceStarts.Length - 1; pieceIndex >= 0; pieceIndex--)
        {
            int pieceStart = layout.PieceStarts[pieceIndex];
            if (pieceStart < pieceBeforeFirstStep && pieceStart >= lowestPieceStart)
            {
                candidatePieceStarts.Add(pieceStart);
            }
        }

        return candidatePieceStarts;
    }

    // The length byte a placed bend is written with and the tick of its last step: the full byte for a bend of the longest length, and otherwise the count that ends it where the song says.
    private static (int LengthByte, int LastStepTick) StepsOf(BendWalk.Layout layout, PlacedBend placed)
    {
        if (placed.IsFullLength)
        {
            return (MaxLengthTicks, layout.LastStepTick(placed.FirstStepTick, MaxLengthTicks));
        }

        return layout.RampEndingAt(placed.FirstStepTick, placed.EndTick);
    }

    // The note's pieces with the bends placed so far written into it, and one more where a piece start is given.
    private static BendWalk.Layout LayoutWith(List<int> breakTicks, List<PlacedBend> placedBends, int? extraPieceStart, int writtenEndTick, int noteLengthTicks)
    {
        var bendPieceStarts = placedBends.Select(placed => placed.PieceStart);
        if (extraPieceStart is { } pieceStart)
        {
            bendPieceStarts = bendPieceStarts.Append(pieceStart);
        }

        return BendWalk.Layout.CompiledFrom(breakTicks, bendPieceStarts, writtenEndTick, noteLengthTicks);
    }

    // The first tick a bend arming at a tick can step on: the tick after its arm, or after the last step of the ramp in front where that runs later, moved on past whatever fetches there.
    private static int FirstStepTick(BendWalk.Layout layout, int armTick, List<PlacedBend> placedBends)
    {
        int earliestTick = armTick + 1;
        if (placedBends.Count > 0)
        {
            var bendInFront = placedBends[^1];
            earliestTick = Math.Max(earliestTick, layout.RampEndingAt(bendInFront.FirstStepTick, bendInFront.EndTick).LastStepTick + 1);
        }

        return layout.FirstSteppableTickFrom(earliestTick);
    }

    // The placed bends and one more, as the stream would hold them on a layout.
    private static List<BendWalk.WrittenRamp> WrittenChain(BendWalk.Layout layout, List<PlacedBend> placedBends, PlacedBend newBend)
    {
        return [.. placedBends.Append(newBend).Select(placed => new BendWalk.WrittenRamp(placed.PieceStart, placed.DelayByte, StepsOf(layout, placed).LengthByte))];
    }

    // Whether a walk read the bend behind the placed ones without stopping, every placed bend still first stepping on the tick it was placed to.
    private static bool IsNewBendPlayed(ImmutableArray<BendWalk.PlayedRamp> ramps, int? stoppedAtIndex, List<PlacedBend> placedBends)
    {
        if (stoppedAtIndex is not null || ramps.Length <= placedBends.Count)
        {
            return false;
        }

        for (int index = 0; index < placedBends.Count; index++)
        {
            if (ramps[index].FirstStepTick != placedBends[index].FirstStepTick)
            {
                return false;
            }
        }

        return true;
    }

    // One bend placed: the tick its ramp should first step on and end on, the piece and the delay byte that make it do so, and whether it is written with the full length byte.
    private readonly record struct PlacedBend(int FirstStepTick, int EndTick, int PieceStart, int DelayByte, bool IsFullLength);
}
