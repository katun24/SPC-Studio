using System.Collections.Immutable;
using SpcStudio.Export;
using SpcStudio.Model;

namespace SpcStudio.Audio;

// Turns a note with an envelope tail row into the longer note that sounds the same: keyed on past its key-off, with the tail row taking over at the tick it would have been keyed off at.
public static class TailNotes
{
    private const int TicksOfTailWithNoEnd = 96;
    private const int RestTicksKeepingLoopNoteKeyedOn = 1;

    // The song itself, or a copy of it with every note whose tail is heard made the longer note that plays it, up to the channel's next note or the song's end.
    public static Song WithTailsAsLongerNotes(Song song, MmlExportOptions options)
    {
        var channelsWithTails = Enumerable.Range(0, song.ChannelCount).Where(channel => song.Notes(channel).Any(HasTail)).ToList();
        if (channelsWithTails.Count == 0)
        {
            return song;
        }

        var staccato = ChangeMap.ForStaccato(song);
        var lengthened = CopyOnSameInstruments(song);
        foreach (int channel in channelsWithTails)
        {
            var notes = song.Notes(channel);
            lengthened.SetChannelNotes(channel, NotesWithTailsLengthened(song, notes, SequenceBuilder.CutTicksOfEach(song, options, channel, notes), staccato));
        }

        return lengthened;
    }

    // Whether a note has a tail.
    public static bool HasTail(Note note)
    {
        return note.EnvelopeTailRow is not null;
    }

    // How many ticks after its start one of a channel's notes has its tail take over, cut where the export under the options cuts it.
    public static int TailTickOf(Song song, MmlExportOptions options, int channel, Note note)
    {
        return TailTickOf(note, SequenceBuilder.CutTicksOfEach(song, options, channel, [note])[0], LegatoToggles.IsInRun(song, channel, note));
    }

    // A stretch of a channel's notes auditioned on its own, once or over and over, each note whose tail is heard in it made the longer note that plays it: up to the next note of the stretch, the
    // first being straight behind the last where it starts over, and the last played once for as long as its tail sounds.
    public static AuditionStretch StretchWithTailsAsLongerNotes(Song song, MmlExportOptions options, int channel, IReadOnlyList<Note> stretch, bool isLooping)
    {
        if (!stretch.Any(HasTail))
        {
            return new AuditionStretch(song, stretch, null);
        }

        var staccato = ChangeMap.ForStaccato(song);
        var cutTicks = SequenceBuilder.CutTicksOfEach(song, options, channel, stretch);
        var lengthenedNotes = new List<Note>(stretch.Count);
        int? lastTailTick = null;
        for (int noteIndex = 0; noteIndex < stretch.Count; noteIndex++)
        {
            var note = stretch[noteIndex];
            bool doesHandOver = isLooping ? LegatoToggles.DoesBindNextInLoop(stretch, noteIndex) : LegatoToggles.DoesBindNext(stretch, noteIndex);
            if (doesHandOver || !HasTail(note) || !song.IsNotePlayable(note))
            {
                lengthenedNotes.Add(note);
                continue;
            }

            bool isInLegatoRun = isLooping ? LegatoToggles.IsBoundFromPreviousInLoop(stretch, noteIndex) : LegatoToggles.IsInRun(song, channel, note);
            int tailTick = TailTickOf(note, cutTicks[noteIndex], isInLegatoRun);
            int ticksToNextNote = note.LengthTicks;
            if (noteIndex + 1 < stretch.Count)
            {
                ticksToNextNote = stretch[noteIndex + 1].StartTick - note.StartTick;
            }
            else if (!isLooping)
            {
                ticksToNextNote = tailTick + TicksOfTailWithNoEnd + SnesTiming.DefaultWaitTime;
                lastTailTick = tailTick;
            }

            lengthenedNotes.Add(LengthenedUpTo(song, note, tailTick, isInLegatoRun, ticksToNextNote, staccato));
        }

        KeyOnNotesTouchedAnew(stretch, lengthenedNotes);
        var lengthened = CopyOnSameInstruments(song);
        lengthened.PlaceNotes([.. lengthenedNotes.Select(note => (channel, note))]);
        return new AuditionStretch(lengthened, lengthenedNotes, lastTailTick);
    }

    // A held note as it sounds from when it is let go of after a number of ticks: its tail taking over there, or at its end where it was held past it,
    // for as long as a tail that never falls silent is given.
    public static Note ReleasedAfter(Song song, Note note, int heldTicks)
    {
        int tailTick = Math.Min(heldTicks, note.LengthTicks);
        return Lengthened(song, note, tailTick, tailTick, tailTick + TicksOfTailWithNoEnd);
    }

