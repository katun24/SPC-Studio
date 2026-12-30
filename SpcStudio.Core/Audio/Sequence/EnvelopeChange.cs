using SpcStudio.Model;

namespace SpcStudio.Audio;

// Envelope registers taking over at a time counted from key-on, the first of a run at key-on itself.
public readonly record struct EnvelopeChange(double Seconds, EnvelopeState Registers)
{
    // What envelope rows, each at the ticks after a key-on it starts at, do to the registers from that key-on.
    public static IReadOnlyList<EnvelopeChange> OfRows(TempoMap tempo, int keyOnTick, IEnumerable<EnvelopeRow> rows)
    {
        double keyOnSeconds = tempo.SecondsAt(keyOnTick);
        return [.. rows.Select(row => new EnvelopeChange(tempo.SecondsAt(keyOnTick + row.OffsetTicks) - keyOnSeconds, row.State))];
    }
}
