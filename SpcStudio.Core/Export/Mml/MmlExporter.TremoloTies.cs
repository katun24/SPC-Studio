using SpcStudio.Model;

namespace SpcStudio.Export;

// Turns a song into an AddmusicK MML file. This part holds the one-tick tie a tremolo starting inside a note needs in front of it.
public static partial class MmlExporter
{
    // The tie of one tick that keeps a note sounding where a tremolo starts inside it with an amount the driver would take for a note.
    private static class TremoloTies
    {
        public const int TieTicks = 1;

        private static readonly string TieText = WrittenTokens.Tie(TieTicks);

        // Whether a written token is a tremolo whose amount the driver would take for a note.
        public static bool NeedsTieBefore(string token)
        {
            return TremName.IsNameOf(token) && SnesTremolo.IsAmountReadAsNote(TremName.ArgumentsOf(token)[^1]);
        }

        // Tokens with every such tie standing in front of a tremolo's command made one with the note or tie before it again, as they stand where the command is taken into a remote block.
        public static List<string> Joined(IReadOnlyList<string> tokens)
        {
            var joinedTokens = new List<string>(tokens.Count);
            foreach (string token in tokens)
            {
                if (NeedsTieBefore(token) && RunIndexBeforeCommands(joinedTokens) is int tieIndex && joinedTokens[tieIndex] == TieText && WrittenTokens.IsOctaveMark(joinedTokens[tieIndex - 1]))
                {
                    int runIndex = RunIndexBeforeCommands(joinedTokens[..tieIndex])!.Value;
                    int tieStart = BehindBendAt(joinedTokens, runIndex + 1);
                    joinedTokens[runIndex] = WithTicksAdded(joinedTokens[runIndex], TieTicks);
                    joinedTokens.RemoveRange(tieStart, tieIndex + 1 - tieStart);
                }

                joinedTokens.Add(token);
            }

            return joinedTokens;
        }

        // Tokens with the last tick of the note or tie in front of every such tremolo starting inside a note made a tie of its own, given the octave the parser holds in front of the first.
        public static List<string> Parted(IReadOnlyList<string> tokens, int octaveAtStart)
        {
            var partedTokens = new List<string>(tokens.Count);
            int octave = octaveAtStart;
            for (int tokenIndex = 0; tokenIndex < tokens.Count; tokenIndex++)
            {
                string token = tokens[tokenIndex];
                bool startsInsideNote = NeedsTieBefore(token) && tokens.Skip(tokenIndex).FirstOrDefault(IsRunOrLoopEdge) is { } nextRun && WrittenTokens.IsTie(nextRun);
                if (startsInsideNote && RunIndexBeforeCommands(partedTokens) is int runIndex && WrittenTokens.TicksOf(partedTokens[runIndex]) > TieTicks)
                {
                    partedTokens[runIndex] = WithTicksAdded(partedTokens[runIndex], -TieTicks);
                    partedTokens.InsertRange(BehindBendAt(partedTokens, runIndex + 1), LoopCompression.PartingTokens(octave).Append(TieText));
                }

                octave = WrittenTokens.OctaveAfter(token, octave);
                partedTokens.Add(token);
            }

            return partedTokens;
        }

        // A written note, rest or tie a number of ticks longer.
        private static string WithTicksAdded(string run, int addedTicks)
        {
            return WrittenTokens.RunOfLength(WrittenTokens.RunSpellingOf(run), WrittenTokens.TicksOf(run)!.Value + addedTicks);
        }

        // The index behind the bend written at an index, or the index itself where none is.
        private static int BehindBendAt(List<string> tokens, int index)
        {
            return index < tokens.Count && tokens[index] == WrittenTokens.BendCommand ? index + WrittenTokens.BendTokenCount : index;
        }

        // The index of the note, rest or tie that the commands ending a list of tokens stand behind, or null where a loop's edge parts them from it.
        private static int? RunIndexBeforeCommands(List<string> tokens)
        {
            int index = tokens.FindLastIndex(IsRunOrLoopEdge);
            return index >= 0 && WrittenTokens.TicksOf(tokens[index]) is not null ? index : null;
        }

        // Whether a token is a note, rest or tie, or an edge of a loop.
        private static bool IsRunOrLoopEdge(string token)
        {
            return WrittenTokens.TicksOf(token) is not null || WrittenTokens.IsLoopEdge(token);
        }
    }
}
