using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Import;

// Gives each instrument of an imported song the values its notes share, the notes playing one then taking it from the instrument: the q's two halves,
// the fine tune, the legato and hold flags, the bend, vibrato and tremolo chains, the envelope and the amplify, the channel volume and pan rows the notes
// hold of their own, and on a transcription the channel volume the lane plays.
public static class SharedNoteValues
{
    // Moves every value more than half of each instrument's notes play onto the instrument, the channel volume and pan rows the notes hold of their own included.
    public static void MoveMajorityValuesOntoInstruments(Song song)
    {
        foreach (var (instrument, notes) in MoveValuesOntoInstruments(song, MajorityFloorCount))
        {
            int floorCount = MajorityFloorCount(notes.Count);
            MoveSharedLaneRows(song, instrument, notes, floorCount, NoteVolume.Lane, OwnLaneRows(NoteVolume.Lane, notes));
            MoveSharedLaneRows(song, instrument, notes, floorCount, NotePan.Lane, OwnLaneRows(NotePan.Lane, notes));
        }
    }

    // Moves every value each instrument's notes play most often onto the instrument however few of them play it, the channel volume they play and the
    // pan rows they hold of their own included.
    public static void MoveMostPlayedValuesOntoInstruments(Song song)
    {
        foreach (var (instrument, notes) in MoveValuesOntoInstruments(song, MostPlayedFloorCount))
        {
            int floorCount = MostPlayedFloorCount(notes.Count);
            var ownVolumeRows = OwnLaneRows(NoteVolume.Lane, notes);
            var playedVolumeRows = LaneVolumeRows(song, notes).Zip(ownVolumeRows, (laneRows, ownRows) => ownRows ?? laneRows).ToList();
            MoveSharedLaneRows(song, instrument, notes, floorCount, NoteVolume.Lane, playedVolumeRows);
            MoveSharedLaneRows(song, instrument, notes, floorCount, NotePan.Lane, OwnLaneRows(NotePan.Lane, notes));
        }
    }

    // Moves every value each instrument's notes share past a floor onto the instrument, and returns every instrument that plays a note with its notes.
    private static List<(Instrument Instrument, List<(int Channel, Note Note)> Notes)> MoveValuesOntoInstruments(Song song, Func<int, int> floorCountOf)
    {
        var instrumentsWithNotes = InstrumentsWithNotes(song);
        foreach (var (instrument, notes) in instrumentsWithNotes)
        {
            MoveSharedNoteDefaults(song, instrument, notes, floorCountOf(notes.Count));
        }

        return instrumentsWithNotes;
    }

    // How many of an instrument's notes a value must be played by more than to move onto it, as more than half.
    private static int MajorityFloorCount(int noteCount)
    {
        return noteCount / 2;
    }

    // How many of an instrument's notes a value must be played by more than to move onto it, as any at all.
    private static int MostPlayedFloorCount(int noteCount)
    {
        return 0;
    }

    // Every instrument that plays a note, in the song's order, each with its notes and their channels.
    private static List<(Instrument Instrument, List<(int Channel, Note Note)> Notes)> InstrumentsWithNotes(Song song)
    {
        var notesByInstrument = new Dictionary<int, List<(int Channel, Note Note)>>();
        for (int channel = 0; channel < song.ChannelCount; channel++)
        {
            foreach (var note in song.Notes(channel))
            {
                if (song.InstrumentOf(note) is null)
                {
                    continue;
                }

                if (!notesByInstrument.TryGetValue(note.InstrumentId, out var notes))
                {
                    notes = [];
                    notesByInstrument[note.InstrumentId] = notes;
                }

                notes.Add((channel, note));
            }
        }

        return [.. song.Instruments.Where(instrument => notesByInstrument.ContainsKey(instrument.Id)).Select(instrument => (instrument, notesByInstrument[instrument.Id]))];
    }

    // Gives the instrument each value the most of its notes would play from it, past a floor, then puts every note that plays the same from it onto its rung.
    private static void MoveSharedNoteDefaults(Song song, Instrument instrument, IReadOnlyList<(int Channel, Note Note)> notes, int floorCount)
    {
        var sharedValues = new List<NoteDefault>();
        foreach (var value in Enum.GetValues<NoteDefault>())
        {
            if (MostSharedNote(instrument, notes, value, floorCount) is not { } sharingNote)
            {
                continue;
            }

            NoteDefaults.CopyOntoInstrument(instrument, sharingNote, value);
            sharedValues.Add(value);
        }

        foreach (var (channel, note) in notes)
        {
            foreach (var value in sharedValues)
            {
                if (NoteDefaults.PlaysSameFromInstrument(note, value, instrument))
                {
                    song.SetNoteSource(channel, note.StartTick, value, NoteSource.Instrument);
                }
            }
        }
    }

    // The note whose value the most of the instrument's notes would play unchanged from the instrument, where that is more of them than a floor, or null.
    private static Note? MostSharedNote(Instrument instrument, IReadOnlyList<(int Channel, Note Note)> notes, NoteDefault value, int floorCount)
    {
        var trialInstrument = instrument.Clone();
        var oneNotePerValueMostHeldFirst = MostHeld.DistinctByCount(notes.Select(channelNote => channelNote.Note), (first, second) => NoteDefaults.HasSameValue(first, second, value))
            .Select(distinctValue => distinctValue.Item)
            .Where(candidateNote => NoteDefaults.CanCopyOntoInstrument(instrument, candidateNote, value));
        return MostShared(oneNotePerValueMostHeldFirst, notes.Count, floorCount, candidateNote =>
        {
            NoteDefaults.CopyOntoInstrument(trialInstrument, candidateNote, value);
            return noteIndex => NoteDefaults.PlaysSameFromInstrument(notes[noteIndex].Note, value, trialInstrument);
        });
    }

