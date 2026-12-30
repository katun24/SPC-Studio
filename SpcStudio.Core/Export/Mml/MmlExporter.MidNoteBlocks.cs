using SpcStudio.Import;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Turns a song into an AddmusicK MML file. This part holds the remote blocks the export writes for commands runs of notes repeat inside themselves.
public static partial class MmlExporter
{
    // The commands every note of a run writes at the same point inside itself, counted from its start or from its end, written once in a remote block
    // armed in front of the run, each note then written without them.
    private static partial class MidNoteBlocks
    {
        private const string OrdinarySlotClearCommand = "(!!1)";

        // Every channel's body with its runs armed, and the blocks themselves, shared by every channel needing the same commands and numbered from the
        // first number in the order they are first used.
        public static (List<string> Bodies, List<string> Definitions) Apply(IReadOnlyList<(string Header, string Body)> channels, bool doesSongLoop, int firstNumber)
        {
            // The octave the parser holds where the next channel starts, which it carries over from the one before.
            int octaveAtStart = SnesPitch.MmlStartOctave;
            var octavesAtBodyStart = new List<int>();

            var (bodies, definitions) = ChannelsWithBlockRuns<ParsedChannel, MidNoteRun>(
                channels,
                firstNumber,
                (headerTokens, writtenTokens, labelStatesLeft) =>
                {
                    var tokens = TremoloTies.Joined(writtenTokens);
                    octavesAtBodyStart.Add(OctaveAfterAll(headerTokens, octaveAtStart));
                    var parsedChannel = ParseChannel(headerTokens, tokens, labelStatesLeft, octaveAtStart, doesSongLoop);
                    octaveAtStart = OctaveAfterAll(tokens, octavesAtBodyStart[^1]);
                    return parsedChannel;
                },
                PlanRuns,
                WriteChannel);
            return ([.. bodies.Select((body, index) => string.Join(' ', TremoloTies.Parted(WrittenTokens.Split(body), octavesAtBodyStart[index])))], definitions);
        }

        // An estimate of the bytes this pass saves on the notes keying on from one tick up to another in a channel's text with no block armed in it yet.
        public static Func<int, int, int> EstimatedBytesSavedBetween(string header, string body, bool doesSongLoop)
        {
            var channel = ParseChannel(WrittenTokens.Split(header), TremoloTies.Joined(WrittenTokens.Split(body)), new KeyOnBlocks.LabelStatesLeft(), SnesPitch.MmlStartOctave, doesSongLoop);
            var startTicks = new List<int>(channel.KeyOns.Count);
            int tick = 0;
            int tokenIndex = 0;
            foreach (var keyOn in channel.KeyOns)
            {
                tick += TicksBetween(channel.Tokens, tokenIndex, keyOn.TokenIndex);
                tokenIndex = keyOn.TokenIndex;
                startTicks.Add(tick);
            }

            return (fromTick, toTick) =>
                PlanRuns(channel with { KeyOns = [.. channel.KeyOns.Where((_, keyOnIndex) => startTicks[keyOnIndex] >= fromTick && startTicks[keyOnIndex] < toTick)] })
                    .Sum(run => run.NetBytesSaved);
        }

        // The octave the parser holds behind some tokens, given the one it held in front of them.
        private static int OctaveAfterAll(IEnumerable<string> tokens, int octaveBefore)
        {
            return tokens.Aggregate(octaveBefore, (octave, token) => WrittenTokens.OctaveAfter(token, octave));
        }

