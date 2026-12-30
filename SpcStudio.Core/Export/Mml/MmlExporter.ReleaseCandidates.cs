using System.Collections.Immutable;
using SpcStudio.Audio;
using SpcStudio.Model;

namespace SpcStudio.Export;

// Turns a song into an AddmusicK MML file. This part holds which notes can have their release written by a key-off remote block, and the length and gate
// each is then written at.
public static partial class MmlExporter
{
    // What each note of a channel would be written as under a key-off block.
    private static partial class ReleaseRuns
    {
        private const int NoRelease = -1;

        // Each note's release written by a key-off block under the options, a note whose sound the block does not reach as one with no release, or null
        // where the note cannot join a run.
        private static ReleaseCandidate?[] Candidates(Song song, int channel, MmlExportOptions options, List<Note> notes, IReadOnlyList<ArpeggioRun> arpeggioRuns)
        {
            var shape = options.HeldNoteShapeWritten();
            var commands = ChannelCommands(song, channel, options).ToList();
            int markerTick = LoopMarkerTick(song);
            var breakTicks = commands.Select(command => command.Tick).Append(markerTick).Distinct().Order().ToList();
            var slots = ChannelSlots.For(song, channel, shape);
            var staccato = ChangeMap.ForStaccato(song);
            var envelope = EnvelopeMap.For(song, channel);
            var instrumentTicks = EnvelopeMap.InstrumentSegments(song, channel).Select(segment => segment.Tick).ToHashSet();

            // Whether the last note cannot have a clear behind it: a clear moved to the start of a song that plays its header again would undo the header's arm.
            bool isEndClearBarred = song.IsLooping && markerTick == NoLoopMarker && slots.Hold.DoesHeaderArm;

            var tempo = TempoMap.For(song);
            var stateInForce = WrittenState.Unknown;
            var candidates = new ReleaseCandidate?[notes.Count];
            for (int noteIndex = 0; noteIndex < notes.Count; noteIndex++)
            {
                var note = notes[noteIndex];
                bool isLastNote = noteIndex == notes.Count - 1;
                var stateInFront = stateInForce;
                stateInForce = WrittenState.Unknown;
                int nextStartTick = NextStartTick(song, notes, noteIndex);
                if (note.EndTick() > nextStartTick || (isLastNote && isEndClearBarred))
                {
                    continue;
                }

                // Where the stretch the note's ring is worked out over ends: the loop marker where it falls in the rest behind the note, whose first
                // piece the ring then ends at, and the next note otherwise.
                bool isMarkerInRestBehind = note.EndTick() <= markerTick && markerTick < nextStartTick;
                int spanEndTick = isMarkerInRestBehind ? markerTick : nextStartTick;
                var ticksInside = breakTicks.Where(tick => tick > note.StartTick && tick < spanEndTick).ToList();
                var plainPieceTicks = PieceTicks(note.StartTick, [.. ticksInside, note.EndTick(), spanEndTick], nextStartTick);
                if (!isLastNote && IsAbandonedByLegato(song, note, nextStartTick, slots, arpeggioRuns))
                {
                    candidates[noteIndex] = ReleaseCandidate.WithNoRelease(plainPieceTicks, null);
                    continue;
                }

                if (!CanJoinRun(song, notes, noteIndex, nextStartTick, slots, arpeggioRuns) || ticksInside.Any(tick => tick >= note.EndTick()))
                {
                    continue;
                }

                var waitTimes = SnesTiming.WaitTimesFrom(staccato, note.StartTick);
                var keptCuts = CutTicksToKeep(song, channel, note, false, staccato);
                if (!AreCutsKeptUnderBends(note, ticksInside, keptCuts))
                {
                    continue;
                }

                int? plainFinalPieceTicks = ticksInside.Count > 0 ? SnesTiming.FinalPieceTicks(note.StartTick, note.LengthTicks, ticksInside) : null;
                int releaseTick = commands.Where(command => command.SortOrder == EnvelopeOrder && ticksInside.Contains(command.Tick)).Select(command => command.Tick).DefaultIfEmpty(NoRelease).Max();
                if (releaseTick == NoRelease)
                {
                    bool isStraightBehind = !isLastNote && note.EndTick() == nextStartTick;
                    if (isStraightBehind && IsSoundOutOfBlockReach(note, plainFinalPieceTicks, waitTimes, out bool doesBlockRun))
                    {
                        // Whether the next note needs no reset for the release the block leaves behind: it writes its instrument, and the envelope with it.
                        bool isEnvelopeWrittenAnyway = instrumentTicks.Contains(nextStartTick);
                        if (!doesBlockRun || isEnvelopeWrittenAnyway || DoesResetChangeNothingAt(song, envelope, arpeggioRuns, notes[noteIndex + 1]))
                        {
                            candidates[noteIndex] = ReleaseCandidate.WithNoRelease(plainPieceTicks, doesBlockRun && !isEnvelopeWrittenAnyway ? nextStartTick : null);
                        }
                    }

                    continue;
                }

                var releaseCommands = commands.Where(command => command.Tick == releaseTick).ToList();
                if (releaseTick == markerTick || releaseCommands.Any(command => command.SortOrder != EnvelopeOrder))
                {
                    continue;
                }

                var span = new ReleaseSpan(
                    note,
                    releaseTick - note.StartTick,
                    SnesTiming.KeyOnTicks(note.LengthTicks, note.Gate, plainFinalPieceTicks, waitTimes),
                    spanEndTick,
                    isMarkerInRestBehind,
                    [.. ticksInside.Where(tick => tick < releaseTick)],
                    [.. ticksInside.Where(tick => tick > releaseTick)],
                    song.InstrumentOf(note) is { } instrument ? NoteSilence.TicksUntilSilent(tempo, note, instrument) : null);
                if (WrittenUnderBlock(song, channel, span, nextStartTick, stateInFront, staccato, options) is not { } releaseNote)
                {
                    continue;
                }

                var writtenPieceTicks = WrittenPieceTicks(span, releaseNote, nextStartTick);
                BytesWritten(writtenPieceTicks, releaseNote.Gate, nextStartTick, stateInFront, out stateInForce);
                string blockText = BlockTextFor(envelope.StateAt(releaseTick - 1), envelope.StateAt(releaseTick), releaseCommands);
                int releaseCommandBytes = releaseCommands.Sum(command => WrittenTokens.CompiledBytesOf(command.Text));
                candidates[noteIndex] = new ReleaseCandidate(releaseNote, blockText, plainPieceTicks, writtenPieceTicks, releaseCommandBytes, null);
            }

            return candidates;
        }

