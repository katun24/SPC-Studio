using SpcStudio.Model;

namespace SpcStudio.Export;

// Turns a song into an AddmusicK MML file. This part holds the runs of notes whose release a key-off remote block writes in place of each note's own:
// finding them, and what they change in a channel's notes and commands.
public static partial class MmlExporter
{
    // A note of a run as it is written: its start, the length and gate it is written under, the tick its release starts at, the tick the rest
    // behind it is cut at, null where it is not, and the ticks inside that rest it goes on from as a tie.
    private sealed record ReleaseNote(int StartTick, int LengthTicks, int Gate, int ReleaseTick, int? RestCutTick, IReadOnlyList<int> RestTieTicks);

    // A run of notes one key-off block writes the release of: the tick it is armed at, the tick it ends at and the tick it is cleared at, null where it
    // is left armed, its notes, the starts of the notes the block leaves its release in the envelope of, the block's commands, and the bytes it saves
    // once its arm, its clear and the q around it are paid for.
    private sealed record ReleaseRun(
        int ArmTick, int EndTick, int? ClearTick, IReadOnlyList<ReleaseNote> Notes, IReadOnlyList<int> EnvelopeResetTicks, string BlockText, int NetBytesSaved) : IBlockRun;

    // Each channel's runs of notes whose release a key-off block writes, and what they change in the channel's notes and commands.
    private static partial class ReleaseRuns
    {
        private const string ArmPlaceholderOpening = "(!0,3,";
        private const string ArmPlaceholderClosing = ")";
        private const int RunEdgeCount = 2;

        // How much of what timed blocks are estimated to save is left once loops, found before them, part their runs.
        private const double TimedSavingShareKeptInLoops = 2.0 / 3;

        private static readonly int RunEdgeBytes = RunEdgeCount * (SongDataSize.RemoteCallBytes + SongDataSize.QByteBytes + SongDataSize.DurationByteBytes);

        // No run on any channel.
        public static IReadOnlyList<ReleaseRun>[] NoneOnAnyChannel()
        {
            return [.. Enumerable.Range(0, Song.DriverChannelCount).Select(_ => (IReadOnlyList<ReleaseRun>)[])];
        }

        // Every channel's runs worth arming under the options, a run that a timed block inside its notes would save more than being left out, and a block
        // whose runs together do not pay for writing it once being dropped with them.
        public static IReadOnlyList<ReleaseRun>[] ForEachChannel(Song song, MmlExportOptions options, IReadOnlyList<ArpeggioRun>[] arpeggioRunsByChannel)
        {
            var runsByChannel = Enumerable.Range(0, Song.DriverChannelCount).Select(channel => Found(song, channel, options, arpeggioRunsByChannel[channel])).ToArray();
            if (options.RepeatedMidNoteCommandsAsRemoteCode && runsByChannel.Any(runs => runs.Count > 0))
            {
                double timedShareKept = options.Loops ? TimedSavingShareKeptInLoops : 1;
                var channelsWithoutRuns = WrittenChannelsWithoutReleaseRuns(song, options, arpeggioRunsByChannel);
                foreach (var (channel, header, body) in channelsWithoutRuns.Where(written => runsByChannel[written.Channel].Count > 0))
                {
                    var bytesSavedBetween = MidNoteBlocks.EstimatedBytesSavedBetween(header, body, song.IsLooping);
                    runsByChannel[channel].RemoveAll(run => bytesSavedBetween(run.ArmTick, run.EndTick) * timedShareKept > run.NetBytesSaved);
                }
            }

            return [.. RunsOfPayingBlocks(runsByChannel)];
        }

        // The blocks the runs arm, each once, in the order the channels first arm them.
        public static List<string> BlocksOf(IReadOnlyList<ReleaseRun>[] runsByChannel)
        {
            return [.. runsByChannel.SelectMany(runs => runs).Select(run => run.BlockText).Distinct()];
        }

        // What stands for the arm of the block at an index of the blocks until the block's number is known.
        public static string ArmPlaceholder(int blockIndex)
        {
            return ArmPlaceholderOpening + blockIndex + ArmPlaceholderClosing;
        }

        // Whether a token stands for the arm of a block until its number is known.
        public static bool IsArmPlaceholder(string token)
        {
            return token.StartsWith(ArmPlaceholderOpening, StringComparison.Ordinal);
        }

