namespace SpcStudio.Audio;

// A file opened in the Audio Editor: its name, and its audio as one channel of points or as a left and a right channel, at the rate they are at.
public sealed record OpenedAudio(string FileName, short[][] Channels, int RateHz) : ChannelAudio(Channels, RateHz)
{
    public const int LeftChannel = 0;
    public const int RightChannel = 1;
    public const int StereoChannelCount = 2;

    // Whether the audio has a left and a right channel.
    public bool IsStereo
    {
        get
        {
            return Channels.Length == StereoChannelCount;
        }
    }

    // Audio of one channel of points.
    public static OpenedAudio Mono(string fileName, short[] points, int rateHz)
    {
        return new OpenedAudio(fileName, [points], rateHz);
    }

    // The same file with its channels mixed into one.
    public OpenedAudio MixedToMono()
    {
        return Mono(FileName, MonoPoints(), RateHz);
    }

    // The points of a run of channels over a run of points, with the rate they are at.
    public CopiedPoints CopiedPointsIn(ChannelRange channels, int firstPoint, int pointCount)
    {
        return new CopiedPoints([.. Channels[channels.First..(channels.Last + 1)].Select(points => points.AsSpan(firstPoint, pointCount).ToArray())], RateHz);
    }

    // The same file with a run of points of a run of channels replaced by points put in there, one run for each channel, every channel then lengthened
    // with silence at its end to the longest.
    public OpenedAudio WithPointsReplaced(ChannelRange channels, int firstPoint, int replacedPointCount, short[][] insertedRuns)
    {
        return WithChannelsEdited(channels, (points, placeInRange) => PointSplice.Replaced(points, firstPoint, replacedPointCount, insertedRuns[placeInRange]));
    }

    // The same file with a run of points taken out of a run of channels, every channel then lengthened with silence at its end to the longest.
    public OpenedAudio WithPointsRemoved(ChannelRange channels, int firstPoint, int pointCount)
    {
        return WithPointsReplaced(channels, firstPoint, pointCount, [.. Enumerable.Repeat(Array.Empty<short>(), channels.Count)]);
    }

    // The same file with points added onto a run of channels from a point, one run for each channel, every channel's sum turned down alike where it would
    // not fit and every channel then lengthened with silence at its end to the longest.
    public OpenedAudio WithPointsMixedIn(ChannelRange channels, int firstPoint, short[][] addedRuns)
    {
        // The runs a channel sounds once mixed: its own points, and the run added from the point where it is one of the channels mixed into.
        IEnumerable<short[]> RunsSoundingIn(short[] points, int channel)
        {
            return channels.Includes(channel) ? [points, PointSplice.StartingAt(addedRuns[channels.PlaceOf(channel)], firstPoint)] : [points];
        }

        return this with { Channels = PaddedToLongest(PointMix.SummedAlike([.. Channels.Select(RunsSoundingIn)])) };
    }

    // The same file cut down to a run of points in every channel.
    public OpenedAudio Trimmed(int firstPoint, int endPoint)
    {
        return this with { Channels = [.. Channels.Select(points => points[firstPoint..endPoint])] };
    }

    // The same file with each of a run of channels made again by an edit given the channel's points and its place in the run, every channel then
    // lengthened with silence at its end to the longest.
    private OpenedAudio WithChannelsEdited(ChannelRange channels, Func<short[], int, short[]> edit)
    {
        short[][] editedChannels = [.. Channels.Select((points, channel) => channels.Includes(channel) ? edit(points, channels.PlaceOf(channel)) : points)];
        return this with { Channels = PaddedToLongest(editedChannels) };
    }

    // Channels each lengthened with silence at its end to the longest of them.
    private static short[][] PaddedToLongest(short[][] channels)
    {
        int longestPointCount = channels.Max(points => points.Length);
        return [.. channels.Select(points => PointSplice.PaddedTo(points, longestPointCount))];
    }
}
