namespace SpcStudio.Model;

// How many channels the song has: the driver's own, which are always there, and the extra ones after them, which play like the rest but which the driver has no room for.
public sealed partial class Song
{
    public const int DriverChannelCount = SnesDspRegister.VoiceCount;
    public const int MaxChannelCount = 32;
    private const int FirstChannelNumber = 1;
    private const string DriverChannelMessage = "Only an extra channel can be deleted.";
    private const string NoRoomForChannelMessage = "The song already has as many channels as it can hold.";

    // The hue each channel's button is drawn at, or null where the channel keeps its own color.
    private readonly List<int?> _channelHues = [];

    // Gives the song the driver's channels and no extra ones.
    public Song()
    {
        SetChannelCount(DriverChannelCount);
    }

    // How many channels the song has, the driver's and the extra ones together.
    public int ChannelCount
    {
        get
        {
            return _notes.Count;
        }
    }

    // Whether the song has room for one more channel.
    public bool CanAddChannel
    {
        get
        {
            return ChannelCount < MaxChannelCount;
        }
    }

    // Whether any extra channel holds a note, a lane change or a lane unit.
    public bool HasExtraChannelContent
    {
        get
        {
            for (int channel = DriverChannelCount; channel < ChannelCount; channel++)
            {
                if (HoldsAnything(channel))
                {
                    return true;
                }
            }

            return false;
        }
    }

    // Whether any channel that does not sound, muted or left out by another's solo, holds a note, a lane change or a lane unit.
    public bool HasSilencedChannelContent
    {
        get
        {
            return SilencedChannels.Any(HoldsAnything);
        }
    }

    // The channels that do not sound.
    private IEnumerable<int> SilencedChannels
    {
        get
        {
            return Enumerable.Range(0, ChannelCount).Where(Muting.IsSilenced);
        }
    }

    // The number a channel is shown and written under, counting from one as people count channels.
    public static int ChannelNumberOf(int channel)
    {
        return channel + FirstChannelNumber;
    }

    // Whether a channel is one past the driver's own.
    public static bool IsExtraChannel(int channel)
    {
        return channel >= DriverChannelCount;
    }

    // Adds a channel after the last, with nothing on it and every base at its default.
    public void AddChannel()
    {
        if (!CanAddChannel)
        {
            throw new InvalidOperationException(NoRoomForChannelMessage);
        }

        InsertEmptyChannel(ChannelCount);
        Muting.AddMember();
    }

    // Takes an extra channel out with everything on it, every channel after it moving down one, and the roll and the markers following.
    public void DeleteChannel(int channel)
    {
        if (!IsExtraChannel(channel))
        {
            throw new ArgumentOutOfRangeException(nameof(channel), DriverChannelMessage);
        }

        int previousRollTicks = RollLengthTicks;
        RemoveChannelContents(channel);
        Muting.RemoveMember(channel);
        FollowRoll(previousRollTicks);
    }

    // A copy of the song with nothing on the channels that do not sound, every channel keeping its number and the markers staying where they are.
    public Song WithoutSilencedChannels()
    {
        var audible = Copy();
        foreach (int channel in SilencedChannels)
        {
            audible.RemoveChannelContents(channel);
            audible.InsertEmptyChannel(channel);
        }

        return audible;
    }

    // Adds channels after the last or deletes the last ones until the song has the number given.
    public void SetChannelCount(int channelCount)
    {
        while (ChannelCount < channelCount)
        {
            AddChannel();
        }

        while (ChannelCount > channelCount)
        {
            DeleteChannel(ChannelCount - 1);
        }
    }

    // The hue a channel's button is drawn at, or null where the channel keeps its own color.
    public int? ChannelHue(int channel)
    {
        return _channelHues[channel];
    }

    // Sets the hue a channel's button is drawn at, or null to give the channel its own color back.
    public void SetChannelHue(int channel, int? hue)
    {
        _channelHues[channel] = hue;
    }

    // Replaces every channel's hue as given.
    public void SetChannelHues(IReadOnlyList<int?> hues)
    {
        for (int channel = 0; channel < ChannelCount; channel++)
        {
            _channelHues[channel] = hues[channel];
        }
    }

    // Puts a channel with nothing on it and every base at its default in at a place, leaving which channels are muted and soloed as it is.
    private void InsertEmptyChannel(int channel)
    {
        _notes.Insert(channel, []);
        _baseChannelVolumes.Insert(channel, SnesVolume.DefaultChannelVolume);
        _channelVolumeChanges.Insert(channel, []);
        _basePans.Insert(channel, SnesVolume.DefaultPanIndex);
        _baseSurrounds.Insert(channel, default);
        _panChanges.Insert(channel, []);
        _channelEchoUnits.Insert(channel, []);
        _channelHues.Insert(channel, null);
    }

    // Takes everything on a channel out with its place, leaving which channels are muted and soloed as it is.
    private void RemoveChannelContents(int channel)
    {
        _notes.RemoveAt(channel);
        _baseChannelVolumes.RemoveAt(channel);
        _channelVolumeChanges.RemoveAt(channel);
        _basePans.RemoveAt(channel);
        _baseSurrounds.RemoveAt(channel);
        _panChanges.RemoveAt(channel);
        _channelEchoUnits.RemoveAt(channel);
        _channelHues.RemoveAt(channel);
    }

    // Whether a channel holds a note or a change on one of its lanes.
    private bool HoldsAnything(int channel)
    {
        return _notes[channel].Count > 0
            || _channelVolumeChanges[channel].Count > 0
            || _panChanges[channel].Count > 0
            || ChannelEchoChanges(channel).Count > 0;
    }
}
