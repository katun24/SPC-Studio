using System.Collections.Immutable;
using SpcStudio.Audio;
using SpcStudio.Export;
using SpcStudio.Model;

namespace SpcStudio.Import;

// Finds which envelope changes an .spc ends its notes with, to be written as the envelope tail rows of the notes that end where they start.
public static class SpcTailRows
{
    private const int OffGridStepTicks = 1;
    private const double MaxDrumStartSeconds = 0.05;
    private const long MaxDrumStartFrames = (long)(DspPoint.SampleRate * MaxDrumStartSeconds);

    // The envelopes each instrument's notes end with: those a note's last change goes to that lead to silence, but for those more than half of the notes making them go to almost at once, as a drum's
    // do. Given the instrument, the key-on and the heard envelope changes of every note.
    public static IReadOnlySet<(int InstrumentId, EnvelopeState State)> TailStatesOf(IEnumerable<(int InstrumentId, long KeyOnFrame, ImmutableArray<SpcTraceEnvelope> Moves)> notes)
    {
        return notes.Where(note => !note.Moves.IsEmpty)
            .GroupBy(note => (note.InstrumentId, note.Moves[^1].State))
            .Where(sameEndings => SnesEnvelope.DoesFallSilentWithin(sameEndings.Key.State, SnesDspRegister.MaxEnvelopeLevel, long.MaxValue))
            .Where(sameEndings => sameEndings.Count(note => note.Moves[^1].Frame - note.KeyOnFrame <= MaxDrumStartFrames) * 2 <= sameEndings.Count())
            .Select(sameEndings => sameEndings.Key)
            .ToHashSet();
    }

    // The last envelope change of a block, or the last one heard, whichever goes to an envelope its instrument's notes end with, or null where neither does or anything else starts from there on.
    public static SpcTraceEnvelope? TailMoveOf(
        SpcTraceBlock block, ImmutableArray<SpcTraceEnvelope> heardMoves, IReadOnlyList<SpcTraceWalk> walks, int instrumentId,
        IReadOnlySet<(int InstrumentId, EnvelopeState State)> tailStates)
    {
        var endingMoves = heardMoves.TakeLast(1).Concat(block.Envelopes.Skip(1).TakeLast(1)).Where(move => tailStates.Contains((instrumentId, move.State))).ToList();
        if (endingMoves.Count == 0)
        {
            return null;
        }

        var lastMove = endingMoves[0];
        var otherStartFrames = block.Notes.Skip(1).Select(note => note.Start)
            .Concat(walks.Select(walk => walk.Start))
            .Concat(block.Vibratos.Select(swing => swing.Start))
            .Concat(block.Tremolos.Select(swing => swing.Start))
            .Concat(block.Levels.Skip(1).Select(level => level.Frame));
        bool doesOtherChangeStart = otherStartFrames.Any(frame => frame > lastMove.Frame - SpcTrace.PollFrames && frame < block.End - SpcTrace.PollFrames);
        return doesOtherChangeStart ? null : lastMove;
    }

    // The length and the longest gate that start a note's tail closest to where it was heard, in whole steps and no longer than a limit, or null where none does within a tolerance, given the last
    // piece a length is written as where it is written in several.
    public static (int LengthTicks, int Gate)? LengthAndGateOf(double heardTicks, int stepTicks, int limitTicks, double toleranceTicks, Func<int, int?> finalPieceTicksOf)
    {
        return SnesTiming.GatedLength(heardTicks, stepTicks, limitTicks, toleranceTicks, finalPieceTicksOf) is var (lengthTicks, gate)
            ? (lengthTicks, SnesTiming.LongestSameGate(lengthTicks, gate, finalPieceTicksOf(lengthTicks)))
            : null;
    }

    // A note at another length and gate, still with its tail row.
    public static Note WithLengthAndGate(Note note, int lengthTicks, int gate)
    {
        return note.WithSpan(note.StartTick, lengthTicks) with { Gate = gate, EnvelopeTailRow = note.EnvelopeTailRow };
    }

