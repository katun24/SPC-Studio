using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Import;

// The importer's rows counted back from a note's end: what a type 2 or 5 remote block changed inside a note, held as rows behind the note's auto row.
public static partial class MmlImporter
{
    // Moves what each block of a channel changed on the channel volume and pan lanes onto the note it ran in.
    private static void MoveFiredLaneChangesOntoNotes(Song song, int channel, List<MmlBeforeKeyOffFire> fires)
    {
        foreach (var fire in fires)
        {
            MoveFiredLaneChangeOntoNote(song, channel, NoteVolume.Lane, fire.Tick);
            MoveFiredLaneChangeOntoNote(song, channel, NotePan.Lane, fire.Tick);
        }
    }

    // Moves what one block changed on a lane onto the note it ran in, counted back from the note's end.
    private static void MoveFiredLaneChangeOntoNote<TState>(Song song, int channel, NoteFadeLane<TState> lane, int fireTick) where TState : struct
    {
        if (LaneUnits.UnitCovering(song.Notes(channel), fireTick) is { } note)
        {
            LaneChangesOntoNotes.MoveOntoNote(song, channel, lane, note, fireTick, laneRows => AutoRows.CountedBackFrom(laneRows, fireTick - note.StartTick, note.LengthTicks));
        }
    }

    // Counts back from the note's end every envelope, amplify, vibrato and tremolo row a block of a channel's put on the note it ran in.
    private static void CountFiredRowsFromNoteEnds(Song song, int channel, List<MmlBeforeKeyOffFire> fires)
    {
        foreach (var fire in fires)
        {
            if (LaneUnits.UnitCovering(song.Notes(channel), fire.Tick) is not { } note)
            {
                continue;
            }

            CountRowsFromNoteEnd(channel, note, fire.Tick, note.Envelopes, song.SetNoteEnvelopes);
            CountRowsFromNoteEnd(channel, note, fire.Tick, note.Amplifies, song.SetNoteAmplifies);
            if (fire.BlockEvents.Any(blockEvent => blockEvent is MmlVibrato or MmlVibratoFade))
            {
                CountRowsFromNoteEnd(channel, note, fire.Tick, note.VibratoRows, song.SetNoteVibratoRows);
            }

            if (fire.BlockEvents.Any(blockEvent => blockEvent is MmlTremolo))
            {
                CountRowsFromNoteEnd(channel, note, fire.Tick, note.TremoloRows, song.SetNoteTremoloRows);
            }
        }
    }

    // Puts one section's rows back on a note with every row from a tick on counted back from the note's end, where it has one there.
    private static void CountRowsFromNoteEnd<TRow>(int channel, Note note, int fromTick, ImmutableArray<TRow> rows, Func<int, int, ImmutableArray<TRow>, Note?> setRows)
        where TRow : struct, IOffsetRow<TRow>
    {
        int fromOffsetTicks = fromTick - note.StartTick;
        if (rows.Any(row => row.OffsetTicks >= fromOffsetTicks))
        {
            setRows(channel, note.StartTick, AutoRows.CountedBackFrom(rows, fromOffsetTicks, note.LengthTicks));
        }
    }
}
