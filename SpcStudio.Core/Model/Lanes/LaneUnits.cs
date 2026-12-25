namespace SpcStudio.Model;

// What every lane of units does: tell where a unit ends and whether it covers a tick or overlaps another, put one down with the overlap cut out of
// whatever was there, find the one covering a tick, and edit a batch.
public static class LaneUnits
{
    // The first tick past a unit, which it does not itself cover.
    public static int EndTick<TUnit>(this TUnit unit) where TUnit : struct, ILaneUnit<TUnit>
    {
        return unit.StartTick + unit.LengthTicks;
    }

    // Whether a unit covers a tick.
    public static bool Contains<TUnit>(this TUnit unit, double tick) where TUnit : struct, ILaneUnit<TUnit>
    {
        return tick >= unit.StartTick && tick < unit.EndTick();
    }

    // Where the earliest of some units starts and the latest ends, or null where there are none.
    public static (int StartTick, int EndTick)? TickSpanOf<TUnit>(IReadOnlyCollection<TUnit> units) where TUnit : struct, ILaneUnit<TUnit>
    {
        if (units.Count == 0)
        {
            return null;
        }

        return (units.Min(unit => unit.StartTick), units.Max(unit => unit.EndTick()));
    }

    // Whether two units share any tick.
    public static bool Overlaps<TUnit>(this TUnit unit, TUnit other) where TUnit : struct, ILaneUnit<TUnit>
    {
        return unit.StartTick < other.EndTick() && other.StartTick < unit.EndTick();
    }

    // Puts a unit down, cutting it out of any it overlaps.
    public static void Place<TUnit>(List<TUnit> units, TUnit unit) where TUnit : struct, ILaneUnit<TUnit>
    {
        // The unit with its start and length held to what a lane can hold.
        var spannedUnit = unit.WithSpan(Math.Max(0, unit.StartTick), Math.Max(1, unit.LengthTicks));
        InsertCuttingOverlaps(units, spannedUnit, piece => piece);
    }

    // Inserts a unit as it is, in start order, cutting it out of any it overlaps and handing each piece left over through a last step.
    public static void InsertCuttingOverlaps<TUnit>(List<TUnit> units, TUnit unit, Func<TUnit, TUnit> finishPiece) where TUnit : struct, ILaneUnit<TUnit>
    {
        for (int unitIndex = units.Count - 1; unitIndex >= 0; unitIndex--)
        {
            var existing = units[unitIndex];
            if (existing.LengthTicks > 0 && existing.EndTick() <= unit.StartTick)
            {
                break;
            }

            if (!existing.Overlaps(unit))
            {
                continue;
            }

            var (head, tail) = PiecesLeftByCut(existing, unit);
            units.RemoveAt(unitIndex);
            if (tail is TUnit tailPiece)
            {
                units.Insert(unitIndex, finishPiece(tailPiece));
            }

            if (head is TUnit headPiece)
            {
                units.Insert(unitIndex, finishPiece(headPiece));
            }
        }

        units.Insert(LastIndexStartingBy(units, unit.StartTick) + 1, unit);
    }

    // Where a unit starts once another is put down over its lane, or null where nothing is left of it.
    public static int? StartTickAfterCut<TUnit>(TUnit unit, TUnit cutter) where TUnit : struct, ILaneUnit<TUnit>
    {
        if (!unit.Overlaps(cutter))
        {
            return unit.StartTick;
        }

        var (head, tail) = PiecesLeftByCut(unit, cutter);
        return (head ?? tail)?.StartTick;
    }

    // What is left of a unit in front of one that overlaps it and behind it, each null where nothing is.
    private static (TUnit? Head, TUnit? Tail) PiecesLeftByCut<TUnit>(TUnit unit, TUnit cutter) where TUnit : struct, ILaneUnit<TUnit>
    {
        int cutStart = cutter.StartTick;
        int cutEnd = cutter.EndTick();
        TUnit? head = unit.StartTick < cutStart ? unit.WithSpan(unit.StartTick, cutStart - unit.StartTick) : null;
        TUnit? tail = unit.EndTick() > cutEnd ? unit.WithSpan(cutEnd, unit.EndTick() - cutEnd) : null;
        return (head, tail);
    }

    // Where the last unit starting at or before a tick stands in a lane, or -1 where none does.
    public static int LastIndexStartingBy<TUnit>(IReadOnlyList<TUnit> units, int tick) where TUnit : struct, ILaneUnit<TUnit>
    {
        return SortedSearch.CountLeading(units, unit => unit.StartTick <= tick) - 1;
    }

    // Where the unit starting at a tick stands in a lane, or -1 where none does.
    public static int IndexStartingAt<TUnit>(IReadOnlyList<TUnit> units, int tick) where TUnit : struct, ILaneUnit<TUnit>
    {
        int unitIndex = LastIndexStartingBy(units, tick);
        return unitIndex >= 0 && units[unitIndex].StartTick == tick ? unitIndex : -1;
    }

