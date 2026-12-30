namespace SpcStudio.Model;

// What every lane a note can stand over on three rungs shares, whatever the lane holds: finding the note as the song holds it, and the notes that override, in order.
public static class NoteRungs
{
    public const int NeverReleasedTick = int.MaxValue;

    // The note as the song holds it now, found by its channel and start tick, or the one handed in where a drag holds it or the song has no such note.
    public static Note LiveNote(Song song, int channel, Note note)
    {
        if (song.IsLifted(note))
        {
            return note;
        }

        foreach (var heldNote in song.Notes(channel))
        {
            if (heldNote.StartTick == note.StartTick)
            {
                return heldNote;
            }
        }

        return note;
    }

    // The notes of a channel whose rung resolves to a value, in start order and never overlapping, each with what it resolved to.
    public static List<(Note Note, T Value)> OverridingNotes<T>(Song song, int channel, IReadOnlyList<Note>? notes, Func<Note, T?> resolve)
        where T : struct
    {
        return [.. OverridingNotes(song, channel, notes, resolve, value => value.HasValue).Select(overriding => (overriding.Note, overriding.Value!.Value))];
    }

    // The notes of a channel whose resolved value overrides the lane, in start order and never overlapping, each with what it resolved to.
    public static List<(Note Note, T Value)> OverridingNotes<T>(Song song, int channel, IReadOnlyList<Note>? notes, Func<Note, T> resolve, Func<T, bool> doesOverride)
    {
        var overridingNotes = new List<(Note Note, T Value)>();
        foreach (var note in notes ?? song.Notes(channel))
        {
            var value = resolve(note);
            if (doesOverride(value))
            {
                overridingNotes.Add((note, value));
            }
        }

        return OrderedWithoutOverlap(overridingNotes);
    }

    // A reader of the tick a note's value is held until through the rest behind it: the start of the channel's next note, or never where none follows.
    public static Func<Note, int> HeldUntilNextNote(Song song, int channel, IReadOnlyList<Note>? notes)
    {
        int[] noteStartTicks = [.. (notes ?? song.Notes(channel)).Select(note => note.StartTick).Order()];
        return note =>
        {
            int startsBeforeNoteEndCount = SortedSearch.CountLeading(noteStartTicks, startTick => startTick < note.EndTick());
            return startsBeforeNoteEndCount < noteStartTicks.Length ? noteStartTicks[startsBeforeNoteEndCount] : NeverReleasedTick;
        };
    }

    // Moves a lane's next-divider index past the stretch a note's value is in force over, handing on each divider before the stretch's start and skipping
    // each one inside the stretch, and answers the index of the first divider at or after the stretch's end.
    public static int LaneDividerIndexPastNote<TDivider>(
        IReadOnlyList<TDivider> laneDividers, int nextLaneDividerIndex, int valueStartTick, int valueEndTick, Action<TDivider> passLaneDivider)
        where TDivider : ILaneChange
    {
        while (nextLaneDividerIndex < laneDividers.Count && laneDividers[nextLaneDividerIndex].Tick < valueStartTick)
        {
            passLaneDivider(laneDividers[nextLaneDividerIndex++]);
        }

        while (nextLaneDividerIndex < laneDividers.Count && laneDividers[nextLaneDividerIndex].Tick < valueEndTick)
        {
            nextLaneDividerIndex++;
        }

        return nextLaneDividerIndex;
    }

    // The notes sorted by start, with each one starting inside the note before it dropped.
    private static List<(Note Note, T Value)> OrderedWithoutOverlap<T>(List<(Note Note, T Value)> overridingNotes)
    {
        overridingNotes.Sort((first, second) => first.Note.StartTick.CompareTo(second.Note.StartTick));
        var keptNotes = new List<(Note, T)>(overridingNotes.Count);
        int lastKeptEndTick = int.MinValue;
        foreach (var overridingNote in overridingNotes)
        {
            if (overridingNote.Note.StartTick < lastKeptEndTick)
            {
                continue;
            }

            keptNotes.Add(overridingNote);
            lastKeptEndTick = overridingNote.Note.EndTick();
        }

        return keptNotes;
    }
}
