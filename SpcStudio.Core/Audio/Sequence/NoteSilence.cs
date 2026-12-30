using System.Collections.Immutable;
using SpcStudio.Model;

namespace SpcStudio.Audio;

// When a note's envelope has fallen silent by itself, whatever its key-off does after that being unheard.
public static class NoteSilence
{
    // The whole ticks from a note's key-on to where its envelope has fallen silent for good, or null where it holds a level.
    public static int? TicksUntilSilent(TempoMap tempo, Note note, Instrument instrument)
    {
        var playedRows = AutoRows.PlayedByNote(note.Envelopes, EnvelopeRows.OfInstrument(instrument), note.LengthTicks);
        return SecondsUntilSilent(tempo, note.StartTick, playedRows) is { } silentSeconds
            ? (int)Math.Ceiling(tempo.TickAt(tempo.SecondsAt(note.StartTick) + silentSeconds)) - note.StartTick
            : null;
    }

    // The seconds from a key-on to where the envelope rows played from it have fallen silent for good, or null where they hold a level.
    public static double? SecondsUntilSilent(TempoMap tempo, int keyOnTick, ImmutableArray<EnvelopeRow> rows)
    {
        return SnesEnvelope.TraceThroughChanges(EnvelopeChange.OfRows(tempo, keyOnTick, rows)).SilentFromSeconds;
    }
}
