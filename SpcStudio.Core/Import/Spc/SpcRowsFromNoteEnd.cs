using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Import;

// Finds which changes inside a transcription's notes were timed from the note's end rather than from its start, by which of the two more of an instrument's notes agree on, and writes those as
// rows counted back from the end.
public static class SpcRowsFromNoteEnd
{
    private const int MaxTicksApart = 1;
    private const int MinLengthsApartTicks = 2 * MaxTicksApart + 1;
    private const int MinDifferentLengths = 2;
    private const int MaxTicksBetweenLaneSteps = 6;
    private const int NoStepsTicks = 0;

    // Counts back from the note's end every row the notes of its instrument agree on timing from there, given the notes whose end was heard, each note that gets one written as long as it sounded.
    public static void CountBack(Song song, IReadOnlyList<SpcHeardNote> heardNotes)
    {
        var endedNotes = heardNotes.Select(heardNote => new EndedNote(LaneUnits.UnitCovering(song.Notes(heardNote.Channel), heardNote.StartTick).GetValueOrDefault(), heardNote)).ToList();
        var volumeOffsets = LaneOffsetsFromEnd(song, NoteVolume.Lane, endedNotes);
        var panOffsets = LaneOffsetsFromEnd(song, NotePan.Lane, endedNotes);
        var envelopeOffsets = OffsetsFromEnd(endedNotes, note => note.Envelopes, hasSilencingRow: true);
        var vibratoOffsets = OffsetsFromEnd(endedNotes, note => note.VibratoRows);
        var tremoloOffsets = OffsetsFromEnd(endedNotes, note => note.TremoloRows);
        var bendOffsets = OffsetsFromEnd(endedNotes, note => note.BendRows);

        ImmutableArray<List<IReadOnlyDictionary<int, int>>> offsetsOfSections = [volumeOffsets, panOffsets, envelopeOffsets, vibratoOffsets, tremoloOffsets, bendOffsets];
        var countedNoteIndexes = Enumerable.Range(0, endedNotes.Count).Where(noteIndex => offsetsOfSections.Any(offsets => offsets[noteIndex].Count > 0)).ToList();
        WriteAsLongAsHeard(song, countedNoteIndexes.Select(noteIndex => endedNotes[noteIndex].Heard));
        foreach (int noteIndex in countedNoteIndexes)
        {
            var (writtenNote, heard) = endedNotes[noteIndex];
            int channel = heard.Channel;
            var note = LaneUnits.UnitCovering(song.Notes(channel), writtenNote.StartTick).GetValueOrDefault();
            MoveLaneOntoNote(song, channel, NoteVolume.Lane, note, volumeOffsets[noteIndex]);
            MoveLaneOntoNote(song, channel, NotePan.Lane, note, panOffsets[noteIndex]);
            SetCountedBack(channel, note, note.Envelopes, envelopeOffsets[noteIndex], song.SetNoteEnvelopes);
            SetCountedBack(channel, note, note.VibratoRows, vibratoOffsets[noteIndex], song.SetNoteVibratoRows);
            SetCountedBack(channel, note, note.TremoloRows, tremoloOffsets[noteIndex], song.SetNoteTremoloRows);
            SetCountedBack(channel, note, note.BendRows, bendOffsets[noteIndex], song.SetNoteBendRows);
        }
    }

    // Writes notes as long as they sounded, under the longest gate.
    private static void WriteAsLongAsHeard(Song song, IEnumerable<SpcHeardNote> heardNotes)
    {
        foreach (var channelHeardNotes in heardNotes.GroupBy(heardNote => heardNote.Channel))
        {
            var lengthByStartTick = channelHeardNotes.ToDictionary(heardNote => heardNote.StartTick, heardNote => heardNote.LengthAtMaxGateTicks);
            song.SetChannelNotes(channelHeardNotes.Key,
            [
                .. song.Notes(channelHeardNotes.Key).Select(note =>
                    lengthByStartTick.TryGetValue(note.StartTick, out int lengthTicks) ? SpcTailRows.WithLengthAndGate(note, lengthTicks, SnesTiming.MaxGate) : note),
            ]);
        }
    }

    // Puts what a lane changes inside a note onto the note, where any of it counts back from the note's end.
    private static void MoveLaneOntoNote<TState>(Song song, int channel, NoteFadeLane<TState> lane, Note note, IReadOnlyDictionary<int, int> offsetsFromEnd) where TState : struct
    {
        if (offsetsFromEnd.Count > 0)
        {
            LaneChangesOntoNotes.MoveOntoNote(song, channel, lane, note, note.StartTick + offsetsFromEnd.Keys.Min(), laneRows => CountedBack(laneRows, offsetsFromEnd, note.LengthTicks));
        }
    }

