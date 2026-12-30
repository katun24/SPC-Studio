using SpcStudio.Import;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Turns a song into an AddmusicK MML file. This part finds the commands inside a written note that a remote block can run instead.
public static partial class MmlExporter
{
    private static partial class MidNoteBlocks
    {
        private const int FirstCountedTicks = 1;
        private const int LastCountedTicks = byte.MaxValue;

        private static readonly int[] WaitTimes = [SnesTiming.DefaultWaitTime, SnesTiming.StaccatoWaitTime];
        private static readonly int[] EveryGate = [.. Enumerable.Range(SnesTiming.MinGate, SnesTiming.MaxGate - SnesTiming.MinGate + 1)];

        // Where the last break inside the note at a token stands, or null where it has none a block can take: its last commands, all ones a block may
        // hold, between the pieces straight in front of them and the ties straight behind them that end the note - and none where a tie behind the loop
        // marker or a loop's edge goes on with it, or a bend stands behind the last tie, which would start with the note without that tie.
        private static BreakPlace? BreakPlaceIn(List<string> tokens, int noteIndex)
        {
            BreakPlace? lastPlace = null;
            int groupStart = noteIndex;
            int commandStart = AfterTies(tokens, noteIndex + 1);

            while (NextDurationIndex(tokens, commandStart) is int tailStart && WrittenTokens.IsTie(tokens[tailStart]))
            {
                var commands = tokens[commandStart..tailStart];
                if (commands.Any(token => token == WrittenTokens.LoopMarker || WrittenTokens.IsLoopEdge(token)))
                {
                    return null;
                }

                int tailEnd = AfterTies(tokens, tailStart);
                bool canBlockHoldCommands = commands.All(token => KeyOnBlocks.FamilyOf(token) != KeyOnBlocks.CommandFamily.None);
                lastPlace = canBlockHoldCommands ? new BreakPlace(groupStart, commandStart, tailStart, tailEnd) : null;
                groupStart = tailStart;
                commandStart = tailEnd;
            }

            bool isBentInTail = commandStart < tokens.Count && tokens[commandStart] == WrittenTokens.BendCommand;
            return isBentInTail ? null : lastPlace;
        }

        // The break a timer block can take at a place inside the note at a token, or null where it cannot: the note's only break, the timer firing on the
        // commands' own tick, the note written whole keyed off where its pieces are, and no second fire before the next key-on or, where none follows in
        // its stretch, the note's end.
        private static NoteBreak? TimerBreakAt(List<string> tokens, int noteIndex, BreakPlace place, int? nextKeyOnIndex, int? gate)
        {
            if (place.GroupStart != noteIndex)
            {
                return null;
            }

            int breakTicks = TicksBetween(tokens, noteIndex, place.CommandStart);
            int tailTicks = TicksBetween(tokens, place.TailStart, place.TailEnd);
            int noteTicks = breakTicks + tailTicks;
            var wholePieces = MmlDurationEncoding.SplitRunIntoTiedPieces(noteTicks);
            if (CountedTicksFiringAt(wholePieces, breakTicks) is not int countedTicks || !DoesWholeNoteKeyOffAlike(noteTicks, tailTicks, gate))
            {
                return null;
            }

            int ticksToNextKeyOn = nextKeyOnIndex is int nextIndex ? TicksBetween(tokens, noteIndex, nextIndex) : noteTicks;
            if (ticksToNextKeyOn > countedTicks + MmlRemoteCall.TimerPeriod)
            {
                return null;
            }

            return BreakWrittenAs(tokens, place, MmlRemoteCall.Timed, countedTicks, [noteTicks], null);
        }