        // The ticks the pieces of a note and the rest behind it start at: the note's own, and each tick given in front of where the next note starts.
        private static List<int> PieceTicks(int startTick, IEnumerable<int> laterTicks, int nextStartTick)
        {
            return [startTick, .. laterTicks.Where(tick => tick < nextStartTick).Distinct()];
        }

        // Whether a note broken at ticks inside it is cut where its pieces with no bend are cut, however its bends are written, given what a last piece cuts it at.
        private static bool AreCutsKeptUnderBends(Note note, IReadOnlyList<int> breakTicks, Func<int, (int? GateCutTick, int? WaitCutTick)>? keptCuts)
        {
            if (note.Bends.IsDefaultOrEmpty)
            {
                return true;
            }

            var breakOffsets = breakTicks.Select(tick => tick - note.StartTick).ToList();
            var placements = PitchBend.Placements(note.Bends, note.LengthTicks, null, breakOffsets, keptCuts);
            var placementsUnderPitchEnvelope = PitchBend.PlacementsUnderPitchEnvelope(note.Bends, note.LengthTicks, null, breakOffsets, keptCuts);
            return keptCuts is not null
                   && placements.Length == note.Bends.Length
                   && AreCutsKeptBy(placements)
                   && (placementsUnderPitchEnvelope.Length < note.Bends.Length || AreCutsKeptBy(placementsUnderPitchEnvelope));

            // Whether the note's last piece cuts it with its bends written at the places given as it does with none.
            bool AreCutsKeptBy(ImmutableArray<BendPlacement> bendPlacements)
            {
                return keptCuts(LastPieceTicksWith(bendPlacements)) == keptCuts(LastPieceTicksWith([]));
            }

            // The ticks of the note's last piece with bends written at the places given.
            int LastPieceTicksWith(ImmutableArray<BendPlacement> bendPlacements)
            {
                return BendWalk.Layout.CompiledFrom(breakOffsets, bendPlacements.Select(placement => placement.PieceStartTick), note.LengthTicks, note.LengthTicks).LastPieceTicks;
            }
        }

