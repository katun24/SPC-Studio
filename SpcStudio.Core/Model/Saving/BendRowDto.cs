using System.Collections.Immutable;
using System.IO;

namespace SpcStudio.Model;

// One pitch bend row as both saved files write it, a note's or an instrument's: the tick it takes over at and the semitones it slides by.
internal sealed class BendRowDto
{
    private const string RowsName = "pitch bend";

    public int Offset { get; set; }
    public int Semitones { get; set; }

    // Pitch bend rows as they are written, or null where there are none.
    public static List<BendRowDto>? ListOf(ImmutableArray<BendRow> rows)
    {
        return SavedFileJson.EntriesOrNull(rows, row => new BendRowDto { Offset = row.OffsetTicks, Semitones = row.OffsetSemitones });
    }

    // Pitch bend rows read back in file order, refusing rows no note can hold and one sliding for longer than a ramp can last.
    public static ImmutableArray<BendRow> ChainOf(List<BendRowDto>? rows, string where)
    {
        var listedRows = OffsetRowChains.ChainOf(rows, where, RowsName, (row, _) => new BendRow(row.Offset, row.Semitones));
        if (listedRows.IsEmpty)
        {
            return listedRows;
        }

        // The length of the first row that slides for too long, or null where none does.
        int? tooLongTicks = AutoRows.LengthsOf(listedRows).Where((lengthTicks, rowIndex) => lengthTicks > BendChains.MaxLengthTicksOf(listedRows[rowIndex])).FirstOrDefault();
        if (tooLongTicks is not null)
        {
            throw new InvalidDataException(
                $"{where} has a pitch bend row with an offset and a length of {tooLongTicks}. With an offset, the length must be from {PitchBend.MinLengthTicks} to {PitchBend.MaxLengthTicks}.");
        }

        return listedRows;
    }
}