    // Puts one section's rows back on a note, where any of them counts back from the note's end.
    private static void SetCountedBack<TRow>(
        int channel, Note note, ImmutableArray<TRow> rows, IReadOnlyDictionary<int, int> offsetsFromEnd, Func<int, int, ImmutableArray<TRow>, Note?> setRows)
        where TRow : struct, IOffsetRow<TRow>
    {
        if (offsetsFromEnd.Count > 0)
        {
            setRows(channel, note.StartTick, CountedBack(rows, offsetsFromEnd, note.LengthTicks));
        }
    }

    // A note's rows with the ones at given offsets moved to offsets from its end, those taking over once the note is keyed off left out.
    private static ImmutableArray<TRow> CountedBack<TRow>(ImmutableArray<TRow> rows, IReadOnlyDictionary<int, int> offsetsFromEnd, int lengthTicks) where TRow : struct, IOffsetRow<TRow>
    {
        return
        [
            .. rows.Where(row => IsBeforeKeyOff(row.OffsetTicks, lengthTicks))
                .Select(row => offsetsFromEnd.TryGetValue(row.OffsetTicks, out int offsetFromEndTicks) ? row.WithOffsetTicks(offsetFromEndTicks) : row),
        ];
    }

    // Whether a tick into a note of a length falls before the driver keys it off.
    private static bool IsBeforeKeyOff(int offsetTicks, int lengthTicks)
    {
        return offsetTicks < lengthTicks - SnesTiming.DefaultWaitTime;
    }

    // Which of the changes a lane makes inside each note count back from the note's end, none of them ending a fade that does not.
    private static List<IReadOnlyDictionary<int, int>> LaneOffsetsFromEnd<TState>(Song song, NoteFadeLane<TState> lane, IReadOnlyList<EndedNote> endedNotes) where TState : struct
    {
        var rowsOfEach = new List<ImmutableArray<NoteChainRegion<TState>>>(endedNotes.Count);
        foreach (var channelEndedNotes in endedNotes.GroupBy(endedNote => endedNote.Heard.Channel))
        {
            rowsOfEach.AddRange(LaneRowsOfNotesOwn(song, channelEndedNotes.Key, lane, [.. channelEndedNotes.Select(endedNote => endedNote.Note)]));
        }

        return OffsetsFromEnd(endedNotes, rowsOfEach, row => row.Fades, MaxTicksBetweenLaneSteps, hasSilencingRow: false);
    }

    // What the lane does across each of a channel's notes, or no rows where that is the lane's own doing rather than the note's: the next note goes on from the state the note ends in, or the note
    // starts inside a fade.
    private static IEnumerable<ImmutableArray<NoteChainRegion<TState>>> LaneRowsOfNotesOwn<TState>(Song song, int channel, NoteFadeLane<TState> lane, IReadOnlyList<Note> notes)
        where TState : struct
    {
        var channelNotes = song.Notes(channel);
        var laneStateAt = lane.LaneReader(song, channel);
        var fadeStartTicks = lane.LaneDividers(song, channel).Where(divider => divider.Fades).Select(divider => divider.Tick).ToHashSet();
        return lane.LaneRowsAcross(song, channel, notes).Zip(notes, (laneRows, note) =>
        {
            bool isStartedInsideFade = laneRows[OffsetRows.FirstRowIndex].Fades && !fadeStartTicks.Contains(note.StartTick);
            int nextNoteIndex = LaneUnits.LastIndexStartingBy(channelNotes, note.StartTick) + 1;
            bool doesNextNoteGoOn = nextNoteIndex < channelNotes.Count
                && EqualityComparer<TState>.Default.Equals(laneStateAt(channelNotes[nextNoteIndex].StartTick), laneStateAt(note.EndTick() - 1));
            return isStartedInsideFade || doesNextNoteGoOn ? [] : laneRows;
        });
    }

    // Which of the rows each note holds in one section count back from the note's end.
    private static List<IReadOnlyDictionary<int, int>> OffsetsFromEnd<TRow>(IReadOnlyList<EndedNote> endedNotes, Func<Note, ImmutableArray<TRow>> rowsOf, bool hasSilencingRow = false)
        where TRow : struct, IOffsetRow<TRow>
    {
        return OffsetsFromEnd(endedNotes, [.. endedNotes.Select(endedNote => rowsOf(endedNote.Note))], _ => false, NoStepsTicks, hasSilencingRow);
    }

