using System.Text.Json.Nodes;

namespace SpcStudio.Model;

// Brings a song file written before pitch bends, vibratos and tremolos were rows up to date.
public static partial class SongFile
{
    // Gives every instrument and every note of the file the rows that play what its three chains did.
    private static void MoveDelayedStretchesOntoRows(JsonObject file)
    {
        foreach (var instrument in ObjectsUnder(file, nameof(SongDto.Instruments)))
        {
            DelayedStretchChains.MoveInstrumentOntoRows(instrument);
        }

        foreach (var note in ChannelEntriesOf(file).SelectMany(NoteEntriesOf))
        {
            DelayedStretchChains.MoveNoteOntoRows(note, SavedFileJson.FromNode<int?>(note[SavedFileJson.PropertyName(nameof(NoteDto.Length))]) ?? 0);
        }
    }
}