        // A channel's tokens and its key-ons, each with the breaks inside its note a block could take, the labels the channels before it defined followed
        // out of every call.
        private static ParsedChannel ParseChannel(
            List<string> headerTokens, List<string> tokens, KeyOnBlocks.LabelStatesLeft labelStatesLeft, int octaveAtStart, bool doesSongLoop)
        {
            var isSlotFreeBefore = KnownOffBeforeEachToken(
                headerTokens, tokens, labelStatesLeft.IsKeyOffBlockArmedByLabel, IsOrdinarySlotCommand, (_, token) => IsKeyOffArmCommand(token), doesSongLoop);
            var isLegatoOffBefore = KnownOffBeforeEachToken(
                headerTokens, tokens, labelStatesLeft.IsLegatoBitSetByLabel, LegatoName.IsNameOf, (isBitSet, _) => !isBitSet, doesSongLoop);
            var gateBefore = GatesBeforeEachToken(headerTokens, tokens);
            var octaveBefore = OctavesBeforeEachToken(headerTokens, tokens, octaveAtStart);
            var places = KeyOnBlocks.KeyOnPlaces(tokens, labelStatesLeft, _ => false);
            var keyOns = new List<MidNoteKeyOn>();

            for (int placeIndex = 0; placeIndex < places.Count; placeIndex++)
            {
                var (tokenIndex, segmentIndex) = places[placeIndex];
                if (!isSlotFreeBefore[tokenIndex] || BreakPlaceIn(tokens, tokenIndex) is not { } breakPlace)
                {
                    keyOns.Add(new MidNoteKeyOn(tokenIndex, segmentIndex, isSlotFreeBefore[tokenIndex], null, null));
                    continue;
                }

                int? nextKeyOnIndex = placeIndex + 1 < places.Count && places[placeIndex + 1].SegmentIndex == segmentIndex ? places[placeIndex + 1].TokenIndex : null;
                var timerBreak = TimerBreakAt(tokens, tokenIndex, breakPlace, nextKeyOnIndex, gateBefore[tokenIndex]);
                var beforeKeyOffBreak = isLegatoOffBefore[tokenIndex] ? BeforeKeyOffBreakAt(tokens, breakPlace, gateBefore[breakPlace.TailStart], octaveBefore[breakPlace.TailStart]) : null;
                keyOns.Add(new MidNoteKeyOn(tokenIndex, segmentIndex, true, timerBreak, beforeKeyOffBreak));
            }

            return new ParsedChannel(tokens, keyOns);
        }

        // Whether a state of the driver's that is off or on is known to be off in front of each token, followed through a label's definition and out of
        // every call of it, and on every pass - unknown past the marker, or over a looping channel with no marker, where the second pass arrives
        // holding something else.
        private static bool[] KnownOffBeforeEachToken(
            List<string> headerTokens, List<string> tokens, Dictionary<int, bool> isOnLeftByLabel, Func<string, bool> doesSetState, Func<bool, string, bool> stateAfterSetting,
            bool doesSongLoop)
        {
            bool isOnAtStart = headerTokens.Where(doesSetState).Aggregate(false, stateAfterSetting);
            var isOnAfter = KeyOnBlocks.StatesAfterEachToken(tokens, isOnAtStart, isOnLeftByLabel, doesSetState, stateAfterSetting);
            bool isOnAtEnd = tokens.Count > 0 ? isOnAfter[^1] : isOnAtStart;
            int markerIndex = tokens.IndexOf(WrittenTokens.LoopMarker);

            // The first token from which the state is unknown, past the end where it is known throughout.
            int firstUnknownIndex = tokens.Count;
            if (markerIndex >= 0 && isOnAfter[markerIndex] != isOnAtEnd)
            {
                firstUnknownIndex = markerIndex;
            }
            else if (markerIndex < 0 && doesSongLoop && isOnAtStart != isOnAtEnd)
            {
                firstUnknownIndex = 0;
            }

            return [.. Enumerable.Range(0, tokens.Count).Select(tokenIndex => tokenIndex < firstUnknownIndex && !(tokenIndex > 0 ? isOnAfter[tokenIndex - 1] : isOnAtStart))];
        }

        // Whether a token arms or clears the ordinary slot: a key-off block's arm, or the clear of both slots.
        private static bool IsOrdinarySlotCommand(string token)
        {
            return IsKeyOffArmCommand(token) || HoldOffName.IsNameOf(token);
        }