    // For each note, the offsets of the rows that count back from its end with the offsets from there they get, given each note's rows, which rows the one behind them
    // cannot leave, and how far apart the steps of one change can be.
    private static List<IReadOnlyDictionary<int, int>> OffsetsFromEnd<TRow>(
        IReadOnlyList<EndedNote> endedNotes, List<ImmutableArray<TRow>> rowsOfEach, Func<TRow, bool> isTiedToNext, int maxTicksBetweenSteps, bool hasSilencingRow)
        where TRow : struct, IOffsetRow<TRow>
    {
        var changesOfEach = Enumerable.Range(0, endedNotes.Count)
            .Select(noteIndex => ChangesBeforeKeyOff(noteIndex, endedNotes[noteIndex], rowsOfEach[noteIndex], isTiedToNext, maxTicksBetweenSteps, hasSilencingRow)).ToList();

        // The ticks before the note's end each change timed from there comes at, by the change.
        var agreedEndTicks = changesOfEach.SelectMany(changes => changes)
            .GroupBy(change => change.Key)
            .Select(sameChanges => (sameChanges.Key, EndTicks: EndTicksAgreedOn([.. sameChanges])))
            .Where(agreed => agreed.EndTicks is not null)
            .ToDictionary(agreed => agreed.Key, agreed => agreed.EndTicks.GetValueOrDefault());
        return [.. changesOfEach.Select(changes => OffsetsFromEnd(changes, agreedEndTicks))];
    }

    // The changes a note makes after its start and before it is keyed off, in order, rows close behind each other being the steps of one change to where the last of them goes.
    private static List<Change<TRow>> ChangesBeforeKeyOff<TRow>(
        int noteIndex, EndedNote endedNote, ImmutableArray<TRow> rows, Func<TRow, bool> isTiedToNext, int maxTicksBetweenSteps, bool hasSilencingRow) where TRow : struct, IOffsetRow<TRow>
    {
        int lengthTicks = endedNote.Heard.LengthAtMaxGateTicks;
        var changes = new List<Change<TRow>>();
        for (int rowIndex = OffsetRows.FirstRowIndex + 1; rowIndex < rows.Length && IsBeforeKeyOff(rows[rowIndex].OffsetTicks, lengthTicks); rowIndex++)
        {
            int offsetTicks = rows[rowIndex].OffsetTicks;
            var key = (endedNote.Note.InstrumentId, rows[rowIndex].WithOffsetTicks(OffsetRows.FirstOffsetTicks));
            if (changes.Count > 0 && offsetTicks - changes[^1].StepOffsets[^1] <= maxTicksBetweenSteps)
            {
                changes[^1] = changes[^1] with { Key = key, StepOffsets = changes[^1].StepOffsets.Add(offsetTicks) };
                continue;
            }

            bool isSilencing = hasSilencingRow && offsetTicks == endedNote.Heard.SilencingOffsetTicks;
            changes.Add(new Change<TRow>(key, noteIndex, [offsetTicks], lengthTicks, isSilencing, isTiedToNext(rows[rowIndex - 1])));
        }

        return changes;
    }

    // How many ticks before the note's end the same change comes at in an instrument's notes, or null where they do not agree on timing it from there: more of them do than from the start, they are
    // more than half of all that make it, and they are of different lengths.
    private static int? EndTicksAgreedOn<TRow>(IReadOnlyList<Change<TRow>> sameChanges) where TRow : struct
    {
        var comparedChanges = sameChanges.Where(change => !change.IsSilencing).ToList();
        if (comparedChanges.Count == 0)
        {
            return null;
        }

        var agreeingFromStart = MostAgreeing(comparedChanges, change => change.OffsetTicks);
        var agreeingFromEnd = MostAgreeing(comparedChanges, change => change.EndTicks);
        bool isMostlyFromEnd = CountNotes(agreeingFromEnd) > CountNotes(agreeingFromStart) && CountNotes(agreeingFromEnd) * 2 > CountNotes(sameChanges);
        return isMostlyFromEnd && CountDifferentLengths(agreeingFromEnd) >= MinDifferentLengths
            ? MostHeld.DistinctByCount(agreeingFromEnd.Select(change => change.EndTicks), (first, second) => first == second)[0].Item
            : null;
    }

