namespace SpcStudio.Model;

// One channel's echo bit read both ways: its changes from the song's start as the units the lane holds, and those units back as the changes the driver plays or a song file keeps.
public static class EchoSendRuns
{
    // The stretches a channel is fed into the buffer over, in tick order, from its changes with the bit off ahead of them: a change that sets a bit
    // already set starts a unit touching the one before it, and a unit still on past the last change reaches the lane's end.
    public static List<EchoSendUnit> UnitsFromChanges(IEnumerable<LaneValueChange> changes, int laneEndTick)
    {
        var units = new List<EchoSendUnit>();

        // Where the unit still on starts, or null while the bit is off.
        int? openStartTick = null;

        // Closes the unit still on at a tick, one with no length being none.
        void CloseUnitAt(int endTick)
        {
            if (openStartTick is int startTick && endTick > startTick)
            {
                units.Add(new EchoSendUnit(startTick, endTick - startTick));
            }
        }

        foreach (var change in changes.OrderBy(change => change.Tick))
        {
            CloseUnitAt(change.Tick);
            openStartTick = change.Value == Song.ChannelEchoOff ? null : change.Tick;
        }

        CloseUnitAt(laneEndTick);
        return units;
    }

    // The changes the driver plays the units as, one at the song's first tick left to the base, units that touch being one stretch and a stretch
    // reaching the lane's end never turned off.
    public static IReadOnlyList<LaneValueChange> PlayedChanges(IReadOnlyList<EchoSendUnit> units, int laneEndTick)
    {
        var changes = new List<LaneValueChange>();
        foreach (var (startTick, endTick) in LaneUnits.CoveredStretches(units))
        {
            if (Song.IsChangeTick(startTick))
            {
                changes.Add(new LaneValueChange(startTick, Song.ChannelEchoOn));
            }

            if (endTick < laneEndTick)
            {
                changes.Add(new LaneValueChange(endTick, Song.ChannelEchoOff));
            }
        }

        return changes;
    }

    // The changes a song file keeps the units as, one at the song's first tick left to the base: every unit turned on where it starts, units that touch
    // included, and off where it ends with none touching it there.
    public static IEnumerable<LaneValueChange> SavedChanges(IReadOnlyList<EchoSendUnit> units)
    {
        for (int unitIndex = 0; unitIndex < units.Count; unitIndex++)
        {
            var unit = units[unitIndex];
            if (Song.IsChangeTick(unit.StartTick))
            {
                yield return new LaneValueChange(unit.StartTick, Song.ChannelEchoOn);
            }

            bool doesNextTouch = unitIndex + 1 < units.Count && units[unitIndex + 1].StartTick == unit.EndTick();
            if (!doesNextTouch)
            {
                yield return new LaneValueChange(unit.EndTick(), Song.ChannelEchoOff);
            }
        }
    }
}
