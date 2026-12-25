using SpcStudio.Model;

namespace SpcStudio.Import;

// The channels' echo sends an import reads as the one byte the driver holds them in, a bit to each channel.
internal static class ChannelEchoSends
{
    // Writes the driver channels' echo sends onto the song from the byte as it stands from each tick on, the last at a tick counting, a channel still on
    // after the last reaching the roll's end.
    public static void WriteToSong(Song song, IReadOnlyList<(int Tick, int SendMask)> masks)
    {
        song.SetChannelEchoFromChanges([.. Enumerable.Range(0, Song.DriverChannelCount).Select(channel => ChangesOf(channel, masks))]);
    }

    // One channel's changes, written only where its own bit moves.
    private static List<LaneValueChange> ChangesOf(int channel, IReadOnlyList<(int Tick, int SendMask)> masks)
    {
        var bits = masks.Select(mask => new LanePoint<int>(mask.Tick, [SnesDspRegister.HasVoiceBit(mask.SendMask, channel) ? Song.ChannelEchoOn : Song.ChannelEchoOff], 0));
        return [.. LaneFadeReader.Moves(bits).Select(move => new LaneValueChange(move.Tick, move.Values[0]))];
    }
}