    // The changes at the ticks the most notes make theirs at, ticks close to each other counting as the same.
    private static List<Change<TRow>> MostAgreeing<TRow>(List<Change<TRow>> changes, Func<Change<TRow>, int> ticksOf) where TRow : struct
    {
        return changes.GroupBy(ticksOf)
            .OrderByDescending(sameTicks => sameTicks.Count())
            .Select(sameTicks => changes.Where(change => Math.Abs(ticksOf(change) - sameTicks.Key) <= MaxTicksApart).ToList())
            .MaxBy(CountNotes) ?? [];
    }

    // How many notes some changes are made by.
    private static int CountNotes<TRow>(IEnumerable<Change<TRow>> changes) where TRow : struct
    {
        return changes.Select(change => change.NoteIndex).Distinct().Count();
    }

    // How many lengths far enough apart to tell the note's start from its end some changes' notes have.
    private static int CountDifferentLengths<TRow>(IEnumerable<Change<TRow>> changes) where TRow : struct
    {
        int differentCount = 0;
        int lastCountedTicks = -MinLengthsApartTicks;
        foreach (int lengthTicks in changes.Select(change => change.LengthTicks).Order())
        {
            if (lengthTicks - lastCountedTicks >= MinLengthsApartTicks)
            {
                differentCount++;
                lastCountedTicks = lengthTicks;
            }
        }

        return differentCount;
    }

    // The offsets of one note's changes that count back from its end with the offsets from there they get: the last of them, and those in front of it as far as each comes at the ticks its
    // instrument's notes agree on.
    private static Dictionary<int, int> OffsetsFromEnd<TRow>(List<Change<TRow>> changes, IReadOnlyDictionary<(int InstrumentId, TRow ChangedTo), int> agreedEndTicks) where TRow : struct
    {
        int firstFittingIndex = changes.Count;
        int endTicksBehind = 0;
        while (firstFittingIndex > 0)
        {
            var change = changes[firstFittingIndex - 1];
            bool isFitting = !change.IsSilencing && agreedEndTicks.TryGetValue(change.Key, out int endTicks) && Math.Abs(change.EndTicks - endTicks) <= MaxTicksApart
                && endTicks - change.TicksToLastStep > endTicksBehind;
            if (!isFitting)
            {
                break;
            }

            endTicksBehind = agreedEndTicks[change.Key];
            firstFittingIndex--;
        }

        // A change moved onto the row in front of it, or needed by that row to end its fade, stays counted from the note's start as that row does.
        while (firstFittingIndex < changes.Count && (changes[firstFittingIndex].IsTiedToRowInFront || IsMovedOntoRowInFront(firstFittingIndex)))
        {
            firstFittingIndex++;
        }

        return changes.Skip(firstFittingIndex)
            .SelectMany(change => change.StepOffsets.Select(stepOffsetTicks => (stepOffsetTicks, FromEndTicks: stepOffsetTicks - change.OffsetTicks - agreedEndTicks[change.Key])))
            .ToDictionary(step => step.stepOffsetTicks, step => step.FromEndTicks);

        // Whether the ticks agreed on would put a change at or before the row in front of it.
        bool IsMovedOntoRowInFront(int changeIndex)
        {
            int offsetTicksInFront = changeIndex == 0 ? OffsetRows.FirstOffsetTicks : changes[changeIndex - 1].StepOffsets[^1];
            return changes[changeIndex].LengthTicks - agreedEndTicks[changes[changeIndex].Key] <= offsetTicksInFront;
        }
    }

    // A note as the transcription wrote it, with what was heard of its end.
    private readonly record struct EndedNote(Note Note, SpcHeardNote Heard);

    // One change a note makes: its instrument and what it changes to, which note makes it, the ticks after the note's start each of its steps comes at, the note's length as heard, whether it made
    // the note silent by itself, and whether the row in front of it runs up to it and cannot stay without it.
    private readonly record struct Change<TRow>(
        (int InstrumentId, TRow ChangedTo) Key, int NoteIndex, ImmutableArray<int> StepOffsets, int LengthTicks, bool IsSilencing, bool IsTiedToRowInFront) where TRow : struct
    {
        // The ticks after the note's start the change sets in at.
        public int OffsetTicks
        {
            get
            {
                return StepOffsets[0];
            }
        }

        // How many ticks before the note's end the change sets in at.
        public int EndTicks
        {
            get
            {
                return LengthTicks - OffsetTicks;
            }
        }

        // How many ticks the change takes from its first step to its last.
        public int TicksToLastStep
        {
            get
            {
                return StepOffsets[^1] - OffsetTicks;
            }
        }
    }
}