        // The q gate the driver keys each token's note on under, read off the q written last as the parser does, or null past the marker until a q is
        // written, the second pass arriving under whatever q the channel's end left.
        private static int?[] GatesBeforeEachToken(List<string> headerTokens, List<string> tokens)
        {
            int? quantization = headerTokens.Where(WrittenTokens.IsQ).Select(QuantizationOf).DefaultIfEmpty(WrittenTokens.ChannelStartQ).Last();
            var gates = new int?[tokens.Count];

            for (int tokenIndex = 0; tokenIndex < tokens.Count; tokenIndex++)
            {
                string token = tokens[tokenIndex];
                gates[tokenIndex] = quantization is int known ? Note.GateOfQuantization(known) : null;

                if (token == WrittenTokens.LoopMarker)
                {
                    quantization = null;
                }
                else if (WrittenTokens.IsQ(token))
                {
                    quantization = QuantizationOf(token);
                }
            }

            return gates;
        }

        // The q byte a written q states.
        private static int QuantizationOf(string qToken)
        {
            return Convert.ToInt32(qToken[1..], HexRadix);
        }

        // The octave the parser holds in front of each token.
        private static int[] OctavesBeforeEachToken(List<string> headerTokens, List<string> tokens, int octaveAtStart)
        {
            int octave = OctaveAfterAll(headerTokens, octaveAtStart);
            var octaves = new int[tokens.Count];

            for (int tokenIndex = 0; tokenIndex < tokens.Count; tokenIndex++)
            {
                octaves[tokenIndex] = octave;
                octave = WrittenTokens.OctaveAfter(tokens[tokenIndex], octave);
            }

            return octaves;
        }

        // The runs one channel is worth arming, chosen from the first key-on on, each under the trigger type saving more where both would take it.
        private static List<MidNoteRun> PlanRuns(ParsedChannel channel)
        {
            return PlannedRuns(
                channel.KeyOns.Count,
                keyOnIndex => new[] { TimerRunFrom(channel, keyOnIndex), BeforeKeyOffRunFrom(channel, keyOnIndex) }.OfType<MidNoteRun>().MaxBy(run => run.NetBytesSaved),
                run => run.LastKeyOn);
        }

        // The run of a timer block starting at a key-on: every key-on from it on in its stretch whose note breaks with the same commands at the same
        // count, or null where its note has no break such a block can take.
        private static MidNoteRun? TimerRunFrom(ParsedChannel channel, int firstKeyOn)
        {
            if (channel.KeyOns[firstKeyOn].TimerBreak is not { } firstBreak)
            {
                return null;
            }

            var (lastKeyOn, bytesSaved) = RunExtent(
                channel.KeyOns, firstKeyOn, keyOn => keyOn.SegmentIndex, keyOn => firstBreak.IsUnderSameArmAs(keyOn.TimerBreak) ? keyOn.TimerBreak!.BytesSaved : null);

            return RunOver(firstKeyOn, lastKeyOn, firstBreak, bytesSaved);
        }

        // The run of a block before the key-off starting at a key-on: every key-on from it on in its stretch whose note breaks with the same commands as
        // far from its end, with the notes too short for the block to run in between them, up to a rest the block would change something in - or null
        // where its note has no break such a block can take.
        private static MidNoteRun? BeforeKeyOffRunFrom(ParsedChannel channel, int firstKeyOn)
        {
            if (channel.KeyOns[firstKeyOn].BeforeKeyOffBreak is not { } firstBreak)
            {
                return null;
            }

            // The first token behind the last note the block ran in.
            int lastFireEndIndex = channel.KeyOns[firstKeyOn].TokenIndex;

            // The bytes a key-on's note saves under the block, none where the block does not run in it, or null where the note cannot join the run.
            int? BytesSavedAt(MidNoteKeyOn keyOn)
            {
                if (!keyOn.IsSlotFree || DoesFireChangeRestBetween(channel.Tokens, lastFireEndIndex, keyOn.TokenIndex, firstBreak))
                {
                    return null;
                }

                if (firstBreak.IsUnderSameArmAs(keyOn.BeforeKeyOffBreak))
                {
                    lastFireEndIndex = keyOn.BeforeKeyOffBreak!.LastTokenIndex + 1;
                    return keyOn.BeforeKeyOffBreak.BytesSaved;
                }

                return LastPieceTicksOf(channel.Tokens, keyOn.TokenIndex) > firstBreak.TailTicks ? null : 0;
            }

            var (lastKeyOn, bytesSaved) = RunExtent(channel.KeyOns, firstKeyOn, keyOn => keyOn.SegmentIndex, BytesSavedAt);
            while (!firstBreak.IsUnderSameArmAs(channel.KeyOns[lastKeyOn].BeforeKeyOffBreak))
            {
                lastKeyOn--;
            }

            return RunOver(firstKeyOn, lastKeyOn, firstBreak, bytesSaved);
        }

