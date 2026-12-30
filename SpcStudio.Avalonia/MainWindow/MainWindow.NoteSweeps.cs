using System.Collections.Immutable;
using Avalonia.Interactivity;
using SpcStudio.Audio;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The note panel's five chain sections, ENVELOPE, PITCH BEND, VIBRATO, TREMOLO and AMPLIFY, which are the selected notes handed to the shared envelope,
// bend, sweep and amplify rows, with the switch on each banner saying whether the notes hold the chain themselves or take it from their instrument.
public partial class MainWindow
{
    private const int NoEnvelopeGraphOwner = 0;

    private EnvelopeChainRows? _noteEnvelopeEditor;
    private PitchBendRows? _noteBendEditor;
    private SweepRows<VibratoRow>? _noteVibratoEditor;
    private SweepRows<TremoloRow>? _noteTremoloEditor;

    // The ENVELOPE section's rows, built the first time they are asked for.
    private EnvelopeChainRows NoteEnvelopeEditor
    {
        get
        {
            return _noteEnvelopeEditor ??= EnvelopeChainRows.Over(NotePanelValues.EnvelopeRows, NotePanelValues.EnvelopeSection,
                () => SelectedNoteSubjects<IEnvelopeHost>(selected => new NoteEnvelopeHost(this, selected)), () => EnvelopeGraphOwnerOf(Roll.Selection),
                NoteEnvelopeGraphTiming, ChainClaim(NoteDefault.Envelope));
        }
    }

    // The PITCH BEND section's rows, built the first time they are asked for.
    private PitchBendRows NoteBendEditor
    {
        get
        {
            return _noteBendEditor ??= new PitchBendRows
            {
                SectionParts = NotePanelValues.BendSection,
                Subjects = () => SelectedNoteSubjects<IBendHost>(selected => new NoteBendHost(this, selected)),
                InertClaim = ChainClaim(NoteDefault.Bend),
            };
        }
    }

    // The VIBRATO section's rows, built the first time they are asked for.
    private SweepRows<VibratoRow> NoteVibratoEditor
    {
        get
        {
            return _noteVibratoEditor ??= SweepFields.VibratoRows(NotePanelValues.VibratoSection,
                () => SelectedNoteSubjects<IListHost<VibratoRow>>(selected => new NoteListHost<VibratoRow>(this, selected, note => note.VibratoRows, _song.SetNoteVibratoRows)),
                ChainClaim(NoteDefault.Vibrato));
        }
    }

    // The TREMOLO section's rows, built the first time they are asked for.
    private SweepRows<TremoloRow> NoteTremoloEditor
    {
        get
        {
            return _noteTremoloEditor ??= SweepFields.TremoloRows(NotePanelValues.TremoloSection,
                () => SelectedNoteSubjects<IListHost<TremoloRow>>(selected => new NoteListHost<TremoloRow>(this, selected, note => note.TremoloRows, _song.SetNoteTremoloRows)),
                ChainClaim(NoteDefault.Tremolo));
        }
    }

    // Gives the five banners' switches the instrument's rung and the note's own, and hooks what a press on each does.
    private void HookChainSectionSwitches()
    {
        foreach (var (value, section) in new[]
        {
            (NoteDefault.Envelope, NotePanelValues.EnvelopeSection),
            (NoteDefault.Bend, NotePanelValues.BendSection.Section),
            (NoteDefault.Vibrato, NotePanelValues.VibratoSection.Section),
            (NoteDefault.Tremolo, NotePanelValues.TremoloSection.Section),
            (NoteDefault.Amplify, NotePanelValues.AmplifySection.Section),
        })
        {
            section.SwitchIcons = TwoRungIcons;
            section.SwitchMixedGoesTo = SwitchStateOfRung(NoteSource.Instrument);
            section.SwitchCycled += state => OnChainSourceCycled(value, state, section);
        }
    }

