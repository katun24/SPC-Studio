namespace SpcStudio.Model;

// One channel's legato, derived from its notes: where its $F4 $01 toggles fall and what state they leave the channel's bit in the driver's $0161 in.
public static class LegatoToggles
{
    // The ticks the channel writes a $F4 $01 at after its header, in order, a tick repeated where the gap needs two, and none at the loop marker.
    public static IEnumerable<int> ToggleTicks(Song song, int channel, int markerTick, HeldNoteShape shape)
    {
        foreach (int toggleTick in For(song, channel, shape).ToggleTicks)
        {
            if (toggleTick < song.EndTick && toggleTick != markerTick)
            {
                yield return toggleTick;
            }
        }
    }

    // Whether the note at an index hands over to the one after it: the next note's own flag, and that note starting where this one ends.
    public static bool DoesBindNext(IReadOnlyList<Note> notes, int noteIndex)
    {
        return noteIndex + 1 < notes.Count && notes[noteIndex + 1].IsLegato && notes[noteIndex + 1].StartTick == notes[noteIndex].EndTick();
    }

    // Whether the note before the one at an index plays and hands over to it, on the pass that reaches it from there rather than over the loop.
    public static bool IsBoundFromPrevious(Song song, IReadOnlyList<Note> notes, int noteIndex)
    {
        return noteIndex > 0 && DoesBindNext(notes, noteIndex - 1) && song.IsNotePlayable(notes[noteIndex - 1]);
    }

    // The note a channel's last note hands over to when the song loops, and that last note: the note at the loop point under its own flag, the last one
    // running up to the song's end and both playing, or null where every pass after the first starts on a key-on, a rest or a tie.
    public static (int LastNoteIndex, int LoopNoteIndex)? BindingOverLoop(Song song, IReadOnlyList<Note> notes)
    {
        if (!song.IsLooping || LoopNoteIndex(song, notes) is not int loopNoteIndex || !notes[loopNoteIndex].IsLegato)
        {
            return null;
        }

        return NoteRunningToSongEnd(song, notes) is int lastNoteIndex ? (lastNoteIndex, loopNoteIndex) : null;
    }

    // The index of the note the legato keeps sounding over the loop: a last note handing over to the note at the loop point, or one held or a single tick long,
    // carried on through a legato run that crosses the loop point, or null where there is neither.
    public static int? NoteSoundingOverLoop(Song song, IReadOnlyList<Note> notes)
    {
        if (BindingOverLoop(song, notes) is { } binding)
        {
            return binding.LastNoteIndex;
        }

        if (!IsRunAcrossLoopPoint(song, notes) || NoteRunningToSongEnd(song, notes) is not int lastNoteIndex)
        {
            return null;
        }

        bool isKeyedOnToItsEnd = notes[lastNoteIndex].IsHeld || notes[lastNoteIndex].LengthTicks <= 1;
        return isKeyedOnToItsEnd ? lastNoteIndex : null;
    }

    // The index of a channel's last note where a legato run crosses the loop point and that note keys off with no rest behind it, which leaves no place for
    // the toggle the later passes need, or null where there is no such note.
    public static int? LastNoteNeedingRest(Song song, IReadOnlyList<Note> notes)
    {
        if (!IsRunAcrossLoopPoint(song, notes) || NoteSoundingOverLoop(song, notes) is not null || NoteRunningToSongEnd(song, notes) is not int lastNoteIndex)
        {
            return null;
        }

        return IsBoundFromPrevious(song, notes, lastNoteIndex) ? null : lastNoteIndex;
    }

    // Whether the note at an index hands over to another, the one after it or the one at the loop point.
    public static bool DoesHandOver(Song song, IReadOnlyList<Note> notes, int noteIndex)
    {
        return DoesBindNext(notes, noteIndex) || BindingOverLoop(song, notes)?.LastNoteIndex == noteIndex;
    }

    // Whether the note at an index hands over to another or is handed over to, by the one before it or over the loop.
    public static bool IsInRun(Song song, IReadOnlyList<Note> notes, int noteIndex)
    {
        return DoesHandOver(song, notes, noteIndex) || IsBoundFromPrevious(song, notes, noteIndex) || BindingOverLoop(song, notes)?.LoopNoteIndex == noteIndex;
    }

    // Whether a note of a channel hands over to another or is handed over to, a note not in the channel being in no run.
    public static bool IsInRun(Song song, int channel, Note note)
    {
        var notes = song.Notes(channel);
        return IndexOfNoteStartingAt(notes, note.StartTick) is int noteIndex && IsInRun(song, notes, noteIndex);
    }

