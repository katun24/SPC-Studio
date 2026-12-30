using SpcStudio.Audio;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Turns a song into an AddmusicK MML file. This part holds where a tail that has fallen silent ends: sooner than at the next note where that takes fewer
// bytes.
public static partial class MmlExporter
{
    // The song with each heard tail as the longer note that plays it, ended at the tick that takes the fewest bytes among those it is silent by.
    private static Song WithTailsEndedInFewestBytes(Song song, MmlExportOptions options)
    {
        var lengthened = TailNotes.WithTailsAsLongerNotes(song, options);
        if (ReferenceEquals(lengthened, song))
        {
            return song;
        }

        var tempo = TempoMap.For(lengthened);
        var staccato = ChangeMap.ForStaccato(lengthened);
        for (int channel = 0; channel < song.ChannelCount; channel++)
        {
            var notes = song.Notes(channel);
            if (!notes.Any(TailNotes.HasTail))
            {
                continue;
            }

            var longerNotes = lengthened.Notes(channel);

            // Every tick a piece of a note or a rest can start at, in order: the notes' own starts and ends and the channel's commands.
            var pieceTicks = longerNotes.SelectMany(note => new[] { note.StartTick, note.EndTick() })
                .Concat(ChannelCommands(lengthened, channel, options).Select(command => command.Tick))
                .Append(LoopMarkerTick(lengthened))
                .Append(lengthened.EndTick)
                .Distinct()
                .Order()
                .ToList();
            lengthened.SetChannelNotes(channel, [.. longerNotes.Zip(notes, (longerNote, note) => IsTailPlayedBy(longerNote, note) ? EndedInFewestBytes(longerNote, pieceTicks) : longerNote)]);
        }

        return lengthened;

        // Whether a note's tail is heard, the longer note playing it.
        bool IsTailPlayedBy(Note longerNote, Note note)
        {
            return TailNotes.HasTail(note) && !TailNotes.HasTail(longerNote);
        }

        // A longer note ended so, or as it is where it is heard to its end or takes no fewer bytes ended sooner.
        Note EndedInFewestBytes(Note note, List<int> pieceTicks)
        {
            if (lengthened.InstrumentOf(note) is not { } instrument || NoteSilence.TicksUntilSilent(tempo, note, instrument) is not { } silentTicks)
            {
                return note;
            }

            int tailTick = note.Envelopes[^1].OffsetTicks;
            var waitTimes = SnesTiming.WaitTimesFrom(staccato, note.StartTick);

            // The ticks the note's pieces start at, and behind it the piece its last length can be left in force for.
            var ticksThrough = pieceTicks.SkipWhile(tick => tick < note.StartTick).TakeWhile(tick => tick <= note.EndTick()).ToList();
            int nextPieceEndTick = pieceTicks.Find(tick => tick > note.EndTick());
            int endTick = Math.Max(nextPieceEndTick, note.EndTick());

            // An estimate of the note's bytes ended after a number of ticks, a rest filling what is left of it.
            int BytesEndedAfter(int lengthTicks)
            {
                return MmlDurationEncoding.EstimatedRunsBytes([.. ticksThrough.Append(note.StartTick + lengthTicks).Where(tick => tick < endTick).Distinct().Order()], endTick);
            }

            // Every length the note can have, its own first and then from the longest down, its last piece alone cutting it.
            int fewestBytesLength = Enumerable.Range(tailTick + 1, note.LengthTicks - tailTick)
                .Reverse()
                .Where(lengthTicks => lengthTicks == note.LengthTicks || KeyOnTicksEndedAfter(lengthTicks) >= silentTicks)
                .MinBy(BytesEndedAfter);
            return fewestBytesLength < note.LengthTicks ? note.CutToSpan(note.StartTick, fewestBytesLength) : note;

            // How long the note keys on for ended after a number of ticks.
            int KeyOnTicksEndedAfter(int lengthTicks)
            {
                int lastPieceStartTick = ticksThrough.Last(tick => tick < note.StartTick + lengthTicks);
                return SnesTiming.KeyOnTicks(lengthTicks, note.Gate, note.StartTick + lengthTicks - lastPieceStartTick, waitTimes);
            }
        }
    }
}
