using System.Collections.Immutable;

namespace SpcStudio.Model;

// One tremolo row as both saved files write it, a note's or an instrument's: the tick it takes over at, whether it is off, and $E5's rate and amount.
internal sealed class TremoloRowDto : SweepRowDto
{
    public int Amount { get; set; }

    // Tremolo rows as they are written, or null where there are none.
    public static List<TremoloRowDto>? ListOf(ImmutableArray<TremoloRow> rows)
    {
        return SavedFileJson.EntriesOrNull(rows, row => new TremoloRowDto { Offset = row.OffsetTicks, IsOff = row.IsOff, Rate = row.Rate, Amount = row.Amount });
    }

    // Tremolo rows read back in file order, refusing rows no note can hold and a value out of range.
    public static ImmutableArray<TremoloRow> ChainOf(List<TremoloRowDto>? rows, string where)
    {
        var listedRows = OffsetRowChains.ChainOf(rows, where, SavedFileChecks.TremoloName, (row, _) => new TremoloRow(row.Offset, row.Rate, row.Amount) { IsOff = row.IsOff });
        SavedFileChecks.RequireTremoloRows(where, listedRows);
        return listedRows;
    }
}
