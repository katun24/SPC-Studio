using SpcStudio.Model;

namespace SpcStudio.Export;

// A step of the song list window's history: the list's two tables and the ROM Insert Songs Into ROM patches, null where none is chosen.
public sealed record SongListAndRom(SongListState Tables, string? RomPath) : IUndoState<SongListAndRom>
{
    // Whether the two hold the same tables and the same ROM.
    public bool HoldsSameStateAs(SongListAndRom other)
    {
        return Tables.HoldsSameStateAs(other.Tables) && RomPath == other.RomPath;
    }
}