        // The commands a release is written as in a block: the GAIN form where it leaves the voice what the plain export's commands do from the
        // envelope in front of it, and otherwise those commands themselves.
        private static string BlockTextFor(EnvelopeState envelopeInFront, EnvelopeState releaseEnvelope, List<TimedCommand> releaseCommands)
        {
            if (envelopeInFront.WithGainWritten(releaseEnvelope.Gain) == releaseEnvelope)
            {
                return GainName.Write(releaseEnvelope.Gain);
            }

            return string.Join(' ', releaseCommands.Select(command => command.Text));
        }

        // Whether the note at an index can be in a run: keying on plainly and in no arpeggio run, with no legato toggle before the next note and not bound to it.
        private static bool CanJoinRun(Song song, List<Note> notes, int noteIndex, int nextStartTick, ChannelSlots slots, IReadOnlyList<ArpeggioRun> arpeggioRuns)
        {
            var note = notes[noteIndex];
            return slots.KeysOnPlainly(note)
                   && !LegatoToggles.DoesHandOver(song, notes, noteIndex)
                   && !slots.Legato.ToggleTicks.Any(tick => tick > note.StartTick && tick < nextStartTick)
                   && !ArpeggioRuns.IsInAnyRun(arpeggioRuns, note);
        }

        // Whether a note reaches none of its cuts: played under the legato's bit with the next note straight behind it, outside every arpeggio run and
        // every held note's block.
        private static bool IsAbandonedByLegato(Song song, Note note, int nextStartTick, ChannelSlots slots, IReadOnlyList<ArpeggioRun> arpeggioRuns)
        {
            return song.IsNotePlayable(note)
                   && slots.Legato.IsBitSetAt(note.StartTick)
                   && !slots.Hold.IsArmedAt(note.StartTick)
                   && note.EndTick() == nextStartTick
                   && !ArpeggioRuns.IsInAnyRun(arpeggioRuns, note);
        }

        // Whether a note written as it is, with the next note straight behind it, has its voice keyed off where the plain export keys it off before an
        // armed block runs, if it runs at all: the wait time's cut in front of the gate's, on it or alone.
        private static bool IsSoundOutOfBlockReach(Note note, int? finalPieceTicks, Func<int, int> waitTimes, out bool doesBlockRun)
        {
            var triggers = SnesTiming.KeyOffTriggers.For(note.LengthTicks, note.Gate, finalPieceTicks, waitTimes);
            var blockOffsets = triggers.KeyOffBlockOffsets(false);
            doesBlockRun = blockOffsets.Count > 0;
            return blockOffsets.All(offsetTicks => offsetTicks > triggers.WaitTicks)
                   && triggers.LeadTicks + triggers.WaitTicks == SnesTiming.KeyOnTicks(note.LengthTicks, note.Gate, finalPieceTicks, waitTimes);
        }

        // The ticks the pieces of a note written for a block and the rest behind it start at.
        private static List<int> WrittenPieceTicks(ReleaseSpan span, ReleaseNote releaseNote, int nextStartTick)
        {
            int writtenEndTick = releaseNote.StartTick + releaseNote.LengthTicks;
            return PieceTicks(
                releaseNote.StartTick, [.. span.BreakTicksInFront, writtenEndTick, .. new[] { releaseNote.RestCutTick }.OfType<int>(), .. span.BreakTicksBehind, span.EndTick], nextStartTick);
        }

        // An estimate of the bytes pieces up to a tick take under a gate behind what the note in front left in force, and what they leave in force themselves.
        private static int BytesWritten(IReadOnlyList<int> pieceTicks, int gate, int endTick, WrittenState stateInFront, out WrittenState stateBehind)
        {
            bool isGateInForce = gate == stateInFront.Gate;
            int durationTicksInForce = isGateInForce ? stateInFront.DurationTicks : MmlDurationEncoding.NoDurationTicks;
            int bytes = MmlDurationEncoding.EstimatedRunsBytes(pieceTicks, endTick, ref durationTicksInForce) + (isGateInForce ? 0 : SongDataSize.QByteBytes);
            stateBehind = new WrittenState(durationTicksInForce, gate);
            return bytes;
        }

