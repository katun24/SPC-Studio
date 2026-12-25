using SpcStudio.Model;

namespace SpcStudio.Import;

// The importer's toggles: the light staccato lane and each note's legato.
public static partial class MmlImporter
{
    // The song's light staccato as the lane's units, each pair of $F4 $02s opening and closing one and a unit still open at the song's end closing there.
    private static void ApplyStaccato(Song song, List<MmlStaccato> toggles, int songEnd)
    {
        int? openUnitStartTick = null;
        var units = new List<StaccatoUnit>();
        foreach (var tickToggles in toggles.GroupBy(toggle => toggle.Tick).OrderBy(tickGroup => tickGroup.Key))
        {
            if (tickToggles.Count() % 2 == 0)
            {
                continue;
            }

            if (openUnitStartTick is not int unitStartTick)
            {
                openUnitStartTick = tickToggles.Key;
                continue;
            }

            if (tickToggles.Key > unitStartTick)
            {
                units.Add(new StaccatoUnit(unitStartTick, tickToggles.Key - unitStartTick));
            }

            openUnitStartTick = null;
        }

        if (openUnitStartTick is int lastUnitStartTick && songEnd > lastUnitStartTick)
        {
            units.Add(new StaccatoUnit(lastUnitStartTick, songEnd - lastUnitStartTick));
        }

        song.SetStaccatoUnits(units);
    }

    // One channel's legato onto its notes: each note bound from the one before it is flagged, unless that one was dropped, and that one's tick is recorded.
    private static void ApplyLegato(Song song, MmlChannel channel, HashSet<int> dropped, HashSet<int> handingNoteTicks)
    {
        var notes = channel.Events.OfType<MmlNote>().ToList();
        if (notes.Count == 0)
        {
            return;
        }

        var isBound = LegatoBoundNotes(channel);
        for (int noteIndex = 1; noteIndex < notes.Count; noteIndex++)
        {
            int previousTick = notes[noteIndex - 1].Tick;
            if (!isBound[noteIndex] || dropped.Contains(previousTick))
            {
                continue;
            }

            song.SetNoteLegato(channel.Number, notes[noteIndex].Tick, true);
            handingNoteTicks.Add(previousTick);
        }
    }

    // One channel's legato over the loop onto its note at the loop point, flagged where every pass after the first runs into it from the song's last note
    // and not where they key it on, whichever the first pass does.
    private static void ApplyLegatoOverLoop(Song song, int channel, LegatoOverLoop overLoop, HashSet<int> dropped, HashSet<int> handingNoteTicks)
    {
        if (dropped.Contains(overLoop.LoopNoteTick) || dropped.Contains(overLoop.LastNoteTick))
        {
            return;
        }

        song.SetNoteLegato(channel, overLoop.LoopNoteTick, overLoop.IsBound);
        if (overLoop.IsBound)
        {
            handingNoteTicks.Add(overLoop.LastNoteTick);
        }
    }

    // Which of a channel's notes, in the order they are written, the legato binds into from the note in front.
    private static bool[] LegatoBoundNotes(MmlChannel channel)
    {
        return LegatoBits.WalkNotes([.. channel.Events.OfType<MmlNote>().Select(note => (note.Tick, note.EndTick))], LegatoBits.ToggleTicks(channel.Events)).IsBound;
    }
}