        // A note as a channel's runs write it: at the length and gate its run gives it, bending as it did, or as it is where it is in none.
        public static Note WrittenNote(Note note, IReadOnlyList<ReleaseRun> runs)
        {
            foreach (var run in runs)
            {
                foreach (var releaseNote in run.Notes)
                {
                    if (releaseNote.StartTick == note.StartTick)
                    {
                        return WrittenAs(note, releaseNote);
                    }
                }
            }

            return note;
        }

        // A note at the length and gate a run writes it at, bending as it did.
        private static Note WrittenAs(Note note, ReleaseNote releaseNote)
        {
            return (note with { LengthTicks = releaseNote.LengthTicks, Gate = releaseNote.Gate }).WithBends(note.Bends);
        }

        // A channel's commands with its runs in place: each run's notes' own release taken out, the block armed where the run starts and cleared where it
        // is, and the envelope reset where the block leaves its release behind, in tick order and in the fixed order within a tick.
        public static IEnumerable<TimedCommand> CommandsUnder(IEnumerable<TimedCommand> commands, IReadOnlyList<ReleaseRun> runs, IReadOnlyList<string> blocks)
        {
            var releaseTicks = runs.SelectMany(run => run.Notes).Select(note => note.ReleaseTick).ToHashSet();
            var arms = runs.Select(run => ArmCommand(run.ArmTick, run.BlockText, blocks));
            var clears = runs.Select(run => run.ClearTick).OfType<int>().Select(tick => new TimedCommand(tick, ReleaseClearOrder, HoldOffName.Write()));
            var envelopeResets = runs.SelectMany(run => run.EnvelopeResetTicks).Select(tick => new TimedCommand(tick, EnvelopeRestoreOrder, EnvResetName.Write()));

            return commands.Where(command => command.SortOrder != EnvelopeOrder || !releaseTicks.Contains(command.Tick))
                .Concat(arms)
                .Concat(clears)
                .Concat(envelopeResets)
                .OrderBy(command => command.Tick)
                .ThenBy(command => command.SortOrder);
        }

        // The ticks the rests behind a channel's run notes are cut at.
        public static HashSet<int> RestCutTicks(IReadOnlyList<ReleaseRun> runs)
        {
            return [.. runs.SelectMany(run => run.Notes).Select(note => note.RestCutTick).OfType<int>()];
        }

        // The ticks inside the rests behind a channel's run notes at which the rest goes on as a tie.
        public static HashSet<int> RestTieTicks(IReadOnlyList<ReleaseRun> runs)
        {
            return [.. runs.SelectMany(run => run.Notes).SelectMany(note => note.RestTieTicks)];
        }

        // The tick the sound of the note at an index can last to: the next note's start or the song's end where a run writes the note, whose voice rings on
        // into the rest behind it, and the note's own end where none does.
        public static int RingEndTick(Song song, List<Note> notes, int noteIndex, IReadOnlyList<ReleaseRun> runs)
        {
            var note = notes[noteIndex];
            bool isWrittenByRun = runs.SelectMany(run => run.Notes).Any(releaseNote => releaseNote.StartTick == note.StartTick);
            return isWrittenByRun ? NextStartTick(song, notes, noteIndex) : note.EndTick();
        }

        // Whether a run clears both slots at the song's end, which every pass after the first starts behind.
        public static bool IsAnyClearedAt(IReadOnlyList<ReleaseRun> runs, int songEndTick)
        {
            return runs.Any(run => run.ClearTick == songEndTick);
        }

        // The arm of the block a run holds across the loop marker, written again just after it where the song's end leaves the slot cleared.
        public static IEnumerable<TimedCommand> ArmRestatement(IReadOnlyList<ReleaseRun> runs, IReadOnlyList<string> blocks, int loopTick)
        {
            return runs.Where(run => DoesCrossLoopMarker(run.ArmTick, run.ClearTick, loopTick)).Select(run => ArmCommand(loopTick, run.BlockText, blocks));
        }

        // The arm of a block at a tick.
        private static TimedCommand ArmCommand(int tick, string blockText, IReadOnlyList<string> blocks)
        {
            return new TimedCommand(tick, ReleaseArmOrder, ArmPlaceholder(IndexOf(blocks, blockText)));
        }

        // Whether a run armed and cleared at the ticks holds its block across the loop marker, so that its arm is written again just after it, one never
        // cleared arriving there armed.
        private static bool DoesCrossLoopMarker(int armTick, int? clearTick, int markerTick)
        {
            return armTick < markerTick && markerTick < clearTick;
        }

        // The index of a block among the blocks.
        private static int IndexOf(IReadOnlyList<string> blocks, string blockText)
        {
            for (int blockIndex = 0; blockIndex < blocks.Count; blockIndex++)
            {
                if (blocks[blockIndex] == blockText)
                {
                    return blockIndex;
                }
            }

            throw new InvalidOperationException("A release run arms a block that is not among the blocks.");
        }

