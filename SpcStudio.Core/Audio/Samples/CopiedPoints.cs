namespace SpcStudio.Audio;

// Points copied out of a sample in the Sample Editor or out of audio in the Audio Editor, one channel or more, with the rate they were at.
public sealed record CopiedPoints(short[][] Channels, int RateHz) : ChannelAudio(Channels, RateHz)
{
    // Points of one channel at a rate.
    public static CopiedPoints Mono(short[] points, int rateHz)
    {
        return new CopiedPoints([points], rateHz);
    }

    // The points as one channel, the channels mixed where there are more, converted to a rate.
    public short[] MonoPointsAt(int rateHz)
    {
        return ConvertedTo(MonoPoints(), rateHz);
    }

    // The points as a count of channels converted to a rate: each channel into its own where the counts agree, the channels mixed into one where one is
    // wanted, and the one channel into every channel otherwise.
    public short[][] ChannelsAt(int channelCount, int rateHz)
    {
        if (channelCount == Channels.Length)
        {
            return [.. Channels.Select(points => ConvertedTo(points, rateHz))];
        }

        short[] monoPoints = MonoPointsAt(rateHz);
        return [.. Enumerable.Repeat(monoPoints, channelCount)];
    }

    // Points converted to a rate, or as they are where they are at that rate already.
    private short[] ConvertedTo(short[] points, int rateHz)
    {
        return rateHz == RateHz ? points : PointResampler.Resampled(points, rateHz / (double)RateHz);
    }
}