    // Whether a note of a stretch played over and over hands over to the one after it - the note panel's loop - the last to the first again, which starts directly after it.
    public static bool DoesBindNextInLoop(IReadOnlyList<Note> stretch, int noteIndex)
    {
        if (noteIndex + 1 < stretch.Count)
        {
            return DoesBindNext(stretch, noteIndex);
        }

        var lastNote = stretch[noteIndex];
        return DoesBindNext([lastNote, stretch[0] with { StartTick = lastNote.EndTick() }], 0);
    }

    // Whether the note before one of a stretch played over and over hands over to it, the first being handed over to by the last.
    public static bool IsBoundFromPreviousInLoop(IReadOnlyList<Note> stretch, int noteIndex)
    {
        return DoesBindNextInLoop(stretch, (noteIndex + stretch.Count - 1) % stretch.Count);
    }

    // Steps the driver's two bits a note at a time, writing the fewest toggles that leave every boundary as the note after it asked for, a note written whole
    // under the legato keying on through the key-on block wherever the bits would bind it.
    public static LegatoToggleList For(Song song, int channel, HeldNoteShape shape)
    {
        var notes = song.Notes(channel);
        var toggleTicks = new List<int>();
        if (notes.Count == 0)
        {
            return new(false, toggleTicks, new HoldCommandList(false, []), false);
        }

        var notesKeyingOnThroughBlock = new List<int>();
        var boundNotes = new List<int>();
        int? noteBoundOverLoop = BindingOverLoop(song, notes)?.LoopNoteIndex;
        int? noteSoundingOverLoop = NoteSoundingOverLoop(song, notes);

        // Whether a note that keys on needs the bit set: it hands over, it is written under the legato, it sounds on over the loop, or a later pass runs into it
        // over the loop.
        bool IsBitNeededAt(int noteIndex)
        {
            return DoesHandOver(song, notes, noteIndex) || noteSoundingOverLoop == noteIndex || noteBoundOverLoop == noteIndex || HoldToggles.IsWrittenAsLegato(song, notes, noteIndex, shape);
        }

        // Whether the header toggles $0161, this channel's bit, which is what the first note needs.
        bool doesHeaderToggle = IsBitNeededAt(0);

        bool isBitSet = doesHeaderToggle;

        // Whether $0162 says this voice has a note going.
        bool isNoteGoing = false;
        for (int noteIndex = 0; noteIndex < notes.Count; noteIndex++)
        {
            if (noteIndex > 0 && notes[noteIndex].StartTick > notes[noteIndex - 1].EndTick())
            {
                isNoteGoing = false;
            }

            bool isWrittenAsLegato = HoldToggles.IsWrittenAsLegato(song, notes, noteIndex, shape);
            bool isBoundFromPrevious = noteIndex > 0 && DoesBindNext(notes, noteIndex - 1);
            if (isBoundFromPrevious || noteBoundOverLoop == noteIndex)
            {
                boundNotes.Add(noteIndex);
            }

            if (!isBoundFromPrevious)
            {
                bool isBitNeeded = IsBitNeededAt(noteIndex);
                if (isBitSet != isBitNeeded)
                {
                    toggleTicks.Add(notes[noteIndex].StartTick);
                    isBitSet = isBitNeeded;
                    isNoteGoing = false;
                }
                else if (isBitSet && isNoteGoing && isWrittenAsLegato)
                {
                    notesKeyingOnThroughBlock.Add(noteIndex);
                }
                else if (isBitSet && isNoteGoing)
                {
                    toggleTicks.Add(notes[noteIndex].StartTick);
                    toggleTicks.Add(notes[noteIndex].StartTick);
                    isNoteGoing = false;
                }
            }

            isNoteGoing = true;
        }

        var keyOnArms = KeyOnArms(notes, notesKeyingOnThroughBlock, boundNotes, HoldToggles.For(song, channel, shape));
        return WithLoopNoteAsFlagged(song, notes, new(doesHeaderToggle, toggleTicks, keyOnArms, false));
    }

