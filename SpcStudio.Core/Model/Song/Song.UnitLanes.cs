namespace SpcStudio.Model;

// The song's light staccato lane, and what every lane of units the song holds shares: the batch edit and the copy with touching units fused.
public sealed partial class Song
{
    private readonly List<StaccatoUnit> _staccatoUnits = [];

    // The light staccato units, in start order and never overlapping.
    public IReadOnlyList<StaccatoUnit> StaccatoUnits
    {
        get
        {
            return _staccatoUnits;
        }
    }

    // Puts one light staccato unit down, cutting it out of any it overlaps.
    public void PlaceStaccato(StaccatoUnit unit)
    {
        EditStaccato([], [unit]);
    }

    // Takes away the light staccato units starting at the given ticks and puts the given ones down, and answers whether anything was asked.
    public bool EditStaccato(IReadOnlyList<int> removedStartTicks, IReadOnlyList<StaccatoUnit> placedUnits)
    {
        return EditUnits(_staccatoUnits, removedStartTicks, placedUnits);
    }

    // Replaces the light staccato units as given.
    public void SetStaccatoUnits(IReadOnlyList<StaccatoUnit> units)
    {
        ReplaceContents(_staccatoUnits, units);
    }

    // The song with the units that touch and hold the same fused in every lane of units: the song itself, or a copy of it where any are.
    public Song WithTouchingUnitsFused()
    {
        var staccatoUnits = LaneUnits.TouchingUnitsFused(_staccatoUnits);
        var echoRuns = LaneUnits.TouchingUnitsFused(_echoRuns);
        var channelEchoUnits = _channelEchoUnits.Select(LaneUnits.TouchingUnitsFused).ToList();
        if (staccatoUnits.Count == _staccatoUnits.Count
            && echoRuns.Count == _echoRuns.Count
            && channelEchoUnits.Sum(units => units.Count) == _channelEchoUnits.Sum(units => units.Count))
        {
            return this;
        }

        var fused = Copy();
        fused.SetStaccatoUnits(staccatoUnits);
        fused.SetEchoRuns(echoRuns);
        for (int channel = 0; channel < ChannelCount; channel++)
        {
            fused.SetChannelEchoUnits(channel, channelEchoUnits[channel]);
        }

        return fused;
    }

    // Takes away a unit lane's units starting at the given ticks and puts the given ones down, following the roll once around the pair where anything was asked, and answers whether it was.
    private bool EditUnits<TUnit>(List<TUnit> units, IReadOnlyList<int> removedStartTicks, IReadOnlyList<TUnit> placedUnits) where TUnit : struct, ILaneUnit<TUnit>
    {
        int previousRollTicks = RollLengthTicks;
        if (!LaneUnits.RemoveAndPlace(units, removedStartTicks, placedUnits))
        {
            return false;
        }

        FollowRoll(previousRollTicks);
        return true;
    }
}
