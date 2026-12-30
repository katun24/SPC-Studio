using System.Collections.Immutable;

namespace SpcStudio.Model;

// One vibrato row as both saved files write it, a note's or an instrument's: the tick it takes over at, whether it is off, $DE's rate and extent and $EA's fade.
internal sealed class VibratoRowDto : SweepRowDto
{
    public int Extent { get; set; }
    public int Fade { get; set; }

    // Vibrato rows as they are written, or null where there are none.
    public static List<VibratoRowDto>? ListOf(ImmutableArray<VibratoRow> rows)
    {
        return SavedFileJson.EntriesOrNull(rows, row => new VibratoRowDto { Offset = row.OffsetTicks, IsOff = row.IsOff, Rate = row.Rate, Extent = row.Extent, Fade = row.FadeTicks });
    }

    // Vibrato rows read back in file order, refusing rows no note can hold, a value out of range and a broken fade rule.
    public static ImmutableArray<VibratoRow> ChainOf(List<VibratoRowDto>? rows, string where)
    {
        var listedRows = OffsetRowChains.ChainOf(rows, where, SavedFileChecks.VibratoName, (row, _) => new VibratoRow(row.Offset, row.Rate, row.Extent, row.Fade) { IsOff = row.IsOff });
        SavedFileChecks.RequireVibratoRows(where, listedRows);
        return listedRows;
    }
}
