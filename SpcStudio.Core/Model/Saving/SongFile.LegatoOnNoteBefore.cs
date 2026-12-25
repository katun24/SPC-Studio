using System.Text.Json.Nodes;

namespace SpcStudio.Model;

// The song file's conversion of the legato, which a note once held for the note after it, moved onto the note that does not key on.
public static partial class SongFile
{
    // Gives each note of the file the legato the note in front of it held for it.
    private static void MoveLegatoOntoNextNotes(JsonObject file)
    {
        var isLegatoById = InstrumentEntriesOf<LegatoOnNoteBeforeInstrumentDto>(file).ToDictionary(instrument => instrument.Id, instrument => instrument.Legato);
        foreach (var channel in ChannelEntriesOf(file))
        {
            MoveChannelLegatoOntoNextNotes(channel, isLegatoById);
        }
    }

    // Gives each note of one channel its own legato: whether the note ending where it starts handed over to it. A note following its instrument goes on
    // following it where that gives the same answer or where no note ends where it starts, the legato of such a note reaching nothing.
    private static void MoveChannelLegatoOntoNextNotes(JsonObject channel, Dictionary<int, bool> isLegatoById)
    {
        var notes = NoteEntriesOf(channel)
            .Select(entry => (Entry: entry, Note: SavedFileJson.FromNode<LegatoOnNoteBeforeNoteDto>(entry)!))
            .OrderBy(note => note.Note.Start)
            .ToList();
        for (int noteIndex = 0; noteIndex < notes.Count; noteIndex++)
        {
            var (entry, note) = notes[noteIndex];
            var previousNote = noteIndex > 0 ? notes[noteIndex - 1].Note : null;
            bool isRightBehindPrevious = previousNote is not null && previousNote.Start + previousNote.Length == note.Start;
            bool isBoundFromPrevious = isRightBehindPrevious && IsLegatoOf(previousNote!, isLegatoById);
            bool canFollowInstrument = !isRightBehindPrevious || isLegatoById.GetValueOrDefault(note.Instrument) == isBoundFromPrevious;
            if (note.LegatoSource == NoteSource.Instrument && canFollowInstrument)
            {
                continue;
            }

            entry[SavedFileJson.PropertyName(nameof(NoteDto.LegatoSource))] = SavedFileJson.ToNode(NoteSource.Note);
            entry[SavedFileJson.PropertyName(nameof(NoteDto.Legato))] = isBoundFromPrevious;
        }
    }

    // Whether a note handed over to the next one: its instrument's legato where it followed its instrument, and its own where it did not.
    private static bool IsLegatoOf(LegatoOnNoteBeforeNoteDto note, Dictionary<int, bool> isLegatoById)
    {
        return note.LegatoSource == NoteSource.Instrument ? isLegatoById.GetValueOrDefault(note.Instrument) : note.Legato;
    }

    // An instrument of a file whose notes held the legato for the note after them, as far as its legato goes.
    private sealed class LegatoOnNoteBeforeInstrumentDto
    {
        public int Id { get; set; }
        public bool Legato { get; set; }
    }

    // A note of such a file, as far as its legato goes: where it is, its instrument, and its own legato and which of two rungs it stood on.
    private sealed class LegatoOnNoteBeforeNoteDto
    {
        public int Start { get; set; }
        public int Length { get; set; }
        public int Instrument { get; set; }
        public bool Legato { get; set; }
        public NoteSource LegatoSource { get; set; }
    }
}