    // The candidate the most entries share, where that is more of them than a floor, or null: tried in the order given, a later one replacing the best
    // only by beating it, each readied once and then asked whether each entry shares it.
    private static T? MostShared<T>(IEnumerable<T> candidates, int entryCount, int floorCount, Func<T, Func<int, bool>> sharingTestFor) where T : struct
    {
        T? bestCandidate = null;
        int bestSharingCount = floorCount;
        foreach (var candidate in candidates)
        {
            int sharingCount = SharingCountAbove(entryCount, bestSharingCount, sharingTestFor(candidate));
            if (sharingCount > bestSharingCount)
            {
                bestSharingCount = sharingCount;
                bestCandidate = candidate;
            }
        }

        return bestCandidate;
    }

    // How many of the entries share a candidate, counting stopped once the count can no longer pass the floor.
    private static int SharingCountAbove(int entryCount, int floorCount, Func<int, bool> doesEntryShare)
    {
        int sharingCount = 0;
        for (int entryIndex = 0; entryIndex < entryCount; entryIndex++)
        {
            if (sharingCount + entryCount - entryIndex <= floorCount)
            {
                break;
            }

            if (doesEntryShare(entryIndex))
            {
                sharingCount++;
            }
        }

        return sharingCount;
    }

    // Gives the instrument the rows the most of its notes play on a lane, past a floor, given the rows each note plays there or none, then puts every
    // note playing them onto the instrument's rung.
    private static void MoveSharedLaneRows<TState>(
        Song song, Instrument instrument, IReadOnlyList<(int Channel, Note Note)> notes, int floorCount, NoteFadeLane<TState> lane,
        IReadOnlyList<ImmutableArray<NoteChainRegion<TState>>?> rowsOfEach) where TState : struct
    {
        // Each distinct run of rows the notes play on the lane, the most played first.
        var candidateRows = MostHeld.DistinctByCount(rowsOfEach.OfType<ImmutableArray<NoteChainRegion<TState>>>(), (first, second) => first.SequenceEqual(second))
            .Select(distinctRows => distinctRows.Item);
        var mostSharedRows = MostShared(candidateRows, notes.Count, floorCount, candidate => noteIndex => DoesPlaySameRows(rowsOfEach[noteIndex], candidate, notes[noteIndex].Note));
        if (mostSharedRows is not { } sharedRows)
        {
            return;
        }

        lane.SetInstrumentRows(instrument, sharedRows);
        for (int noteIndex = 0; noteIndex < notes.Count; noteIndex++)
        {
            if (DoesPlaySameRows(rowsOfEach[noteIndex], sharedRows, notes[noteIndex].Note))
            {
                lane.SetSource(song, notes[noteIndex].Channel, notes[noteIndex].Note, LaneSource.Instrument);
            }
        }
    }

    // The rows each note holds of its own on a lane, or none where it holds none.
    private static List<ImmutableArray<NoteChainRegion<TState>>?> OwnLaneRows<TState>(NoteFadeLane<TState> lane, IReadOnlyList<(int Channel, Note Note)> notes)
        where TState : struct
    {
        return [.. notes.Select(channelNote => lane.SourceOf(channelNote.Note) == LaneSource.Note ? lane.OwnChainOf(channelNote.Note) : (ImmutableArray<NoteChainRegion<TState>>?)null)];
    }

    // The channel volume each note plays over the lane alone, as rows counted from its start, or none where it holds a volume of its own or the lane ramps across it.
    private static List<ImmutableArray<NoteChainRegion<int>>?> LaneVolumeRows(Song song, IReadOnlyList<(int Channel, Note Note)> notes)
    {
        var shapes = new List<ImmutableArray<NoteChainRegion<int>>?>(new ImmutableArray<NoteChainRegion<int>>?[notes.Count]);
        foreach (var channelEntries in notes.Select((channelNote, noteIndex) => (channelNote, noteIndex)).GroupBy(entry => entry.channelNote.Channel))
        {
            var entries = channelEntries.ToList();
            var laneShapes = NoteVolume.Lane.LaneStepsAcross(song, channelEntries.Key, [.. entries.Select(entry => entry.channelNote.Note)]);
            for (int entryIndex = 0; entryIndex < entries.Count; entryIndex++)
            {
                bool isOnLane = entries[entryIndex].channelNote.Note.VolumeSource == LaneSource.None;
                shapes[entries[entryIndex].noteIndex] = isOnLane ? laneShapes[entryIndex] : null;
            }
        }

        return shapes;
    }

    // Whether a note plays the same from rows of its own as it does from an instrument's, each as a note of its length plays them.
    private static bool DoesPlaySameRows<TState>(ImmutableArray<NoteChainRegion<TState>>? ownRows, ImmutableArray<NoteChainRegion<TState>> instrumentRows, Note note)
        where TState : struct
    {
        return ownRows is { } rows && AutoRows.PlayedOn(rows, note.LengthTicks).SequenceEqual(AutoRows.PlayedOn(instrumentRows, note.LengthTicks));
    }
}
