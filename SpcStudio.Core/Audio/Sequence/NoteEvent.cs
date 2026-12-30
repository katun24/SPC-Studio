namespace SpcStudio.Audio;

// A scheduled key-on on a channel's own voice: what it keys on with, where the note itself ends, whether it runs into the note before it, and
// whether a pass after the first runs into it from the song's end.
public sealed record NoteEvent(long SampleTime, int VoiceIndex, VoiceKeyOn KeyOn, long EndSample, bool IsLegato = false, bool IsBoundOverLoop = false) : SequenceEvent(SampleTime), IChannelEvent
{
    // Whether the note is keyed on up to its own end, as a held one and one in a legato run are, rather than keyed off before it.
    public bool IsKeyedOnToItsEnd
    {
        get { return KeyOn.GateSamples >= EndSample - SampleTime; }
    }
}