    // The pitch bends of a held note let go of after a number of ticks, which go on being played past its end.
    public static ImmutableArray<PitchBend> BendsReleasedAfter(Note note, int heldTicks)
    {
        var bends = ImmutableArray.CreateBuilder<PitchBend>();
        int lastBendEndTick = OffsetRows.FirstOffsetTicks;
        foreach (var bend in note.Bends)
        {
            int startTick = lastBendEndTick + bend.DelayTicks;
            if (startTick >= heldTicks)
            {
                break;
            }

            bends.Add(bend);
            lastBendEndTick = startTick + bend.LengthTicks;
        }

        return bends.ToImmutable();
    }

    // How many ticks after its start a note's tail takes over: where it is cut, or at its end in a legato run, which a rest alone keys off.
    private static int TailTickOf(Note note, int cutTick, bool isInLegatoRun)
    {
        return isInLegatoRun ? note.LengthTicks : cutTick;
    }

    // A note lasting a new number of ticks at the full gate, its tail row taking over at one tick into it, and every section but the envelope going on from another as it stands there.
    private static Note Lengthened(Song song, Note note, int tailTick, int rowsEndTick, int lengthTicks)
    {
        var instrument = song.InstrumentOf(note);
        var envelopes = instrument is null ? note.Envelopes : OffsetRows.OwnOrFirstOf(note.Envelopes, EnvelopeRows.OfInstrument(instrument));
        var amplifies = instrument is null ? note.Amplifies : OffsetRows.OwnOrFirstOf(note.Amplifies, instrument.AmplifyRows);
        var volumes = FadeRowsUpTo(NoteVolume.Lane, NoteVolume.Lane.ResolvedChain(song, note), note.LengthTicks, rowsEndTick, lengthTicks);
        var pans = FadeRowsUpTo(NotePan.Lane, NotePan.Lane.ResolvedChain(song, note), note.LengthTicks, rowsEndTick, lengthTicks);
        var ownNote = NoteDefaults.OnOwnRungs(note) with
        {
            LengthTicks = lengthTicks,
            Gate = SnesTiming.MaxGate,
            IsHeld = false,
            VolumeSource = volumes.IsEmpty ? LaneSource.None : LaneSource.Note,
            Volumes = volumes,
            PanSource = pans.IsEmpty ? LaneSource.None : LaneSource.Note,
            Pans = pans,
            Envelopes = [.. RowsUpTo(envelopes, note.LengthTicks, tailTick), new EnvelopeRow(tailTick, note.EnvelopeTailRow!.Value)],
            Amplifies = RowsUpTo(amplifies, note.LengthTicks, rowsEndTick),
            VibratoRows = RowsUpTo(note.VibratoRows, note.LengthTicks, rowsEndTick),
            TremoloRows = RowsUpTo(note.TremoloRows, note.LengthTicks, rowsEndTick),
            EnvelopeTailRow = null,
        };
        return ownNote.WithBends(BendsReleasedAfter(note, rowsEndTick));
    }

    // A channel's notes with every one whose tail is heard lengthened, given the ticks each is cut at, the note behind one still keying on where it touches it only now.
    private static List<Note> NotesWithTailsLengthened(Song song, IReadOnlyList<Note> notes, IReadOnlyList<int> cutTicks, ChangeMap staccato)
    {
        var lengthenedNotes = notes.Select((_, noteIndex) => LengthenedOrSame(song, notes, noteIndex, cutTicks[noteIndex], staccato, 0)).ToList();
        KeyOnNotesTouchedAnew(notes, lengthenedNotes);
        if (LegatoToggles.BindingOverLoop(song, notes) is not null || LegatoToggles.BindingOverLoop(song, lengthenedNotes) is not { } newBinding)
        {
            return lengthenedNotes;
        }

        var (lastNoteIndex, loopNoteIndex) = newBinding;
        if (LegatoToggles.IsBoundFromPrevious(song, notes, loopNoteIndex))
        {
            lengthenedNotes[lastNoteIndex] = LengthenedOrSame(song, notes, lastNoteIndex, cutTicks[lastNoteIndex], staccato, RestTicksKeepingLoopNoteKeyedOn);
        }
        else
        {
            lengthenedNotes[loopNoteIndex] = NoteDefaults.WithLegato(lengthenedNotes[loopNoteIndex], false);
        }

        return lengthenedNotes;
    }

