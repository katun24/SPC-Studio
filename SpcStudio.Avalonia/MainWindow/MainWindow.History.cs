using Avalonia;
using Avalonia.VisualTree;
using SpcStudio.Audio;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// Undo and redo, recording every edit into the history, and handing a running song each edit.
public partial class MainWindow
{
    // Steps the song back one edit, unless a note is being dragged.
    private void Undo()
    {
        StepSongHistory(_history.TryUndo);
    }

    // Steps the song forward one undone edit, unless a note is being dragged.
    private void Redo()
    {
        StepSongHistory(_history.TryRedo);
    }

    // Takes a step through the song's history one way, unless a note is being dragged, bringing everything to the state stepped to.
    private void StepSongHistory(Func<Action<SongSnapshot>, bool> tryStep)
    {
        if (Roll.IsDraggingNotes)
        {
            return;
        }

        var from = _history.Current;
        tryStep(to => RestoreSnapshot(from, to));
    }

    // Puts a state from the history back into the song and brings every control to it, keeping the selection and the cell editor where they still apply.
    private void RestoreSnapshot(SongSnapshot from, SongSnapshot to)
    {
        var cellLane = _cellLane;
        int cellTick = _cellTick;
        int cellChannel = Roll.SelectedChannel;
        bool isFocusInCellEditor = CellEditor.IsVisible && FocusManager?.GetFocusedElement() is Visual focused && CellEditor.IsVisualAncestorOf(focused);
        _isKeepingCell = cellLane is not null;
        SkipNextFreeComparison();
        to.Restore(_song);
        LoadSmwSamples();
        if (from.FirstChannelWithDifferentNotes(to) is int channel)
        {
            Roll.SelectedChannel = channel;
        }

        KeepSelectedChannelInSong();
        if (_channelButtons.Count != _song.ChannelCount)
        {
            KeyOffExtraChannels();
        }

        Roll.PruneSelection();
        ShowSongState();
        _isKeepingCell = false;
        ReopenCell(cellLane, cellTick, cellChannel, isFocusInCellEditor);
        RefreshRulerAndMarkers();
        UpdateTitle();
        ClampPositionToRoll();
        RefreshSequence();
        SilenceMutedVoices();
    }

    // Opens the cell editor again on a cell it stood on, with the lane's highlight, or closes it where the cell's channel is no longer selected.
    private void ReopenCell(ChangeLane? lane, int tick, int channel, bool doesTakeFocus)
    {
        if (lane is null)
        {
            return;
        }

        if (lane.IsPerChannel && Roll.SelectedChannel != channel)
        {
            CloseCell();
            return;
        }

        _doesCellTakeFocus = doesTakeFocus;
        try
        {
            OnCellSelected(lane, tick);
        }
        finally
        {
            _doesCellTakeFocus = true;
        }

        if (ReferenceEquals(_cellLane, lane))
        {
            lane.SelectSilently(tick);
        }
    }

    // Brings the roll's extent and a running song along with an edit, and records it as an undo step keyed on the control it came from.
    private void MarkModified(object? source = null, long? playPosition = null)
    {
        RefreshRollExtent();
        RefreshSequence(playPosition);
        Instruments.ShowWhetherInstrumentHasNotes();
        MarkUnusedRows();
        ShowWhetherChannelHasNotes();
        ShowWhatSmwSampleUseAllows();
        if (!_history.Record(_song, EditStep.UndoKeyFor(source)))
        {
            return;
        }

        UpdateTitle();
    }

    // Hands the note panel's run, the instrument a press is holding and a running song the song as it now stands, moving the run's position where an edit
    // changed the tick rate.
    private void RefreshSequence(long? playPosition = null)
    {
        RefreshNoteRun();
        RefreshInstrumentAudition();
        if (_audio is null || !_audio.Mixer.IsPlaying)
        {
            return;
        }

        var (events, length) = SequenceBuilder.Build(_song, _exportOptions, PlaybackEndTick(_playStart));
        _audio.Mixer.ReplaceSequence(events, length, playPosition, PlaybackLoopSample(_playStart));
    }
}
