namespace SpcStudio.Model;

// The tail rows of a note or an instrument as both saved files write them, the envelope's written as its own first row is.
internal sealed class TailRowsDto
{
    public EnvelopeRowDto? Envelope { get; set; }

    // An envelope tail row as it is written, or null where there is none.
    public static TailRowsDto? Of(EnvelopeState? tailRow)
    {
        return tailRow is { } envelope ? new TailRowsDto { Envelope = EnvelopeRowDto.ListOf([new EnvelopeRow(OffsetRows.FirstOffsetTicks, envelope)])?[0] } : null;
    }

    // The envelope tail row read back, or null where the file holds none, refusing a byte out of range.
    public static EnvelopeState? EnvelopeOf(TailRowsDto? saved, string where)
    {
        return saved?.Envelope is { } envelope ? EnvelopeRowDto.RowOf(envelope, where).State : null;
    }
}