    // Takes the legato off every note a lengthened note in front of it runs up to only now, which goes on keying on.
    private static void KeyOnNotesTouchedAnew(IReadOnlyList<Note> notes, List<Note> lengthenedNotes)
    {
        for (int noteIndex = 0; noteIndex + 1 < notes.Count; noteIndex++)
        {
            if (LegatoToggles.DoesBindNext(lengthenedNotes, noteIndex) && !LegatoToggles.DoesBindNext(notes, noteIndex))
            {
                lengthenedNotes[noteIndex + 1] = NoteDefaults.WithLegato(lengthenedNotes[noteIndex + 1], false);
            }
        }
    }

    // One of a channel's notes lengthened up to a number of ticks in front of the channel's next note or the song's end, given the tick it is cut at, or the note as it is where no tail of it is
    // heard: it has none, does not play, hands over to another note, runs past the song's end or has no ticks left to sound on for.
    private static Note LengthenedOrSame(Song song, IReadOnlyList<Note> notes, int noteIndex, int cutTick, ChangeMap staccato, int restTicks)
    {
        var note = notes[noteIndex];
        if (!HasTail(note) || !song.IsNotePlayable(note) || note.EndTick() > song.EndTick || LegatoToggles.DoesHandOver(song, notes, noteIndex))
        {
            return note;
        }

        int nextNoteTick = noteIndex + 1 < notes.Count ? Math.Min(notes[noteIndex + 1].StartTick, song.EndTick) : song.EndTick;
        bool isInLegatoRun = LegatoToggles.IsInRun(song, notes, noteIndex);
        return LengthenedUpTo(song, note, TailTickOf(note, cutTick, isInLegatoRun), isInLegatoRun, nextNoteTick - restTicks - note.StartTick, staccato);
    }

    // A note lengthened up to a number of ticks after its start with its tail taking over at one of them, or the note as it is where it would be keyed off by then. The last note of a legato
    // run is keyed off by a rest alone, which it is left one for.
    private static Note LengthenedUpTo(Song song, Note note, int tailTick, bool isInLegatoRun, int ticksToNextNote, ChangeMap staccato)
    {
        int lengthTicks = isInLegatoRun ? ticksToNextNote - SnesTiming.DefaultWaitTime : ticksToNextNote;
        if (lengthTicks <= tailTick)
        {
            return note;
        }

        // Counted over the length in one piece, a break at the tail's tick being what the tail itself would add.
        int keyOnTicks = isInLegatoRun ? lengthTicks : SnesTiming.KeyOnTicks(lengthTicks, SnesTiming.MaxGate, lengthTicks, SnesTiming.WaitTimesFrom(staccato, note.StartTick));
        return keyOnTicks > tailTick ? Lengthened(song, note, tailTick, note.LengthTicks, lengthTicks) : note;
    }

    // A copy of a song on the song's own instruments, which a voice sounding one is retuned by.
    private static Song CopyOnSameInstruments(Song song)
    {
        var copy = song.Copy();
        copy.SetInstruments(song.Instruments);
        return copy;
    }

    // The rows of a section as a note of a length plays them, up to a tick.
    private static ImmutableArray<TRow> RowsUpTo<TRow>(ImmutableArray<TRow> rows, int noteLengthTicks, int endTick) where TRow : struct, IOffsetRow<TRow>
    {
        return [.. AutoRows.PlayedOn(rows, noteLengthTicks).Where(row => row.OffsetTicks < endTick)];
    }

    // The rows of a volume or a pan as a note of a length plays them, up to a tick, a fade cut there keeping its slope and holding what it reached for the rest of the new length.
    private static ImmutableArray<NoteChainRegion<TState>> FadeRowsUpTo<TState>(
        NoteFadeLane<TState> lane, ImmutableArray<NoteChainRegion<TState>> rows, int noteLengthTicks, int endTick, int newLengthTicks)
        where TState : struct
    {
        var keptRows = RowsUpTo(rows, noteLengthTicks, endTick);
        if (keptRows is not [.., { Fades: true } lastRow])
        {
            return keptRows;
        }

        int fadeTicks = OffsetRows.LengthTicksAt(rows, keptRows.Length - 1, noteLengthTicks);
        int playedTicks = Math.Min(fadeTicks, endTick - lastRow.OffsetTicks);
        var playedRow = playedTicks < fadeTicks ? lane.WithFadeTo(lastRow, lane.ValueReached(lastRow, fadeTicks, playedTicks)) : lastRow;
        var rowsThrough = keptRows.SetItem(keptRows.Length - 1, playedRow);
        int fadeEndTick = lastRow.OffsetTicks + playedTicks;
        return fadeEndTick < newLengthTicks ? rowsThrough.Add(new NoteChainRegion<TState>(fadeEndTick, lane.WithValue(playedRow.State, lane.EndValueOf(playedRow)))) : rowsThrough;
    }
}