    // Shows the five banners' switches and the five sections for the selection.
    private void ShowChainSections(IReadOnlyList<Note> notes)
    {
        NotePanelValues.EnvelopeSection.SwitchState = NoteDefaultSwitchState(notes, NoteDefault.Envelope);
        NotePanelValues.BendSection.Section.SwitchState = NoteDefaultSwitchState(notes, NoteDefault.Bend);
        NotePanelValues.VibratoSection.Section.SwitchState = NoteDefaultSwitchState(notes, NoteDefault.Vibrato);
        NotePanelValues.TremoloSection.Section.SwitchState = NoteDefaultSwitchState(notes, NoteDefault.Tremolo);
        NotePanelValues.AmplifySection.Section.SwitchState = NoteDefaultSwitchState(notes, NoteDefault.Amplify);
        NoteEnvelopeEditor.Show();
        NoteBendEditor.Show();
        NoteVibratoEditor.Show();
        NoteTremoloEditor.Show();
        NoteAmplifyRowsEditor.Show();
    }

    // Whether notes are selected and every one of them holds a chain itself rather than taking it from its instrument.
    private bool DoesEverySelectedNoteOwnChain(NoteDefault value)
    {
        var notes = Roll.SelectedNotes;
        return notes.Count > 0 && notes.All(note => NoteDefaults.SourceOf(note, value) == NoteSource.Note);
    }

    // Moves the selection onto a rung for one chain, recording the move under the given undo key.
    private void OnChainSourceCycled(NoteDefault value, int state, object undoKey)
    {
        CommitToSelection(() => Roll.SetSelectedSource(value, RungOfSwitchState(state)), undoKey);
    }

    // The note panel's rows over a chain: inert while any selected note takes it from its instrument, and claimed by moving the selection onto its own.
    private InertClaim ChainClaim(NoteDefault value)
    {
        return new InertClaim(() => !DoesEverySelectedNoteOwnChain(value), undoKey => ClaimChain(value, undoKey));
    }

    // Moves the selected notes onto their own rung for one chain where any is not there already, keeping the chain each plays.
    private void ClaimChain(NoteDefault value, object? undoKey)
    {
        if (Roll.SelectionCount == 0 || DoesEverySelectedNoteOwnChain(value))
        {
            return;
        }

        OnChainSourceCycled(value, SwitchStateOfRung(NoteSource.Note), undoKey ?? value);
    }

    // What the Envelope section's graph takes as the thing being edited.
    private static object EnvelopeGraphOwnerOf(IReadOnlyList<(int Channel, Note Note)> selected)
    {
        if (selected.Count == 0)
        {
            return NoEnvelopeGraphOwner;
        }

        return (selected.Count, selected[0].Channel, selected[0].Note.StartTick);
    }

    // The song's tempo map and the start of the earliest selected note, which the Envelope section's graph turns ticks into seconds from, and the length and the tail's start of the longest one, whose
    // rows it draws.
    private RowGraphTiming NoteEnvelopeGraphTiming()
    {
        var selection = Roll.Selection;
        if (selection.Count == 0)
        {
            return new RowGraphTiming(TempoMap.For(_song), 0, 0, 0);
        }

        var (channel, longestNote) = selection.MaxBy(one => one.Note.LengthTicks);
        int tailTick = longestNote.EnvelopeTailRow is null ? longestNote.LengthTicks : TailNotes.TailTickOf(_song, _exportOptions, channel, longestNote);
        return new RowGraphTiming(TempoMap.For(_song), selection.Min(one => one.Note.StartTick), longestNote.LengthTicks, tailTick);
    }

    // Splits the last envelope row of every selected note with room for it, moving the notes onto their own rows first in the same undo step.
    private void OnAddNoteEnvelope(object? sender, RoutedEventArgs e)
    {
        ClaimAndAddRow(NoteEnvelopeEditor);
    }

