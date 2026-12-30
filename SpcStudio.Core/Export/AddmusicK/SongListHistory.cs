using SpcStudio.Model;

namespace SpcStudio.Export;

// The song list window's own undo and redo stacks, apart from every other window's: each state is both of its tables and the ROM.
public sealed class SongListHistory(SongListAndRom state) : UndoHistory<SongListAndRom>(state)
{
    private SongListState _savedTables = state.Tables;

    // The tables the current state holds.
    public SongListState Tables
    {
        get
        {
            return Current.Tables;
        }
    }

    // Whether the tables differ from the list as last read or saved, the ROM being no part of the list's file.
    public bool IsListModified
    {
        get
        {
            return !Current.Tables.HoldsSameStateAs(_savedTables);
        }
    }

    // Starts again from a list just read: nothing to undo or redo, and nothing to save.
    public void Reset(SongListAndRom state)
    {
        ResetTo(state);
        _savedTables = state.Tables;
    }

    // Records that the tables have just been written to the list's file.
    public void MarkListSaved()
    {
        _savedTables = Current.Tables;
    }

    // Takes the tables as an edit left them as an undo step of their own; false where nothing changed.
    public bool Record(SongListState newTables)
    {
        return RecordState(Current with { Tables = newTables }, Current, null);
    }

    // Takes a ROM chosen as an undo step of its own; false where it is the ROM already held.
    public bool RecordRom(string? romPath)
    {
        return RecordState(Current with { RomPath = romPath }, Current, null);
    }
}