        // The break a block before the key-off can take at a place, or null where it cannot: a note at the full gate whose
        // commands stand ahead of its key-off and in the last piece it is written in, parted by its octave stated again where AddmusicK's own split would
        // end in a piece too short.
        private static NoteBreak? BeforeKeyOffBreakAt(List<string> tokens, BreakPlace place, int? gate, int octave)
        {
            int tailTicks = TicksBetween(tokens, place.TailStart, place.TailEnd);
            if (gate != SnesTiming.MaxGate || tailTicks <= WaitTimes.Max() || tailTicks >= MmlDurationEncoding.MaxTicksWithoutAutoTies)
            {
                return null;
            }

            int runTicks = TicksBetween(tokens, place.GroupStart, place.CommandStart) + tailTicks;
            int lastPieceTicks = MmlDurationEncoding.LastTiedPieceTicks(runTicks);
            if (lastPieceTicks <= tailTicks)
            {
                lastPieceTicks = tailTicks < MmlDurationEncoding.TicksPerAutoTiedPiece ? MmlDurationEncoding.TicksPerAutoTiedPiece : MmlDurationEncoding.MaxTicksWithoutAutoTies;
                return BreakWrittenAs(tokens, place, MmlRemoteCall.BeforeKeyOff, tailTicks - 1, [runTicks - lastPieceTicks, lastPieceTicks], octave);
            }

            return BreakWrittenAs(tokens, place, MmlRemoteCall.BeforeKeyOff, tailTicks - 1, [runTicks], null);
        }

        // The break at a place under a trigger type and its tick count, its pieces written as the runs given, the octave stated between them where it is
        // what parts them.
        private static NoteBreak BreakWrittenAs(List<string> tokens, BreakPlace place, int triggerType, int tickCount, int[] unbrokenRuns, int? partingOctave)
        {
            var commands = tokens[place.CommandStart..place.TailStart];
            int tailTicks = TicksBetween(tokens, place.TailStart, place.TailEnd);
            int bytesSplit = BytesOfRuns([TicksBetween(tokens, place.GroupStart, place.CommandStart), tailTicks]) + commands.Sum(WrittenTokens.CompiledBytesOf);
            var partingTokens = partingOctave is int octave ? LoopCompression.PartingTokens(octave) : [];
            var unbrokenTokens = unbrokenRuns.Skip(1).SelectMany(runTicks => partingTokens.Append(WrittenTokens.Tie(runTicks)))
                .Prepend(WrittenTokens.RunOfLength(WrittenTokens.RunSpellingOf(tokens[place.GroupStart]), unbrokenRuns[0]));

            return new NoteBreak(
                triggerType, string.Join(' ', commands), tickCount, tailTicks, string.Join(' ', unbrokenTokens), place.GroupStart, place.TailEnd - 1, bytesSplit - BytesOfRuns(unbrokenRuns));
        }

        // An estimate of the bytes runs of a note's ticks compile to one behind the other, from no duration in force.
        private static int BytesOfRuns(IEnumerable<int> runs)
        {
            int durationInForce = MmlDurationEncoding.NoDurationTicks;
            return runs.Sum(runTicks => MmlDurationEncoding.EstimatedRunBytes(runTicks, ref durationInForce));
        }

        // Whether a block before the key-off would leave something changed by running in a rest between two tokens, the first of them standing behind a note
        // it ran in: the rest long enough for it, and behind a note it did not run in or a command that set what it sets, or the block fading for longer than
        // it runs ahead of the rest's end.
        private static bool DoesFireChangeRestBetween(List<string> tokens, int firstIndex, int endIndex, NoteBreak noteBreak)
        {
            var blockCommands = WrittenTokens.Split(noteBreak.BlockText);
            var blockFamilies = blockCommands.Select(KeyOnBlocks.FamilyOf).ToHashSet();
            bool doesFireChange = blockCommands.Any(command => FadeTicksOf(command) >= noteBreak.TailTicks);

            for (int tokenIndex = firstIndex; tokenIndex < endIndex; tokenIndex++)
            {
                string token = tokens[tokenIndex];
                if (WrittenTokens.IsRest(token))
                {
                    if (doesFireChange && LastPieceTicksFrom(tokens, tokenIndex, endIndex) > noteBreak.TailTicks)
                    {
                        return true;
                    }

                    continue;
                }

                bool doesInstrumentSetSame = token[0] == '@' && (blockFamilies.Contains(KeyOnBlocks.CommandFamily.Envelope) || blockFamilies.Contains(KeyOnBlocks.CommandFamily.Noise));
                doesFireChange |= WrittenTokens.IsNote(token) || blockFamilies.Contains(KeyOnBlocks.FamilyOf(token)) || doesInstrumentSetSame;
            }

            return false;
        }

        // The ticks a volume or pan fade runs, or null where the command is neither.
        private static int? FadeTicksOf(string command)
        {
            if (PanFadeName.IsNameOf(command))
            {
                return PanFadeName.ArgumentsOf(command).First();
            }

            int commaIndex = command.IndexOf(',');
            return WrittenTokens.IsLettered(command, 'v') && commaIndex > 0 ? int.Parse(command.AsSpan(1, commaIndex - 1)) : null;
        }