        // A run of key-ons under the arm a break needs, its own arm and clear taken off the bytes its notes save.
        private static MidNoteRun RunOver(int firstKeyOn, int lastKeyOn, NoteBreak noteBreak, int bytesSaved)
        {
            return new MidNoteRun(firstKeyOn, lastKeyOn, noteBreak, bytesSaved - ArmAndClearCount * SongDataSize.RemoteCallBytes);
        }

        // The channel with its runs armed: each run's notes written without their breaks, the arm in front of its first and the clear behind its last.
        private static string WriteChannel(ParsedChannel channel, List<MidNoteRun> runs, Dictionary<string, int> numbersByBlock)
        {
            var runByFirstToken = runs.ToDictionary(run => channel.KeyOns[run.FirstKeyOn].TokenIndex);
            var lastBreakTokens = runs.Select(run => run.BreakAt(channel.KeyOns[run.LastKeyOn])!.LastTokenIndex).ToHashSet();
            var breakByFirstToken = runs.SelectMany(run => channel.KeyOns[run.FirstKeyOn..(run.LastKeyOn + 1)].Select(run.BreakAt))
                .OfType<NoteBreak>()
                .ToDictionary(noteBreak => noteBreak.FirstTokenIndex);
            var output = new List<string>();

            for (int tokenIndex = 0; tokenIndex < channel.Tokens.Count; tokenIndex++)
            {
                if (runByFirstToken.TryGetValue(tokenIndex, out var startingRun))
                {
                    KeyOnBlocks.InsertInFrontOfNote(output, TickCountArmCommandFor(numbersByBlock[startingRun.BlockText], startingRun.FirstBreak.TriggerType, startingRun.FirstBreak.TickCount));
                }

                if (!breakByFirstToken.TryGetValue(tokenIndex, out var noteBreak))
                {
                    output.Add(channel.Tokens[tokenIndex]);
                    continue;
                }

                output.Add(noteBreak.UnbrokenText);
                tokenIndex = noteBreak.LastTokenIndex;
                if (lastBreakTokens.Contains(tokenIndex))
                {
                    output.Add(OrdinarySlotClearCommand);
                }
            }

            return string.Join(' ', output);
        }

        // A channel's tokens and its key-ons.
        private sealed record ParsedChannel(List<string> Tokens, List<MidNoteKeyOn> KeyOns);

        // One note's key-on as the stream has it: where its first piece is, which stretch of the channel it is in, whether the ordinary slot is free at
        // it, and the break inside it a timer block and a block before the key-off could take, each null where there is none.
        private sealed record MidNoteKeyOn(int TokenIndex, int SegmentIndex, bool IsSlotFree, NoteBreak? TimerBreak, NoteBreak? BeforeKeyOffBreak);

        // A run of consecutive key-ons under the arm the first one's break needs, and the bytes it saves once its own arm and clear are paid for.
        private sealed record MidNoteRun(int FirstKeyOn, int LastKeyOn, NoteBreak FirstBreak, int NetBytesSaved) : IBlockRun
        {
            // The block's commands as one text, which is what tells two blocks apart.
            public string BlockText
            {
                get
                {
                    return FirstBreak.BlockText;
                }
            }

            // The break of a key-on in the run its block takes, or null where the block does not run in its note.
            public NoteBreak? BreakAt(MidNoteKeyOn keyOn)
            {
                return new[] { keyOn.TimerBreak, keyOn.BeforeKeyOffBreak }.FirstOrDefault(FirstBreak.IsUnderSameArmAs);
            }
        }
    }
}