        // How a note is written in the fewest bytes for an armed key-off block to start its release at its tick and for its voice to be keyed off where
        // the plain export keys it off or once it is silent, or null where no way does: the first of the ways that take as many.
        private static ReleaseNote? WrittenUnderBlock(
            Song song, int channel, ReleaseSpan span, int nextStartTick, WrittenState stateInFront, ChangeMap staccato, MmlExportOptions options)
        {
            return WaysUnderBlock(song, channel, span, staccato, options)
                .MinBy(releaseNote => BytesWritten(WrittenPieceTicks(span, releaseNote, nextStartTick), releaseNote.Gate, nextStartTick, stateInFront, out _));
        }

        // The ways a note can be written for its release to start at its tick under a block and for its key-off to sound as the plain export's: its own
        // length first, and then each from the shortest up to the latest end, the next note straight behind it or a rest the voice can ring on into
        // filling the span - read to its end, or where the options let a rest longer than one byte be cut, to the end of a first piece of each length one
        // byte holds.
        private static IEnumerable<ReleaseNote> WaysUnderBlock(Song song, int channel, ReleaseSpan span, ChangeMap staccato, MmlExportOptions options)
        {
            var note = span.Note;
            var waitTimes = SnesTiming.WaitTimesFrom(staccato, note.StartTick);
            var lengths = Enumerable.Range(span.ReleaseOffset + 1, Math.Max(0, span.LatestLengthTicks - span.ReleaseOffset)).OrderBy(lengthTicks => lengthTicks == note.LengthTicks ? 0 : 1);
            foreach (int lengthTicks in lengths)
            {
                int restTicks = span.LengthTicks - lengthTicks;
                foreach (int ringRestTicks in RingRestLengths(restTicks, span.BreakTicksBehind.Count > 0, options))
                {
                    if (GateUnderBlock(span, lengthTicks, ringRestTicks, waitTimes) is not int gate)
                    {
                        continue;
                    }

                    int? restCutTick = ringRestTicks < restTicks ? note.StartTick + lengthTicks + ringRestTicks : null;
                    var releaseNote = new ReleaseNote(note.StartTick, lengthTicks, gate, note.StartTick + span.ReleaseOffset, restCutTick, span.BreakTicksBehind);
                    if (AreBendsPlayedInside(song, channel, note, releaseNote, span.BreakTicksInFront, staccato))
                    {
                        yield return releaseNote;
                        break;
                    }
                }
            }
        }

        // Whether a note's bends all end inside the length a run writes it at, which is cut with them written as it is without.
        private static bool AreBendsPlayedInside(Song song, int channel, Note note, ReleaseNote releaseNote, IReadOnlyList<int> breakTicks, ChangeMap staccato)
        {
            if (note.Bends.IsDefaultOrEmpty)
            {
                return true;
            }

            var writtenNote = WrittenAs(note, releaseNote);
            return note.Bends.Sum(bend => bend.DelayTicks + bend.LengthTicks) < releaseNote.LengthTicks
                   && AreCutsKeptUnderBends(writtenNote, breakTicks, CutTicksToKeep(song, channel, writtenNote, false, staccato));
        }

        // The lengths of the rest a voice can ring on into behind a note, the rest given being the whole of what follows the note: the whole rest, none
        // where a note is next, and then, where the options let a rest longer than one byte be cut and nothing breaks it, each first piece one byte holds.
        private static IEnumerable<int> RingRestLengths(int restTicks, bool isRestBroken, MmlExportOptions options)
        {
            yield return restTicks;

            if (isRestBroken || !options.AreLongNotesAndRestsWrittenAsLoops() || restTicks <= MmlDurationEncoding.MaxTicksWithoutAutoTies)
            {
                yield break;
            }

            for (int pieceTicks = 1; pieceTicks <= MmlDurationEncoding.MaxTicksWithoutAutoTies; pieceTicks++)
            {
                yield return pieceTicks;
            }
        }