    // Where the unit covering a tick stands in a lane, or -1 where none does.
    public static int IndexCovering<TUnit>(IReadOnlyList<TUnit> units, int tick) where TUnit : struct, ILaneUnit<TUnit>
    {
        int unitIndex = LastIndexStartingBy(units, tick);
        while (unitIndex >= 0 && units[unitIndex].LengthTicks == 0)
        {
            unitIndex--;
        }

        return unitIndex >= 0 && units[unitIndex].Contains(tick) ? unitIndex : -1;
    }

    // The unit covering a tick, or null where none does.
    public static TUnit? UnitCovering<TUnit>(IReadOnlyList<TUnit> units, int tick) where TUnit : struct, ILaneUnit<TUnit>
    {
        return UnitAtIndex(units, IndexCovering(units, tick));
    }

    // The unit starting at a tick, or null where none does.
    public static TUnit? UnitStartingAt<TUnit>(IReadOnlyList<TUnit> units, int tick) where TUnit : struct, ILaneUnit<TUnit>
    {
        return UnitAtIndex(units, IndexStartingAt(units, tick));
    }

    // The unit at an index a search answered, or null where it answered -1.
    private static TUnit? UnitAtIndex<TUnit>(IReadOnlyList<TUnit> units, int unitIndex) where TUnit : struct, ILaneUnit<TUnit>
    {
        return unitIndex >= 0 ? units[unitIndex] : null;
    }

    // The stretches a lane's units cover, in tick order, units that touch merged into one whatever they hold.
    public static IEnumerable<(int StartTick, int EndTick)> CoveredStretches<TUnit>(IReadOnlyList<TUnit> units) where TUnit : struct, ILaneUnit<TUnit>
    {
        return UnitsJoinedWhere(units, (_, _) => true).Select(unit => (unit.StartTick, unit.EndTick()));
    }

    // A lane's units with those that touch and hold the same made one.
    public static List<TUnit> TouchingUnitsFused<TUnit>(IReadOnlyList<TUnit> units) where TUnit : struct, ILaneUnit<TUnit>
    {
        return UnitsJoinedWhere(units, (first, second) => first.WithSpan(second.StartTick, second.LengthTicks).Equals(second));
    }

    // A lane's units, each joined to the one before it where the two touch and may be joined, the joined unit holding what the first held.
    private static List<TUnit> UnitsJoinedWhere<TUnit>(IReadOnlyList<TUnit> units, Func<TUnit, TUnit, bool> canJoin) where TUnit : struct, ILaneUnit<TUnit>
    {
        var joinedUnits = new List<TUnit>();
        foreach (var unit in units)
        {
            if (joinedUnits.Count > 0 && unit.StartTick <= joinedUnits[^1].EndTick() && canJoin(joinedUnits[^1], unit))
            {
                var previousUnit = joinedUnits[^1];
                joinedUnits[^1] = previousUnit.WithSpan(previousUnit.StartTick, Math.Max(previousUnit.EndTick(), unit.EndTick()) - previousUnit.StartTick);
            }
            else
            {
                joinedUnits.Add(unit);
            }
        }

        return joinedUnits;
    }

    // Whether a unit covers a lane's first tick.
    public static bool HasStartUnit<TUnit>(IReadOnlyList<TUnit> units) where TUnit : struct, ILaneUnit<TUnit>
    {
        return UnitCovering(units, 0) is not null;
    }

    // The edit that puts a fresh unit at a lane's start, reaching its first unit or the lane's end where it holds none, or takes the unit covering the
    // start away: the start ticks taken away and the units put down, or null where the lane already stands so.
    public static (IReadOnlyList<int> RemovedStartTicks, IReadOnlyList<TUnit> PlacedUnits)? StartUnitEdit<TUnit>(
        IReadOnlyList<TUnit> units, bool isOn, int laneEndTick, Func<int, int, TUnit> newUnit) where TUnit : struct, ILaneUnit<TUnit>
    {
        if (UnitCovering(units, 0) is { } startUnit)
        {
            return isOn ? null : ([startUnit.StartTick], []);
        }

        if (!isOn)
        {
            return null;
        }

        int lengthTicks = units.Count > 0 ? units[0].StartTick : laneEndTick;
        return ([], [newUnit(0, lengthTicks)]);
    }

    // Takes away the units starting at the given ticks and puts the given ones down, answering whether anything was asked of the list.
    public static bool RemoveAndPlace<TUnit>(List<TUnit> units, IReadOnlyList<int> removedStartTicks, IReadOnlyList<TUnit> placedUnits) where TUnit : struct, ILaneUnit<TUnit>
    {
        int removedUnitCount = removedStartTicks.Count == 0 ? 0 : units.RemoveAll(unit => removedStartTicks.Contains(unit.StartTick));
        foreach (var unit in placedUnits)
        {
            Place(units, unit);
        }

        return removedUnitCount > 0 || placedUnits.Count > 0;
    }
}
