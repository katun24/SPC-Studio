using System.Collections.Immutable;
using System.Text.Json.Nodes;

namespace SpcStudio.Model;

// The pitch bends, vibratos and tremolos of a file written before they were rows, each stretch then holding the delay in front of it, and the rows that sound the same.
internal static class DelayedStretchChains
{
    private const string BendsProperty = "bends";
    private const string FlatBendNodesProperty = "flatBendNodes";
    private const string VibratosProperty = "vibratos";
    private const string TremolosProperty = "tremolos";

    // Gives a note as a file holds it the rows its three chains play, and a row of its own on each side of every node it kept on a level stretch of its pitch.
    public static void MoveNoteOntoRows(JsonObject note, int lengthTicks)
    {
        var flatNodeTicks = SavedFileJson.FromNode<List<int>>(note[FlatBendNodesProperty]) ?? [];
        note.Remove(FlatBendNodesProperty);
        MoveOntoRows(
            note,
            bends => BendNodes.WithLevelNodesAt(RowsOnNote<BendRow, PitchBend>(bends, lengthTicks), flatNodeTicks, lengthTicks),
            vibratos => RowsOnNote<VibratoRow, NoteVibrato>(vibratos, lengthTicks),
            tremolos => RowsOnNote<TremoloRow, NoteTremolo>(tremolos, lengthTicks));
    }

    // Gives an instrument as a file holds it the rows its three chains play on a note of any length.
    public static void MoveInstrumentOntoRows(JsonObject instrument)
    {
        MoveOntoRows(instrument, RowsOnAnyNote<BendRow, PitchBend>, RowsOnAnyNote<VibratoRow, NoteVibrato>, RowsOnAnyNote<TremoloRow, NoteTremolo>);
    }

    // Replaces the three chains a note or an instrument holds by the rows that play them.
    private static void MoveOntoRows(
        JsonObject owner, Func<SavedChain<PitchBend>, ImmutableArray<BendRow>> bendRowsOf, Func<SavedChain<NoteVibrato>, ImmutableArray<VibratoRow>> vibratoRowsOf,
        Func<SavedChain<NoteTremolo>, ImmutableArray<TremoloRow>> tremoloRowsOf)
    {
        var bends = ChainUnder(owner, BendsProperty, saved => new PitchBend(saved.Delay, saved.Length, saved.Offset));
        var vibratos = ChainUnder(owner, VibratosProperty, saved => new NoteVibrato(saved.Delay, saved.Length, saved.Rate, saved.Extent, saved.Fade));
        var tremolos = ChainUnder(owner, TremolosProperty, saved => new NoteTremolo(saved.Delay, saved.Length, saved.Rate, saved.Amount));
        owner[SavedFileJson.PropertyName(nameof(InstrumentDto.BendRows))] = SavedFileJson.ToNode(BendRowDto.ListOf(bendRowsOf(bends)));
        owner[SavedFileJson.PropertyName(nameof(InstrumentDto.VibratoRows))] = SavedFileJson.ToNode(VibratoRowDto.ListOf(vibratoRowsOf(vibratos)));
        owner[SavedFileJson.PropertyName(nameof(InstrumentDto.TremoloRows))] = SavedFileJson.ToNode(TremoloRowDto.ListOf(tremoloRowsOf(tremolos)));
    }

    // The chain a note or an instrument holds under a property, taken out of it.
    private static SavedChain<TStretch> ChainUnder<TStretch>(JsonObject owner, string property, Func<SavedStretch, TStretch> stretchOf)
    {
        var savedStretches = SavedFileJson.FromNode<List<SavedStretch>>(owner[property]) ?? [];
        owner.Remove(property);
        return new SavedChain<TStretch>([.. savedStretches.Select(stretchOf)], savedStretches is [.., { IsEndless: true }]);
    }

    // The rows that play a saved chain on a note of a length.
    private static ImmutableArray<TRow> RowsOnNote<TRow, TStretch>(SavedChain<TStretch> chain, int noteLengthTicks)
        where TRow : struct, IStretchRow<TRow, TStretch>
        where TStretch : struct, INoteSweep
    {
        return chain.DoesLastRunToNoteEnd ? RowsOnAnyNote<TRow, TStretch>(chain) : StretchRows.RowsOn<TRow, TStretch>(chain.Stretches, noteLengthTicks);
    }

    // The rows that play a saved chain on a note of any length.
    private static ImmutableArray<TRow> RowsOnAnyNote<TRow, TStretch>(SavedChain<TStretch> chain)
        where TRow : struct, IStretchRow<TRow, TStretch>
        where TStretch : struct, INoteSweep
    {
        return StretchRows.RowsWithoutNote<TRow, TStretch>(chain.Stretches, chain.DoesLastRunToNoteEnd);
    }

    // A saved chain: its stretches in order, and whether the last ran on to the end of every note playing it.
    private readonly record struct SavedChain<TStretch>(ImmutableArray<TStretch> Stretches, bool DoesLastRunToNoteEnd);

    // One stretch of any of the three chains as such a file holds it, each chain writing the values it had.
    private sealed class SavedStretch
    {
        public int Delay { get; set; }
        public int Length { get; set; }
        public bool IsEndless { get; set; }
        public int Offset { get; set; }
        public int Rate { get; set; }
        public int Extent { get; set; }
        public int Fade { get; set; }
        public int Amount { get; set; }
    }
}
