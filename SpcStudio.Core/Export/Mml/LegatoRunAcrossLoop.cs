using SpcStudio.Audio;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Readies a song for the export where a legato run goes on across its loop point: no toggle can be written at the loop marker without breaking the run,
// so the channel has to end in a rest, which is where the toggle goes instead.
public static class LegatoRunAcrossLoop
{
    // The song itself, or a copy of it with the last note of each channel that needs it ended where it keys off, a rest following it up to the song's end.
    public static Song WithRestsAtEnd(Song song, MmlExportOptions options)
    {
        var soundingNotes = new List<(int Channel, Note Note)>();
        for (int channel = 0; channel < Song.DriverChannelCount; channel++)
        {
            if (SoundingLastNote(song, options, channel) is { } note)
            {
                soundingNotes.Add((channel, note));
            }
        }

        if (soundingNotes.Count == 0)
        {
            return song;
        }

        var ended = song.Copy();
        foreach (var (channel, note) in soundingNotes)
        {
            ended.SetChannelNotes(channel, [.. song.Notes(channel).Where(other => other.StartTick < note.StartTick), note]);
        }

        return ended;
    }

    // A channel's last note cut to the ticks it sounds for and held through them, or null where the channel needs no rest at its end or the note is
    // too short to leave room for one.
    private static Note? SoundingLastNote(Song song, MmlExportOptions options, int channel)
    {
        var notes = song.NotesInsideSong(channel).ToList();
        if (LegatoToggles.LastNoteNeedingRest(song, notes) is not int lastNoteIndex)
        {
            return null;
        }

        var lastNote = notes[lastNoteIndex];
        int soundingTicks = SequenceBuilder.KeyOnTicks(song, options, channel, lastNote);
        if (soundingTicks <= 0 || soundingTicks >= lastNote.LengthTicks)
        {
            return null;
        }

        return lastNote.CutToSpan(lastNote.StartTick, soundingTicks) with { IsHeld = true };
    }
}
