using System.Collections.Immutable;
using System.IO;
using System.Text.Json.Nodes;

namespace SpcStudio.Model;

// The checks every list of saved rows that follow one another with no gap takes on the way back in - those of every section of the note panel that holds rows.
internal static class OffsetRowChains
{
    // Rows read back in file order through a reader of one row, refusing rows without exactly one auto row, a first row off the note's key-on and a row shorter than a tick.
    public static ImmutableArray<TRow> ChainOf<TEntry, TRow>(List<TEntry>? entries, string where, string rowsName, Func<TEntry, string, TRow> rowOf)
        where TRow : struct, IOffsetRow<TRow>
    {
        ImmutableArray<TRow> listedRows = [.. (entries ?? []).Select(entry => rowOf(entry, where))];
        if (listedRows.IsEmpty)
        {
            return listedRows;
        }

        int autoRowCount = AutoRows.CountAutoRows(listedRows);
        if (autoRowCount != 1)
        {
            throw new InvalidDataException($"{where} has {autoRowCount} {rowsName} rows set to 'auto'. Exactly one row must be set to 'auto'.");
        }

        if (listedRows[OffsetRows.FirstRowIndex].OffsetTicks != OffsetRows.FirstOffsetTicks)
        {
            throw new InvalidDataException($"{where} has {rowsName} rows that do not start at the note's key-on and take over in order.");
        }

        if (AutoRows.LengthsOf(listedRows).FirstOrDefault(lengthTicks => lengthTicks < AutoRows.MinLengthTicks) is int tooShortTicks)
        {
            throw new InvalidDataException(
                $"{where} has {IndefiniteArticle.Before(rowsName)} row with a length of {tooShortTicks}. It must be from {AutoRows.MinLengthTicks} to {AutoRows.MaxTotalTicks}.");
        }

        return listedRows;
    }

    // Brings a file written before its rows could hold something new up to date, a row counting back from a note's end or a tail row, which the rows it does hold need no change for.
    public static void KeepRowsAsWritten(JsonObject file)
    {
    }
}