    // Splits the last pitch bend row of every selected note with room for it, or gives a note without rows its first, moving the notes onto their own rows first in the same undo step.
    private void OnAddBend(object? sender, RoutedEventArgs e)
    {
        ClaimAndAddRow(NoteBendEditor);
    }

    // Splits the last vibrato row of every selected note with room for it, or gives a note without rows its first, moving the notes onto their own rows first in the same undo step.
    private void OnAddVibrato(object? sender, RoutedEventArgs e)
    {
        ClaimAndAddRow(NoteVibratoEditor);
    }

    // Splits the last tremolo row of every selected note with room for it, or gives a note without rows its first, moving the notes onto their own rows first in the same undo step.
    private void OnAddTremolo(object? sender, RoutedEventArgs e)
    {
        ClaimAndAddRow(NoteTremoloEditor);
    }

    // The state a two-rung switch shows for the notes: the rung every one stands on, none where they differ, and the instrument's with no notes.
    private static int? NoteDefaultSwitchState(IReadOnlyList<Note> notes, NoteDefault value)
    {
        if (notes.Count == 0)
        {
            return SwitchStateOfRung(NoteSource.Instrument);
        }

        return FieldInput.SharedValue(notes, note => SwitchStateOfRung(NoteDefaults.SourceOf(note, value)));
    }

    // One selected note as the subject of a chain it holds entry for entry: its pitch bend, its vibrato, its tremolo or its envelope rows.
    private class NoteListHost<TRow>(MainWindow window, (int Channel, Note Note) selected, Func<Note, ImmutableArray<TRow>> chainOf,
        Func<int, int, ImmutableArray<TRow>, Note?> writeChain) : NoteChainHost(window, selected), IListHost<TRow>
        where TRow : struct, IOffsetRow<TRow>
    {
        // The chain the note holds.
        public ImmutableArray<TRow> Chain
        {
            get
            {
                return chainOf(Note);
            }
        }

        // Writes the chain onto the note, which puts the note on its own rung.
        public bool Write(ImmutableArray<TRow> chain)
        {
            writeChain(Channel, Note.StartTick, chain);
            return true;
        }
    }

    // One selected note as the subject of its envelope rows, whose base is its instrument's row in force at the same tick.
    private sealed class NoteEnvelopeHost(MainWindow window, (int Channel, Note Note) selected)
        : NoteListHost<EnvelopeRow>(window, selected, note => note.Envelopes, window._song.SetNoteEnvelopes), IEnvelopeHost
    {
        // The tail row the note holds behind its rows.
        public EnvelopeState? TailRow
        {
            get
            {
                return Note.EnvelopeTailRow;
            }
        }

        // Gives the note a tail row, or takes the one it has off.
        public void WriteTailRow(EnvelopeState? tailRow)
        {
            Song.SetNoteEnvelopeTailRow(Channel, Note.StartTick, tailRow);
        }

        // The instrument's row in force a number of ticks after key-on, or the note's own where it has no instrument.
        public EnvelopeState BaseEnvelopeAt(int offsetTicks)
        {
            var baseEnvelopeRows = Song.InstrumentOf(Note) is { } instrument ? EnvelopeRows.OfInstrument(instrument) : Note.Envelopes;
            return OffsetRows.InForceAt(AutoRows.PlayedOn(baseEnvelopeRows, Note.LengthTicks), offsetTicks).State;
        }
    }

    // One selected note as the subject of its pitch bend rows, whose offsets may not carry the note off the roll.
    private sealed class NoteBendHost(MainWindow window, (int Channel, Note Note) selected)
        : NoteListHost<BendRow>(window, selected, note => note.BendRows, window._song.SetNoteBendRows), IBendHost
    {
        // The offsets a row can hold without carrying the note off the roll.
        public ValueRange OffsetRange(ImmutableArray<BendRow> rows, int index)
        {
            return BendChains.OffsetRangeOn(rows, index, Note.Semitone);
        }
    }
}
