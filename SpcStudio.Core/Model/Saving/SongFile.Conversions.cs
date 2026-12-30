using System.Text.Json.Nodes;

namespace SpcStudio.Model;

// The parts of a song file's JSON the conversions of older versions all work on.
public static partial class SongFile
{
    // The file's instruments, each read as far as the conversion asking needs.
    private static List<TInstrument> InstrumentEntriesOf<TInstrument>(JsonObject file)
    {
        return SavedFileJson.FromNode<List<TInstrument>>(file[SavedFileJson.PropertyName(nameof(SongDto.Instruments))]) ?? [];
    }

    // The file's channels in their own order, none where it holds none.
    private static IEnumerable<JsonObject> ChannelEntriesOf(JsonObject file)
    {
        return ObjectsUnder(file, nameof(SongDto.Channels));
    }

    // A channel's notes in the order the file holds them, none where it holds none.
    private static IEnumerable<JsonObject> NoteEntriesOf(JsonObject channel)
    {
        return ObjectsUnder(channel, nameof(ChannelDto.Notes));
    }

    // The objects in the list an object holds under a property, none where it holds no list there.
    private static IEnumerable<JsonObject> ObjectsUnder(JsonObject parent, string propertyName)
    {
        return parent[SavedFileJson.PropertyName(propertyName)] is JsonArray entries ? entries.OfType<JsonObject>() : [];
    }
}
