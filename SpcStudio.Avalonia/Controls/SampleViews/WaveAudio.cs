using SpcStudio.Audio;

namespace SpcStudio.Controls;

// Audio a waveform draws: which audio it is, its channels of points, the rate they are at, where its loop marker stands - none for audio with no loop -
// and whether it loops.
public sealed record WaveAudio(object Identity, short[][] Channels, int RateHz, int? LoopStartPoint, bool DoesLoop) : ChannelAudio(Channels, RateHz)
{
    // A sample as the Sample Editor draws it, known by its id, its loop marker shown whether it loops or not.
    public static WaveAudio Of(Sample sample)
    {
        return new WaveAudio(sample.Id, [sample.Decoded.Points], sample.RateHz, sample.Decoded.LoopStartPoint, sample.Decoded.DoesLoop);
    }

    // A file opened in the Audio Editor, known by an identity its edits keep, with no loop.
    public static WaveAudio Of(OpenedAudio audio, object identity)
    {
        return new WaveAudio(identity, audio.Channels, audio.RateHz, null, false);
    }

    // How many times its rate a wave drawn after another is, where the two are the same audio at another rate, and the whole rate otherwise.
    public static double RateChangeBetween(WaveAudio? before, WaveAudio? after)
    {
        if (before is null || after is null || !before.Identity.Equals(after.Identity))
        {
            return Sample.WholeRateFraction;
        }

        return Sample.RateChange(before.RateHz, after.RateHz);
    }
}
