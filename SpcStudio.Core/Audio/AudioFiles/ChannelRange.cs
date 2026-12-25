namespace SpcStudio.Audio;

// A run of neighboring channels of audio, from a first to a last, the two the same where it is one channel.
public readonly record struct ChannelRange(int First, int Last)
{
    // How many channels the range holds.
    public int Count
    {
        get
        {
            return Last - First + 1;
        }
    }

    // The one channel given.
    public static ChannelRange Only(int channel)
    {
        return new ChannelRange(channel, channel);
    }

    // Every channel of audio with a count of channels.
    public static ChannelRange All(int channelCount)
    {
        return new ChannelRange(0, channelCount - 1);
    }

    // The channels from one to another, whichever is lower first.
    public static ChannelRange Between(int oneChannel, int otherChannel)
    {
        return new ChannelRange(Math.Min(oneChannel, otherChannel), Math.Max(oneChannel, otherChannel));
    }

    // Whether a channel is in the range.
    public bool Includes(int channel)
    {
        return channel >= First && channel <= Last;
    }

    // Where a channel of the range stands in it, the first at zero.
    public int PlaceOf(int channel)
    {
        return channel - First;
    }

    // The range held inside a count of channels.
    public ChannelRange HeldInside(int channelCount)
    {
        int lastChannel = channelCount - 1;
        return new ChannelRange(Math.Clamp(First, 0, lastChannel), Math.Clamp(Last, 0, lastChannel));
    }
}