    // A channel's toggles with what its first note at or after the loop point needs to key on or run on as its own flag says on every pass, no toggle at
    // the loop marker being able to serve the first pass and the later ones alike.
    private static LegatoToggleList WithLoopNoteAsFlagged(Song song, IReadOnlyList<Note> notes, LegatoToggleList derived)
    {
        if (!song.IsLooping || BindingOverLoop(song, notes) is not null)
        {
            return derived;
        }

        int lastTick = song.EndTick - 1;
        bool isBitSetAtEnd = derived.IsBitSetAt(lastTick);
        if (IsRunAcrossLoopPoint(song, notes))
        {
            bool needsToggleAtEnd = !isBitSetAtEnd && NoteRunningToSongEnd(song, notes) is null;
            return needsToggleAtEnd ? derived with { ToggleTicks = [.. derived.ToggleTicks.Append(LastRestStartTick(song, notes)).Order()] } : derived;
        }

        if (LoopNoteIndex(song, notes) is not int loopNoteIndex)
        {
            return derived;
        }

        bool isRunIntoOnFirstPass = derived.IsBitSetAt(song.LoopTick - 1) && loopNoteIndex > 0 && song.IsNotePlayable(notes[loopNoteIndex - 1])
            && notes[loopNoteIndex - 1].EndTick() == song.LoopTick;
        bool wouldRunOn = isBitSetAtEnd && derived.IsBitSetAt(song.LoopTick) && (isRunIntoOnFirstPass || NoteRunningToSongEnd(song, notes) is not null);
        return derived with { DoesLoopNoteTakePair = wouldRunOn };
    }

    // Whether a note sounding up to the loop point or across it hands over to the next one inside the song, on the pass that reaches it from the song's start.
    private static bool IsRunAcrossLoopPoint(Song song, IReadOnlyList<Note> notes)
    {
        int nextNoteIndex = SortedSearch.CountLeading(notes, note => note.EndTick() < song.LoopTick) + 1;
        return song.IsLooping && nextNoteIndex < notes.Count && notes[nextNoteIndex - 1].StartTick < song.LoopTick && notes[nextNoteIndex].StartTick < song.EndTick
            && song.IsNotePlayable(notes[nextNoteIndex]) && IsBoundFromPrevious(song, notes, nextNoteIndex);
    }

    // The index of the note starting at a tick, or null where none does.
    private static int? IndexOfNoteStartingAt(IReadOnlyList<Note> notes, int tick)
    {
        int noteIndex = SortedSearch.CountLeading(notes, note => note.StartTick < tick);
        return noteIndex < notes.Count && notes[noteIndex].StartTick == tick ? noteIndex : null;
    }

    // The index of the note that plays from the loop point, or null where none starts there.
    private static int? LoopNoteIndex(Song song, IReadOnlyList<Note> notes)
    {
        return IndexOfNoteStartingAt(notes, song.LoopTick) is int noteIndex && song.IsNotePlayable(notes[noteIndex]) ? noteIndex : null;
    }

    // The index of the note that plays right up to the song's end, or null where a rest ends the channel.
    private static int? NoteRunningToSongEnd(Song song, IReadOnlyList<Note> notes)
    {
        int lastNoteIndex = LastNoteIndex(song, notes);
        return lastNoteIndex >= 0 && notes[lastNoteIndex].EndTick() >= song.EndTick && song.IsNotePlayable(notes[lastNoteIndex]) ? lastNoteIndex : null;
    }

    // The index of the last note starting inside the song, or a negative one where none does.
    private static int LastNoteIndex(Song song, IReadOnlyList<Note> notes)
    {
        return SortedSearch.CountLeading(notes, note => note.StartTick < song.EndTick) - 1;
    }

    // Where the rest a channel ends in starts, a note that does not play being written as one.
    private static int LastRestStartTick(Song song, IReadOnlyList<Note> notes)
    {
        var lastNote = notes[LastNoteIndex(song, notes)];
        return song.IsNotePlayable(lastNote) ? lastNote.EndTick() : lastNote.StartTick;
    }

    // The key-on block's arms and clears: armed in front of the first note of each stretch keying on through it and cleared behind the last, a bound
    // note ending a stretch, and armed again behind every clear of the key-off block inside one, which clears both slots.
    private static HoldCommandList KeyOnArms(IReadOnlyList<Note> notes, List<int> notesKeyingOnThroughBlock, List<int> boundNotes, HoldCommandList holdCommands)
    {
        var stretches = new List<(int ArmTick, int ClearTick)>();

        for (int stretchStart = 0; stretchStart < notesKeyingOnThroughBlock.Count;)
        {
            int stretchEnd = stretchStart;
            while (stretchEnd + 1 < notesKeyingOnThroughBlock.Count
                   && !boundNotes.Any(bound => bound > notesKeyingOnThroughBlock[stretchEnd] && bound < notesKeyingOnThroughBlock[stretchEnd + 1]))
            {
                stretchEnd++;
            }

            stretches.Add((notes[notesKeyingOnThroughBlock[stretchStart]].StartTick, notes[notesKeyingOnThroughBlock[stretchEnd]].EndTick()));
            stretchStart = stretchEnd + 1;
        }

        return HoldCommandList.ForStretches(stretches, [.. holdCommands.ArmAndClearTicks.Where(command => !command.Arms).Select(command => command.Tick)]);
    }
}
