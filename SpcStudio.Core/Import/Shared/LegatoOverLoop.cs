namespace SpcStudio.Import;

// What a channel's legato does where the song loops: its last note, running up to the song's end, its note at the loop point, and whether every pass after
// the first runs the one into the other rather than keying it on.
internal readonly record struct LegatoOverLoop(int LastNoteTick, int LoopNoteTick, bool IsBound)
{
    // A channel's legato over the loop, or null where the song does not loop, a rest or a tie stands at the loop point, or a rest ends the channel.
    public static LegatoOverLoop? Of(MmlFile file, MmlChannel channel)
    {
        if (!file.DoesLoop)
        {
            return null;
        }

        var events = channel.Events.ToList();
        int songEndTick = file.Channels.Min(written => written.EndTick);
        var loopStart = MmlLoopPassLayout.LoopStartOf(channel);
        int loopNoteIndex = events.FindIndex(loopStart.EventIndex, channelEvent => channelEvent is MmlNote);
        int lastNoteIndex = events.FindLastIndex(channelEvent => channelEvent is MmlNote && channelEvent.Tick < songEndTick);
        if (loopNoteIndex < 0 || lastNoteIndex < loopNoteIndex || events[loopNoteIndex].Tick != loopStart.Tick || ((MmlNote)events[lastNoteIndex]).EndTick < songEndTick)
        {
            return null;
        }

        // The toggles written behind the last note, which the driver reads on the first channel alone.
        bool isFirstChannel = file.Channels.All(written => written.Number >= channel.Number);
        int togglesBehindEnd = isFirstChannel ? events.Count(channelEvent => channelEvent is MmlLegato && channelEvent.Tick == songEndTick) : 0;
        int togglesBeforeLoopNote = events[loopStart.EventIndex..loopNoteIndex].Count(channelEvent => channelEvent is MmlLegato);
        var bitsAtSongEnd = LegatoBits.AtCutsOf(events, lastNoteIndex, songEndTick, LegatoBits.IsBitSetAtEach(events)[lastNoteIndex]);
        return new LegatoOverLoop(events[lastNoteIndex].Tick, loopStart.Tick, bitsAtSongEnd.Toggle(togglesBehindEnd + togglesBeforeLoopNote).DoesAbandonCuts);
    }

    // Whether the note starting at a tick is one of the two the legato binds over the loop.
    public bool DoesBind(int noteTick)
    {
        return IsBound && (noteTick == LastNoteTick || noteTick == LoopNoteTick);
    }
}