        // The runs on one channel that save bytes under the options: each stretch of notes one after another that can each take the same block, the
        // notes whose sound it does not reach included wherever they stand in it, kept where it saves once its arms, its clear and the envelope resets it
        // needs are paid for.
        private static List<ReleaseRun> Found(Song song, int channel, MmlExportOptions options, IReadOnlyList<ArpeggioRun> arpeggioRuns)
        {
            var notes = PlayedNotes(song, channel).ToList();
            var candidates = Candidates(song, channel, options, notes, arpeggioRuns);
            var restoreTicks = EnvelopeMap.For(song, channel).RestoreTicks().ToHashSet();
            int markerTick = LoopMarkerTick(song);
            var runs = new List<ReleaseRun>();

            for (int firstIndex = 0; firstIndex < notes.Count;)
            {
                if (candidates[firstIndex] is not { Note: { } firstNote, BlockText: { } blockText })
                {
                    firstIndex++;
                    continue;
                }

                int lastIndex = firstIndex;
                int lastReleaseIndex = firstIndex;
                while (lastIndex + 1 < notes.Count && candidates[lastIndex + 1] is { } nextCandidate && (nextCandidate.BlockText ?? blockText) == blockText)
                {
                    lastIndex++;
                    lastReleaseIndex = nextCandidate.Note is null ? lastReleaseIndex : lastIndex;
                }

                // Whether a note another block's release can start a run with follows the stretch, so the run ends behind the notes it cannot reach
                // rather than in front of them.
                bool isAnotherReleaseNext = lastIndex + 1 < notes.Count && candidates[lastIndex + 1] is { Note: not null };
                lastIndex = isAnotherReleaseNext ? lastIndex : lastReleaseIndex;

                var runCandidates = candidates[firstIndex..(lastIndex + 1)].OfType<ReleaseCandidate>().ToList();
                int endTick = NextStartTick(song, notes, lastIndex);
                int? clearTick = IsLeftArmedAtEnd(song, firstNote.StartTick, endTick) ? null : endTick;
                var envelopeResetTicks = runCandidates.Select(candidate => candidate.EnvelopeResetTick).OfType<int>().ToList();
                int restoreCount = notes[(firstIndex + 1)..(lastIndex + 1)].Count(note => restoreTicks.Contains(note.StartTick));
                int resetBytes = EnvelopeResetsBytes(restoreCount + envelopeResetTicks.Count) - EnvelopeResetsBytes(restoreCount);
                int restatementBytes = DoesCrossLoopMarker(firstNote.StartTick, clearTick, markerTick) ? SongDataSize.RemoteCallBytes : 0;
                int netBytesSaved = BytesSavedByNotes(runCandidates, endTick) - RunEdgeBytes - restatementBytes - resetBytes;
                if (netBytesSaved > 0)
                {
                    var runNotes = runCandidates.Select(candidate => candidate.Note).OfType<ReleaseNote>().ToList();
                    runs.Add(new ReleaseRun(firstNote.StartTick, endTick, clearTick, runNotes, envelopeResetTicks, blockText, netBytesSaved));
                }

                firstIndex = lastIndex + 1;
            }

            return runs;
        }

        // The start of the note behind the one at an index, or the song's end where none is.
        private static int NextStartTick(Song song, List<Note> notes, int noteIndex)
        {
            return noteIndex + 1 < notes.Count ? notes[noteIndex + 1].StartTick : song.EndTick;
        }

        // Whether a run armed at a tick and ending at another needs no clear: it ends at the song's end, and the song stops there or loops back into the
        // run or onto its arm.
        private static bool IsLeftArmedAtEnd(Song song, int armTick, int endTick)
        {
            return endTick == song.EndTick && (!song.IsLooping || armTick <= song.LoopTick);
        }

        // An estimate of the bytes notes one after another up to a tick take less under a block than written with their own releases.
        private static int BytesSavedByNotes(List<ReleaseCandidate> candidates, int endTick)
        {
            int plainBytes = MmlDurationEncoding.EstimatedRunsBytes([.. candidates.SelectMany(candidate => candidate.PlainPieceTicks)], endTick);
            int writtenBytes = MmlDurationEncoding.EstimatedRunsBytes([.. candidates.SelectMany(candidate => candidate.WrittenPieceTicks)], endTick);
            return plainBytes - writtenBytes + candidates.Sum(candidate => candidate.ReleaseCommandBytes);
        }
    }
}
