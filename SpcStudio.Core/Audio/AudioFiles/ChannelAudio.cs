namespace SpcStudio.Audio;

// Audio held as channels of points of one length at a rate: how many points each channel holds, and the channels mixed into one.
public abstract record ChannelAudio(short[][] Channels, int RateHz)
{
    // How many points each channel holds.
    public int PointCount
    {
        get
        {
            return Channels[0].Length;
        }
    }

    // The channels as one: the only one there is, or every channel's points averaged point by point, truncated toward zero.
    public short[] MonoPoints()
    {
        if (Channels.Length == 1)
        {
            return Channels[0];
        }

        var mixed = new short[PointCount];
        for (int i = 0; i < mixed.Length; i++)
        {
            int sum = 0;
            foreach (var points in Channels)
            {
                sum += points[i];
            }

            mixed[i] = (short)(sum / Channels.Length);
        }

        return mixed;
    }
}