    // Gives every note a change on a lane is written inside of the length and gate that start its tail where it was heard again, such a change moving the tick the gate cuts it at: on the grid, or off
    // it where nothing on it comes close.
    public static void StartTailsWhereHeard(Song song, IReadOnlyList<SpcHeardTail> heardTails)
    {
        foreach (var channelTails in heardTails.GroupBy(tail => tail.Channel))
        {
            int channel = channelTails.Key;
            var finalPieceOf = SequenceBuilder.FinalPieceReader(song, MmlExportOptions.None, channel);
            var tailByStartTick = channelTails.ToDictionary(tail => tail.StartTick);
            song.SetChannelNotes(channel, [.. song.Notes(channel).Select(note => tailByStartTick.TryGetValue(note.StartTick, out var tail) ? StartingTailWhereHeard(note, tail, finalPieceOf) : note)]);
        }
    }

    // A note at the length and gate that start its tail closest to where it was heard, where it is written in several pieces, or the note as it is.
    private static Note StartingTailWhereHeard(Note note, SpcHeardTail tail, Func<Note, int?> finalPieceOf)
    {
        if (finalPieceOf(note) is null)
        {
            return note;
        }

        double toleranceTicks = tail.StepTicks * SpcGrid.TidyWithinSteps;
        var span = LengthAndGateOf(tail.HeardTicks, tail.StepTicks, tail.LimitTicks, toleranceTicks, FinalPieceTicksOf)
            ?? LengthAndGateOf(tail.HeardTicks, OffGridStepTicks, tail.LimitTicks, tail.LimitTicks, FinalPieceTicksOf);
        return span is var (lengthTicks, gate) ? WithLengthAndGate(note, lengthTicks, gate) : note;

        // The last piece the note is written as at a length.
        int? FinalPieceTicksOf(int lengthTicks)
        {
            return finalPieceOf(note with { LengthTicks = lengthTicks });
        }
    }

    // Gives every note without a tail row the one most of its instrument's notes with one hold, where the two hold the same envelope rows in front of it and no tail of it would be heard.
    public static void GiveNotesWithUnheardTail(Song song)
    {
        var mostHeldTailedNotes = Enumerable.Range(0, song.ChannelCount)
            .SelectMany(song.Notes)
            .Where(TailNotes.HasTail)
            .GroupBy(note => note.InstrumentId)
            .ToDictionary(notes => notes.Key, notes => MostHeld.DistinctByCount(notes, (first, second) => NoteDefaults.HasSameValue(first, second, NoteDefault.Envelope))[0].Item);
        if (mostHeldTailedNotes.Count == 0)
        {
            return;
        }

        var allTailed = song.Copy();
        for (int channel = 0; channel < song.ChannelCount; channel++)
        {
            allTailed.SetChannelNotes(channel, [.. song.Notes(channel).Select(note => WithTailOf(note, mostHeldTailedNotes))]);
        }

        // A note whose tail is heard is played as a longer one without a tail row.
        var played = TailNotes.WithTailsAsLongerNotes(allTailed, MmlExportOptions.None);
        for (int channel = 0; channel < song.ChannelCount; channel++)
        {
            var notes = song.Notes(channel)
                .Zip(allTailed.Notes(channel), played.Notes(channel))
                .Select(versions => TailNotes.HasTail(versions.Third) ? versions.Second : versions.First);
            song.SetChannelNotes(channel, [.. notes]);
        }
    }

    // A note with the tail row its instrument's notes hold most, or the note as it is where it has one, is held into the loop or holds other envelope rows than those notes.
    private static Note WithTailOf(Note note, IReadOnlyDictionary<int, Note> mostHeldTailedNotes)
    {
        bool canTakeTail = !TailNotes.HasTail(note) && !note.IsHeld;
        return canTakeTail && mostHeldTailedNotes.TryGetValue(note.InstrumentId, out var tailedNote) && note.Envelopes.SequenceEqual(tailedNote.Envelopes)
            ? note with { EnvelopeTailRow = tailedNote.EnvelopeTailRow }
            : note;
    }
}
