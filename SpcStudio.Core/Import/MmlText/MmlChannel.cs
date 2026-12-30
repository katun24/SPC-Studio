using SpcStudio.Export;

namespace SpcStudio.Import;

// One channel's stream of events, the tick its clock finished at, and the facts about its compiled bytes that the events alone cannot say.
public sealed record MmlChannel(int Number, IReadOnlyList<MmlEvent> Events, int EndTick)
{
    // The number AddmusicK divided the song's lengths by, which decides where it split a long note or rest into bytes.
    public int LengthDivider { get; init; } = MmlDurationEncoding.NoLengthDivider;

    // The ties read with a key-off in front of them - opening a pass of a loop body, straight after a loop, or opening a phrase on a ROM - which may be rests.
    public IReadOnlyList<MmlCutTie> CutTies { get; init; } = [];

    // What the read-ahead finds from the byte ending at each loop edge, where the stream's next byte is not the one played next.
    public IReadOnlyList<MmlLoopEdge> LoopEdges { get; init; } = [];

    // The rest bytes, where a rest the model holds as one stretch is split into the bytes the driver cuts in.
    public IReadOnlyList<MmlRestByte> RestBytes { get; init; } = [];

    // The tie bytes with no note in front of them, which the rest bytes leave out.
    public IReadOnlyList<MmlRestByte> RestTies { get; init; } = [];

    // The $DD commands written in a rest, in stream order, once they have been lifted off the events; empty straight out of a reader.
    public IReadOnlyList<MmlRestBend> RestBends { get; init; } = [];
}
