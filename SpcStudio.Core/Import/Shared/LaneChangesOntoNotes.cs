using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Import;

// Moves what changes on the channel volume or pan lane inside a note onto the note itself, where it can count back from the note's end.
public static class LaneChangesOntoNotes
{
    // Moves the lane's stretch across a note onto the note, its rows made of the lane's own by the given method, and leaves the lane as it was up to the note's end - unless the lane does not
    // change at the given tick, or changes there inside a fade it was already running.
    public static void MoveOntoNote<TState>(
        Song song, int channel, NoteFadeLane<TState> lane, Note note, int changeTick, Func<ImmutableArray<NoteChainRegion<TState>>, ImmutableArray<NoteChainRegion<TState>>> noteRowsOf)
        where TState : struct
    {
        var dividers = lane.LaneDividers(song, channel);
        int changeIndex = SortedSearch.CountLeading(dividers, divider => divider.Tick < changeTick);
        bool isLaneChangedAtTick = changeIndex < dividers.Count && dividers[changeIndex].Tick == changeTick;
        bool isInsideLaneFade = changeIndex > 0 && dividers[changeIndex - 1].Fades;
        if (!isLaneChangedAtTick || isInsideLaneFade)
        {
            return;
        }

        var laneRows = lane.LaneRowsAcross(song, channel, note);
        var laneStateAt = lane.LaneReader(song, channel);
        lane.ApplyOverride(song, channel, note, noteRowsOf(laneRows));
        KeepLaneUntilNoteEnd(song, channel, lane, note, dividers.Skip(changeIndex).ToList(), laneStateAt);
    }

    // Takes a lane's changes from the first given one to the note's end off the lane, which goes on from there as the last of them left it, or from the
    // next note where that note sets it again.
    private static void KeepLaneUntilNoteEnd<TState>(
        Song song, int channel, NoteFadeLane<TState> lane, Note note, IReadOnlyList<LaneDivider<TState>> dividersFromChange, Func<int, TState> laneStateAt) where TState : struct
    {
        int noteEndTick = note.EndTick();
        var stateBeforeChange = laneStateAt(dividersFromChange[0].Tick - 1);
        int nextNoteIndex = LaneUnits.LastIndexStartingBy(song.Notes(channel), note.StartTick) + 1;
        int? nextNoteTick = nextNoteIndex < song.Notes(channel).Count ? song.Notes(channel)[nextNoteIndex].StartTick : null;
        bool doesNextNoteSetLane = dividersFromChange.Any(divider => divider.Tick == nextNoteTick);
        int laneResumeTick = doesNextNoteSetLane ? nextNoteTick.GetValueOrDefault() : noteEndTick;

        var dividersInFront = dividersFromChange.TakeWhile(divider => divider.Tick < laneResumeTick).ToList();
        foreach (var divider in dividersInFront)
        {
            lane.RemoveLaneDivider(song, channel, divider.Tick);
        }

        // The change the lane resumes at: the one standing there, or the last one in front carried on from what it has reached.
        var standingDividers = dividersFromChange.Skip(dividersInFront.Count).Take(1).Where(divider => divider.Tick == laneResumeTick).ToList();
        var resumingDivider = standingDividers.Count > 0 ? standingDividers[0] : dividersInFront[^1] with { Tick = laneResumeTick, Value = laneStateAt(laneResumeTick - 1) };
        bool isLaneUnmoved = !resumingDivider.Fades && EqualityComparer<TState>.Default.Equals(resumingDivider.Value, stateBeforeChange);
        if (isLaneUnmoved)
        {
            lane.RemoveLaneDivider(song, channel, laneResumeTick);
        }
        else if (laneResumeTick < song.EndTick)
        {
            lane.PutLaneDivider(song, channel, resumingDivider);
        }
    }
}
