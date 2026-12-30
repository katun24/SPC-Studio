using SpcStudio.Model;

namespace SpcStudio.Audio;

// One set of envelope registers a voice held inside a block, the frame it took them up at, and the envelope level the DSP showed there.
public readonly record struct SpcTraceEnvelope(long Frame, EnvelopeState State, int ShownLevel);