        // The gate, the full gate tried first, under which a note of a span written at a length has its block run first at the release's offset and its voice
        // keyed off after the plain export's key-on length or once it is silent, or null where no gate does: with the next note behind it the wait time's cut keys it off,
        // and with a rest the voice rings on into the rest until the rest's own cut, under the same gate.
        private static int? GateUnderBlock(ReleaseSpan span, int lengthTicks, int ringRestTicks, Func<int, int> waitTimes)
        {
            bool isRestNext = ringRestTicks > 0;
            int startTick = span.Note.StartTick;
            int? finalPieceTicks = span.BreakTicksInFront.Count > 0 ? SnesTiming.FinalPieceTicks(startTick, lengthTicks, span.BreakTicksInFront) : null;
            int? finalRestPieceTicks = span.BreakTicksBehind.Count > 0 ? SnesTiming.FinalPieceTicks(startTick + lengthTicks, ringRestTicks, span.BreakTicksBehind) : null;
            for (int gate = SnesTiming.MaxGate; gate >= SnesTiming.MinGate; gate--)
            {
                var triggers = SnesTiming.KeyOffTriggers.For(lengthTicks, gate, finalPieceTicks, waitTimes);
                var blockOffsets = triggers.KeyOffBlockOffsets(isRestNext);
                if (blockOffsets.Count == 0 || triggers.LeadTicks + blockOffsets[0] != span.ReleaseOffset)
                {
                    continue;
                }

                int keyOnTicks = isRestNext
                    ? lengthTicks + SnesTiming.KeyOnTicks(ringRestTicks, gate, finalRestPieceTicks, offsetTicks => waitTimes(lengthTicks + offsetTicks))
                    : triggers.LeadTicks + triggers.WaitTicks;
                bool doesBlockRunBeforeKeyOff = isRestNext || blockOffsets[0] < triggers.WaitTicks;
                if (doesBlockRunBeforeKeyOff && span.DoesKeyOffSoundTheSameAfter(keyOnTicks))
                {
                    return gate;
                }
            }

            return null;
        }

        // A note that can join a run: how it is written and the block's commands its release is written as, neither for a note whose sound the block does not
        // reach, which joins a run of any block; the ticks its pieces start at in the plain export and in the run; the bytes of its own release; and the
        // tick the envelope is reset at behind it, null where it is not.
        private sealed record ReleaseCandidate(
            ReleaseNote? Note, string? BlockText, IReadOnlyList<int> PlainPieceTicks, IReadOnlyList<int> WrittenPieceTicks, int ReleaseCommandBytes, int? EnvelopeResetTick)
        {
            // A note whose sound the block does not reach, its pieces starting at the ticks, with the tick the envelope is reset at behind it.
            public static ReleaseCandidate WithNoRelease(IReadOnlyList<int> pieceTicks, int? envelopeResetTick)
            {
                return new ReleaseCandidate(null, null, pieceTicks, pieceTicks, 0, envelopeResetTick);
            }
        }

        // What is in force behind a written note, which the next one need not write again: the length of its last piece and its gate.
        private readonly record struct WrittenState(int DurationTicks, int? Gate)
        {
            // Nothing known to be in force.
            public static WrittenState Unknown
            {
                get
                {
                    return new WrittenState(MmlDurationEncoding.NoDurationTicks, null);
                }
            }
        }

        // A note with its release and what it has to be written into: how far into it the release starts, how long the plain export keys it on for, where the
        // stretch it and its ring fill ends and whether that is the loop marker, the ticks it is broken at in front of the
        // release and behind it, and how far into it it has fallen silent, null where it does not.
        private sealed record ReleaseSpan(
            Note Note, int ReleaseOffset, int PlainKeyOnTicks, int EndTick, bool DoesEndAtMarker, IReadOnlyList<int> BreakTicksInFront, IReadOnlyList<int> BreakTicksBehind,
            int? SilentFromTicks)
        {
            // Whether the note keyed off after some ticks sounds as the plain export plays it: keyed off when that does, or both of them once it is silent.
            public bool DoesKeyOffSoundTheSameAfter(int keyOnTicks)
            {
                return keyOnTicks == PlainKeyOnTicks || SilentFromTicks <= Math.Min(keyOnTicks, PlainKeyOnTicks);
            }

            // How long the note and its ring last together.
            public int LengthTicks
            {
                get
                {
                    return EndTick - Note.StartTick;
                }
            }

            // The longest the note can be written: short of the first break behind the release and of the marker, which only a rest may reach, or up to
            // the next note.
            public int LatestLengthTicks
            {
                get
                {
                    if (BreakTicksBehind.Count > 0)
                    {
                        return BreakTicksBehind[0] - 1 - Note.StartTick;
                    }

                    return DoesEndAtMarker ? LengthTicks - 1 : LengthTicks;
                }
            }
        }
    }
}
