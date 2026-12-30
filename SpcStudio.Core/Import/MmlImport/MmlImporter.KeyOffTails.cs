using System.Collections.Immutable;
using SpcStudio.Audio;
using SpcStudio.Export;
using SpcStudio.Model;

namespace SpcStudio.Import;

// The importer's envelope tail rows: what a block run instead of the key-off made of a note's envelope, held as the note's tail row.
public static partial class MmlImporter
{
    // Gives each note a key-off block was armed for the length and the gate it was written with again, and what the block makes of its envelope as its tail row, where it still sounds the same so.
    private static void BringBackTailRows(Song song, int channel, List<KeyOffTail> keyOffTails)
    {
        var tailedNotes = TailedNotes(song, channel, keyOffTails);
        if (tailedNotes.Count == 0)
        {
            return;
        }

        var importedNotes = SoundedNotes(song, channel);
        while (tailedNotes.Count > 0)
        {
            var trial = song.Copy();
            trial.SetChannelNotes(channel, [.. song.Notes(channel).Select(note => tailedNotes.GetValueOrDefault(note.StartTick, note))]);
            var trialNotes = SoundedNotes(TailNotes.WithTailsAsLongerNotes(trial, MmlExportOptions.None), channel);

            // The start of each tailed note that sounds otherwise than as imported, or that makes the note behind it do so.
            var misfitTicks = importedNotes.Zip(trialNotes)
                .Where(pair => !DoesSoundSame(pair.First, pair.Second))
                .Select(pair => tailedNotes.Keys.Where(startTick => startTick <= pair.First.Note.StartTick).DefaultIfEmpty(tailedNotes.Keys.First()).Max())
                .ToHashSet();
            if (misfitTicks.Count == 0)
            {
                song.SetChannelNotes(channel, trial.Notes(channel));
                return;
            }

            foreach (int misfitTick in misfitTicks)
            {
                tailedNotes.Remove(misfitTick);
            }
        }
    }

    // Each note a key-off block changes the envelope of, as written and with a tail row of its own, by the tick it starts at, those written longer than the room up to the next note left out.
    private static Dictionary<int, Note> TailedNotes(Song song, int channel, List<KeyOffTail> keyOffTails)
    {
        var notes = song.Notes(channel);
        var tailedNotes = new Dictionary<int, Note>();
        foreach (var (written, tailState) in keyOffTails)
        {
            int noteIndex = LaneUnits.LastIndexStartingBy(notes, written.Tick);
            if (noteIndex < 0 || notes[noteIndex].StartTick != written.Tick || song.InstrumentOf(notes[noteIndex]) is not { } instrument)
            {
                continue;
            }

            bool doesRunIntoNextNote = noteIndex + 1 < notes.Count && notes[noteIndex + 1].StartTick < written.Tick + written.LengthTicks;
            var importedNote = notes[noteIndex];
            var rowsBeforeTail = RowsBeforeTail(AutoRows.PlayedByNote(importedNote.Envelopes, EnvelopeRows.OfInstrument(instrument), importedNote.LengthTicks), written.LengthTicks, tailState);
            if (doesRunIntoNextNote || rowsBeforeTail[^1].State == tailState)
            {
                continue;
            }

            tailedNotes[written.Tick] = importedNote with
            {
                LengthTicks = written.LengthTicks,
                Gate = Note.GateOfQuantization(written.Quantization),
                IsHeld = false,
                Envelopes = rowsBeforeTail,
                EnvelopeTailRow = tailState,
            };
        }

        return tailedNotes;
    }

    // The envelope rows a note plays up to its tail: those inside the length it was written with, without the last where that is what the block made of the envelope.
    private static ImmutableArray<EnvelopeRow> RowsBeforeTail(ImmutableArray<EnvelopeRow> playedRows, int writtenLengthTicks, EnvelopeState tailState)
    {
        var rowsBeforeTail = playedRows.Length > 1 && playedRows[^1].State == tailState ? playedRows[..^1] : playedRows;
        return [.. rowsBeforeTail.Where(row => row.OffsetTicks < writtenLengthTicks)];
    }

    // Each note of a channel that plays, in time order, with the sample it keys off at and its envelope as it plays it.
    private static List<SoundedNote> SoundedNotes(Song song, int channel)
    {
        var tempo = TempoMap.For(song);
        return
        [
            .. SequenceBuilder.KeyOffSamples(song, MmlExportOptions.None, channel).Select(keyed =>
            {
                var envelopes = AutoRows.PlayedByNote(keyed.Note.Envelopes, EnvelopeRows.OfInstrument(song.InstrumentOf(keyed.Note)!), keyed.Note.LengthTicks);
                return new SoundedNote((keyed.Note with { Envelopes = envelopes }).WithRowsAsPlayed(), keyed.KeyOffSample, tempo);
            }),
        ];
    }

    // Whether a note sounds as another does up to the other's key-off, being keyed off there too or silent by then.
    private static bool DoesSoundSame(SoundedNote imported, SoundedNote trial)
    {
        return trial.RowsHeardUpTo(imported.KeyOffSample) == imported.RowsHeardUpTo(imported.KeyOffSample)
            && (trial.KeyOffSample == imported.KeyOffSample || (trial.KeyOffSample > imported.KeyOffSample && imported.IsSilentAtKeyOff));
    }

    // A note a key-off block was armed for, and what the block leaves in the envelope registers.
    private readonly record struct KeyOffTail(MmlKeyOffBlockNote Written, EnvelopeState State);

    // One note as it sounds: every section's rows as its length plays them, and the sample it keys off at.
    private readonly record struct SoundedNote(Note Note, long KeyOffSample, TempoMap Tempo)
    {
        // Whether the note's envelope has fallen silent by itself by the time it keys off.
        public bool IsSilentAtKeyOff
        {
            get
            {
                return NoteSilence.SecondsUntilSilent(Tempo, Note.StartTick, RowsHeardUpTo(KeyOffSample).Envelopes) is { } silentSeconds
                       && Tempo.SampleAt(Note.StartTick) + silentSeconds * DspPoint.SampleRate <= KeyOffSample;
            }
        }

        // The note with every row of its sections it reaches before a sample, on its own rungs, without its length, its gate, its hold and a tail row no tail of it is heard for.
        public Note RowsHeardUpTo(long endSample)
        {
            var rowsHeard = NoteDefaults.OnOwnRungs(Note) with
            {
                LengthTicks = 1,
                Gate = SnesTiming.MaxGate,
                IsHeld = false,
                Envelopes = RowsUpTo(Note.Envelopes, endSample),
                Amplifies = RowsUpTo(Note.Amplifies, endSample),
                Volumes = RowsUpTo(Note.Volumes, endSample),
                Pans = RowsUpTo(Note.Pans, endSample),
                VibratoRows = RowsUpTo(Note.VibratoRows, endSample),
                TremoloRows = RowsUpTo(Note.TremoloRows, endSample),
                EnvelopeTailRow = null,
            };
            return rowsHeard.WithBends(Note.Bends);
        }

        // The rows of a section that start before a sample.
        private ImmutableArray<TRow> RowsUpTo<TRow>(ImmutableArray<TRow> rows, long endSample) where TRow : struct, IOffsetRow<TRow>
        {
            var (tempo, startTick) = (Tempo, Note.StartTick);
            return [.. rows.Where(row => tempo.SampleAt(startTick + row.OffsetTicks) < endSample)];
        }
    }
}