        // The ticks of the last piece AddmusicK writes for the note at a token, behind the last command inside it.
        private static int LastPieceTicksOf(List<string> tokens, int noteIndex)
        {
            int groupStart = noteIndex;
            while (NextDurationIndex(tokens, AfterTies(tokens, groupStart + 1)) is int nextDuration && WrittenTokens.IsTie(tokens[nextDuration]))
            {
                groupStart = nextDuration;
            }

            return MmlDurationEncoding.LastTiedPieceTicks(TicksBetween(tokens, groupStart, AfterTies(tokens, groupStart + 1)));
        }

        // The ticks of the last piece AddmusicK writes for the rests and ties standing straight from a token on, up to another.
        private static int LastPieceTicksFrom(List<string> tokens, int firstIndex, int endIndex)
        {
            int runTicks = tokens[firstIndex..endIndex].TakeWhile(token => WrittenTokens.IsRest(token) || WrittenTokens.IsTie(token)).Sum(token => WrittenTokens.TicksOf(token) ?? 0);
            return MmlDurationEncoding.LastTiedPieceTicks(runTicks);
        }

        // The index past the ties standing straight from an index on.
        private static int AfterTies(List<string> tokens, int firstIndex)
        {
            int index = firstIndex;
            while (index < tokens.Count && WrittenTokens.IsTie(tokens[index]))
            {
                index++;
            }

            return index;
        }

        // The index of the first note, rest or tie from an index on, or null where none follows.
        private static int? NextDurationIndex(List<string> tokens, int firstIndex)
        {
            for (int index = firstIndex; index < tokens.Count; index++)
            {
                if (WrittenTokens.TicksOf(tokens[index]) is not null)
                {
                    return index;
                }
            }

            return null;
        }

        // The ticks the notes, rests and ties from one index up to another last.
        private static int TicksBetween(List<string> tokens, int firstIndex, int endIndex)
        {
            return tokens[firstIndex..endIndex].Sum(token => WrittenTokens.TicksOf(token) ?? 0);
        }

        // The count a timer block is armed with to fire that many ticks into a note written as the pieces, or null where no count does: the tick
        // fetches a byte, which the timer does not count.
        private static int? CountedTicksFiringAt(IReadOnlyList<int> pieces, int fireTick)
        {
            for (int countedTicks = FirstCountedTicks; countedTicks <= LastCountedTicks; countedTicks++)
            {
                var tick = SnesTiming.TickAfterCountedTicks(0, pieces, countedTicks);
                if (tick == fireTick)
                {
                    return countedTicks;
                }

                if (tick is null || tick > fireTick)
                {
                    return null;
                }
            }

            return null;
        }

        // Whether a note written whole is keyed on as long as written with its tail tied on, under its gate or every gate where it is not known, and
        // under either wait time, the light staccato being the song's.
        private static bool DoesWholeNoteKeyOffAlike(int noteTicks, int tailTicks, int? gate)
        {
            int[] gates = gate is int knownGate ? [knownGate] : EveryGate;
            return gates.All(eachGate => WaitTimes.All(waitTime =>
                SnesTiming.KeyOnTicks(noteTicks, eachGate, tailTicks, waitTime) == SnesTiming.KeyOnTicks(noteTicks, eachGate, null, waitTime)));
        }

        // Where a break stands inside a written note: the first of the pieces straight in front of its commands, its first command, the first tie behind
        // them, and the token past the note's last tie.
        private readonly record struct BreakPlace(int GroupStart, int CommandStart, int TailStart, int TailEnd);

        // A break inside a note a block can take: the trigger type it takes, its commands as one text, the tick count the type is armed with, the ticks from
        // the commands to the note's end, the pieces around it written without it, the first and last tokens that text stands for, and the bytes it saves.
        private sealed record NoteBreak(
            int TriggerType, string BlockText, int TickCount, int TailTicks, string UnbrokenText, int FirstTokenIndex, int LastTokenIndex, int BytesSaved)
        {
            // Whether another break is taken by the same arm as this one.
            public bool IsUnderSameArmAs(NoteBreak? other)
            {
                return other is not null && other.TriggerType == TriggerType && other.BlockText == BlockText && other.TickCount == TickCount;
            }
        }
    }
}
