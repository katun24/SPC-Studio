using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpcStudio.Audio;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The keys, the transport and the markers: the window's shortcuts, starting, pausing and stopping the song, the playback position and the view that follows it, and the loop and end markers.
public partial class MainWindow : IPlayback
{
    private const int ChannelOfKeyZero = 9;

    private readonly PlayheadFollower _rollFollower;
    private readonly HeldShiftKey _heldShiftKey;
    private readonly PlaybackControls _playbackControls;

    // What every move the arrow keys make is recorded under, so a run of them is one undo step.
    private static readonly object ArrowMoveUndoSource = new();

    // The playback position in grid columns, kept while stopped as where Play starts from.
    private double _positionColumns;

    // How long the roll was before the running move of a marker, or null while none is running.
    private int? _rollTicksBeforeMarkerMove;

    // The playback position in ticks.
    private double PositionTicks
    {
        get
        {
            return _positionColumns * Song.GridTicks;
        }
    }

    // Whether the song is playing.
    private bool IsSongPlaying
    {
        get
        {
            return _audio?.Mixer.IsPlaying == true;
        }
    }

    // Whether the song is playing, for the play and pause keys and the transport's buttons.
    bool IPlayback.IsPlaying
    {
        get
        {
            return IsSongPlaying;
        }
    }

    // Whether any unit or any note is selected.
    private bool IsAnythingSelected
    {
        get
        {
            return UnitLaneHoldingSelection() is not null || Roll.SelectionCount > 0;
        }
    }

    // The playback position rounded to the nearest tick, never before the song's start.
    private int RoundedPositionTick
    {
        get
        {
            return Math.Max(0, (int)Math.Round(PositionTicks));
        }
    }

    // Follows a marker drag in the ruler, the dragged marker carrying the other along where it comes too close, redraws the roll's length and the song's length on the transport bar,
    // and hands a running song where it now ends and loops.
    private void OnMarkerMoved(TimeRuler.Marker marker, int tick)
    {
        _rollTicksBeforeMarkerMove ??= _song.RollLengthTicks;
        if (marker == TimeRuler.Marker.End)
        {
            MoveEndMarkerPushingLoop(tick);
        }
        else
        {
            MoveLoopMarkerPushingEnd(tick);
        }

        ShowMovedMarkers();
    }

    // Redraws the roll's length and the song's length on the transport bar after a marker moved, and hands a running song where it now ends and loops.
    private void ShowMovedMarkers()
    {
        RefreshRollAndExtent();
        ShowPlaybackTime();
        RefreshSequence();
    }

    // Stretches the units that ran to the roll's end to the end a marker let go of has given it, and redraws and records the move as one undo step.
    private void FollowMovedMarkers()
    {
        if (_rollTicksBeforeMarkerMove is int previousRollTicks)
        {
            _song.FollowRoll(previousRollTicks);
        }

        _rollTicksBeforeMarkerMove = null;
        ShowMovedMarkers();
        MarkModified();
    }

    // Moves the end marker to a tick, pushing the loop marker ahead of it where the two would come too close.
    private void MoveEndMarkerPushingLoop(int tick)
    {
        int gap = _song.MinimumMarkerGapTicks;
        if (tick < _song.LoopTick + gap)
        {
            _song.SetMarkers(_song.EndTick, Math.Max(0, tick - gap));
        }

        _song.SetEndTick(tick);
    }

    // Moves the loop marker to a tick, pushing the end marker and the roll ahead of it where the two would come too close.
    private void MoveLoopMarkerPushingEnd(int tick)
    {
        int gap = _song.MinimumMarkerGapTicks;
        if (tick > _song.EndTick - gap)
        {
            _song.SetMarkers(tick + gap, _song.LoopTick);
        }

        _song.SetLoopTick(tick);
    }

    // Turns the end marker on or off, as an undo step of its own.
    private void OnEndToggled()
    {
        _song.IsEndEnabled = !_song.IsEndEnabled;
        ShowMarkerSwitch();
    }

    // Redraws the ruler, the markers and the roll after the end marker or the loop was switched on or off, as an undo step.
    private void ShowMarkerSwitch()
    {
        RefreshRulerAndMarkers();
        Roll.Refresh();
        MarkModified();
    }

    // Handles a key pressed in this window, ahead of whatever has the focus.
    protected override void HandleWindowKeyDown(KeyEventArgs e)
    {
        HandleKey(e, FocusManager?.GetFocusedElement(), PanelStack);
    }

    // Handles a key pressed in this window or in a panel window, given the element that has the focus there and the deck of panels standing there.
    private void HandleKey(KeyEventArgs e, IInputElement? focused, PanelDeck? keyWindowDeck)
    {
        if (TryHandleAccelerator(e, focused) || TryHandleAuditionKey(e, focused))
        {
            return;
        }

        if (_playbackControls.TryTakeKey(e, focused, WindowKeys.IsPlayKey(e, focused)))
        {
            return;
        }

        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None)
        {
            ShowNextPanelOnTab(keyWindowDeck, focused);
            return;
        }

        if (WindowKeys.IsBareEscape(e) && IsKeyFreeForSelection(focused))
        {
            DeselectOnEscape();
            e.Handled = true;
            return;
        }

        HoldStepKey(e, focused);
        if (focused is TextBox or ComboBox)
        {
            return;
        }

        if (e.Key == Key.B && e.KeyModifiers == KeyModifiers.None)
        {
            Roll.SetNodeInsertKey(true);
        }

        if (TryHandleSingleKey(e) || TryMoveSelectionOnArrow(e, focused))
        {
            e.Handled = true;
        }
    }

    // Whether a key that acts on the selection has nothing else to answer: no field has the focus, no menu or drop-down is open and no mouse button is held.
    private bool IsKeyFreeForSelection(IInputElement? focused)
    {
        return focused is not TextBox && !MainMenu.IsOpen && !PopupDismissals.IsAnyDismissibleOpen && !PointerButtons.IsAnyHeldNow;
    }

    // Closes an open cell editor, or deselects every note where none is open, and deselects every unit either way, the preview under a still cursor
    // following.
    private void DeselectOnEscape()
    {
        if (_cellLane is not null)
        {
            CloseCell();
        }
        else
        {
            Roll.ClearSelection();
        }

        ClearUnitSelections();
        RerunCursorOverRollAndUnitLanes();
    }

    // Tells the roll, the lanes of units and the note panel's play button whether Shift is held, which turns a drag on a note's or a unit's end into
    // a resize and the play button into a loop.
    private void ShowShiftHeld()
    {
        bool isShiftHeld = _heldShiftKey.IsHeld;
        ShowPlayNoteButton();
        Roll.SetResizeModifier(isShiftHeld);
        foreach (var lane in UnitLanes)
        {
            lane.SetResizeModifier(isShiftHeld);
        }
    }

    // The channel a digit key picks, in the order the digits stand along the keyboard, or null for any other key.
    private static int? ChannelOfDigitKey(Key key)
    {
        if (key is >= Key.D1 and <= Key.D9)
        {
            return key - Key.D1;
        }

        return key == Key.D0 ? ChannelOfKeyZero : null;
    }

    // Runs the shortcut a single key stands for while no field has the focus, answering whether there was one.
    private bool TryHandleSingleKey(KeyEventArgs e)
    {
        if (ChannelOfDigitKey(e.Key) is int channel)
        {
            if (channel < _song.ChannelCount)
            {
                SelectChannel(channel);
            }

            return true;
        }

        if (WindowKeys.IsDeleteKey(e.Key))
        {
            DeleteSelection();
            return true;
        }

        return SelectionEdgeKeys.TryMoveToEdgeOfKey(e, SelectedSpan(), MarkerMoveOf) || TryScrollRollToEdge(e);
    }

    // Moves the selection on a bare arrow key, up and down by a tone and left and right by the snap size, answering whether the key was taken: not where
    // nothing is selected, a slider has the focus or the key has something else to answer.
    private bool TryMoveSelectionOnArrow(KeyEventArgs e, IInputElement? focused)
    {
        if (e.KeyModifiers != KeyModifiers.None || !IsAnythingSelected || focused is Slider || !IsKeyFreeForSelection(focused))
        {
            return false;
        }

        switch (e.Key)
        {
            case Key.Up:
                MoveSelectionByTones(1);
                break;
            case Key.Down:
                MoveSelectionByTones(-1);
                break;
            case Key.Left:
                MoveSelectionByTicks(-_song.SnapTicks);
                break;
            case Key.Right:
                MoveSelectionByTicks(_song.SnapTicks);
                break;
            default:
                return false;
        }

        RerunCursorOverRollAndUnitLanes();
        return true;
    }

    // Moves the selected notes up or down by a number of tones; a selected unit has none and stays where it is.
    private void MoveSelectionByTones(int tones)
    {
        if (UnitLaneHoldingSelection() is null)
        {
            NudgeTone(ArrowMoveUndoSource, tones);
        }
    }

    // Moves the selected units, or else the selected notes, along by a number of ticks.
    private void MoveSelectionByTicks(int ticks)
    {
        if (UnitLaneHoldingSelection() is { } lane)
        {
            lane.MoveSelected(ticks, ArrowMoveUndoSource);
            return;
        }

        NudgeSelectedPositions(ArrowMoveUndoSource, ticks);
    }

    // Deletes the selected units, or else the selected notes.
    private void DeleteSelection()
    {
        EditSelection(surface => surface.DeleteSelected());
    }

    // Duplicates the selected units, or else the selected notes, the preview under a still cursor following.
    private void DuplicateSelection()
    {
        EditSelection(surface => surface.DuplicateSelected());
        RerunCursorOverRollAndUnitLanes();
    }

    // Runs an edit on the lane of units holding a selection, which records it itself, or else on the roll, recording it where it changed the song.
    private void EditSelection(Func<IClipboardSurface, bool> edit)
    {
        if (UnitLaneHoldingSelection() is { } lane)
        {
            edit(lane);
            return;
        }

        if (edit(Roll))
        {
            MarkModified();
        }
    }

    // Grays Cut Note, Copy Note, Duplicate Note and Delete Note where nothing is selected, and Paste Note where nothing was cut or copied, as the Edit menu opens.
    private void OnEditMenuOpened(object? sender, RoutedEventArgs e)
    {
        bool isAnythingSelected = IsAnythingSelected;
        CutNoteItem.IsEnabled = isAnythingSelected;
        CopyNoteItem.IsEnabled = isAnythingSelected;
        DuplicateNoteItem.IsEnabled = isAnythingSelected;
        DeleteNoteItem.IsEnabled = isAnythingSelected;
        PasteNoteItem.IsEnabled = UnitLaneHoldingClipboard() is not null || PianoRoll.HasClipboard;
    }

    // Cuts the selection from the Edit menu, as its shortcut does.
    private void OnCutNoteClick(object? sender, RoutedEventArgs e)
    {
        CutSelection();
    }

    // Copies the selection from the Edit menu, as its shortcut does.
    private void OnCopyNoteClick(object? sender, RoutedEventArgs e)
    {
        CopySelection();
    }

    // Pastes the clipboard from the Edit menu, as its shortcut does.
    private void OnPasteNoteClick(object? sender, RoutedEventArgs e)
    {
        PasteClipboard();
    }

    // Duplicates the selection from the Edit menu, as its shortcut does.
    private void OnDuplicateNoteClick(object? sender, RoutedEventArgs e)
    {
        DuplicateSelection();
    }

    // Deletes the selection from the Edit menu, as its key does.
    private void OnDeleteNoteClick(object? sender, RoutedEventArgs e)
    {
        DeleteSelection();
    }

    // Scrolls the roll to its top, bottom, start or end for Page Up, Page Down, Home or End, answering whether the key was one of those.
    private bool TryScrollRollToEdge(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.PageUp:
                RollScroll.Offset = RollScroll.Offset.WithY(0);
                return true;
            case Key.PageDown:
                RollScroll.Offset = RollScroll.Offset.WithY(RollScroll.ScrollBarMaximum.Y);
                return true;
            default:
                return ViewEdges.TryPanToEdgeOfKey(_rollView, e, RollEdgeActionOf);
        }
    }

    // What Home or End does at its edge with modifiers held: the marker they name goes to the roll's start or its end.
    private Action<ViewEdge>? RollEdgeActionOf(KeyModifiers modifiers)
    {
        if (MarkerMoveOf(modifiers) is not { } moveMarker)
        {
            return null;
        }

        return edge => moveMarker(ViewEdges.ValueAt(edge, 0, _song.RollLengthTicks));
    }

    // Where modifiers held with a key put a marker: Shift the playback position, Ctrl the loop marker and Alt the end marker.
    private Action<int>? MarkerMoveOf(KeyModifiers modifiers)
    {
        return modifiers switch
        {
            KeyModifiers.Shift => SetPosition,
            KeyModifiers.Control => tick => PlaceMarker(TimeRuler.Marker.Loop, tick),
            KeyModifiers.Alt => tick => PlaceMarker(TimeRuler.Marker.End, tick),
            _ => null,
        };
    }

    // Moves a marker to a tick as given, no closer to the other than the gap, as an undo step of its own.
    private void PlaceMarker(TimeRuler.Marker marker, int tick)
    {
        _rollTicksBeforeMarkerMove = _song.RollLengthTicks;
        if (marker == TimeRuler.Marker.End)
        {
            _song.PlaceEndTick(tick);
        }
        else
        {
            _song.PlaceLoopTick(tick);
        }

        FollowMovedMarkers();
    }

    // Runs the Ctrl or Alt shortcut a key stands for, answering whether there was one, which is also where the key means nothing else.
    private bool TryHandleAccelerator(KeyEventArgs e, IInputElement? focused)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return false;
        }

        if (WindowKeys.StepHistory(e, focused, Undo, Redo))
        {
            return true;
        }

        return !IsLeftToText(e, focused) && Shortcuts.TryRun(e, AcceleratorsOf(e));
    }

    // Whether a key press is one focused text answers itself: select all and copy on any text that can be selected, and cut and paste in a field.
    private static bool IsLeftToText(KeyEventArgs e, IInputElement? focused)
    {
        return WindowKeys.IsOnSelectableText(focused) && Shortcuts.IsPressed(e, Shortcuts.SelectAll, Shortcuts.Copy)
            || focused is TextBox && Shortcuts.IsPressed(e, Shortcuts.Cut, Shortcuts.Paste);
    }

    // Each Ctrl and Alt shortcut of this window's, with what it runs for a key press.
    private (string Shortcut, Action Run)[] AcceleratorsOf(KeyEventArgs e)
    {
        return
        [
            (Shortcuts.SelectAllChannels, () => Roll.SelectAllChannels()),
            (Shortcuts.SelectAll, () => Roll.SelectAllOnEditedChannel()),
            (Shortcuts.Cut, CutSelection),
            (Shortcuts.Copy, CopySelection),
            (Shortcuts.Paste, PasteClipboard),
            (Shortcuts.DuplicateNote, DuplicateSelection),
            (Shortcuts.NewSong, () => OnNewSong(this, e)),
            (Shortcuts.OpenSong, () => OnOpenSong(this, e)),
            (Shortcuts.SaveSong, () => OnSaveSong(this, e)),
            (Shortcuts.SaveSongAs, () => OnSaveSongAs(this, e)),
            (Shortcuts.ImportMml, () => OnImportClick(this, e)),
            (Shortcuts.ExportToMml, () => OnExportClick(this, e)),
            (Shortcuts.ExportToMmlAs, () => OnExportAsClick(this, e)),
            (Shortcuts.CreateInstrument, OnCreateInstrument),
            (Shortcuts.ImportInstrument, OnImportInstrument),
            (Shortcuts.ExportInstrument, OnExportInstrument),
            (Shortcuts.DuplicateInstrument, OnDuplicateInstrument),
            (Shortcuts.DeleteInstrument, OnDeleteInstrument),
            (Shortcuts.RenameInstrument, OnRenameInstrument),
        ];
    }

    // Hands a cut or a copy to the unit lane holding a selection, emptying the roll's clipboard, and answers whether a lane held one.
    private bool TryClipboardOnLane(Action<IUnitLane> cutOrCopy)
    {
        if (UnitLaneHoldingSelection() is not { } lane)
        {
            return false;
        }

        PianoRoll.ClearClipboard();
        cutOrCopy(lane);
        return true;
    }

    // Cuts the selected units, or else the selected notes, the playback position then moving to the end of what was cut.
    private void CutSelection()
    {
        if (TryClipboardOnLane(lane => IClipboardSurface.CutSelected(lane)))
        {
            return;
        }

        int? selectionEndTick = SelectionEndTick();
        if (!IClipboardSurface.CutSelected(Roll))
        {
            return;
        }

        LaneClipboard.Clear();
        MarkModified();
        MovePositionAfterClipboard(selectionEndTick);
    }

    // Copies the selected units, or else the selected notes, the playback position then moving to the end of what was copied.
    private void CopySelection()
    {
        if (TryClipboardOnLane(lane => lane.CopySelected()))
        {
            return;
        }

        if (!Roll.CopySelected())
        {
            return;
        }

        LaneClipboard.Clear();
        MovePositionAfterClipboard(SelectionEndTick());
    }

    // Pastes the units at the cursor, or else the notes at the playback position while stopped, the position then moving to the end of what was laid down.
    private void PasteClipboard()
    {
        if (UnitLaneHoldingClipboard() is { } lane)
        {
            if (CursorTick() is int cursorTick)
            {
                lane.Paste(cursorTick);
            }

            return;
        }

        if (IsSongPlaying || !Roll.Paste(RoundedPositionTick))
        {
            return;
        }

        MarkModified();
        MovePositionAfterClipboard(SelectionEndTick());
    }

    // Handles a key let go in this window, ahead of whatever has the focus.
    protected override void HandleWindowKeyUp(KeyEventArgs e)
    {
        ReleaseKey(e);
    }

    // Lets go of the held keys a press tracks, the play key, the step key and B, from this window or a panel window.
    private void ReleaseKey(KeyEventArgs e)
    {
        if (Shortcuts.IsKeyOf(e, Shortcuts.Play))
        {
            ReleaseAuditionSpace();
        }

        ReleaseStepKey(e);
        if (e.Key == Key.B)
        {
            Roll.SetNodeInsertKey(false);
        }
    }

    // Plays from the playback position, a song having no loop of the window's own to offer.
    void IPlayback.Play(bool isLooping)
    {
        StartPlaybackAtPosition();
    }

    // Plays from the playback position, the events built afresh.
    private void StartPlaybackAtPosition()
    {
        if (_audio is null)
        {
            return;
        }

        var (events, length) = SequenceBuilder.Build(_song, _exportOptions, PlaybackEndTick(_positionColumns));
        _audio.Mixer.StartSequence(events, length, SamplesAtTick(PositionTicks), PlaybackLoopSample(_positionColumns));
        _playStart = _positionColumns;
        Transport.Buttons.ShowPause();
        _playheadTimer.Start();
    }

    // Stops the audio and leaves the playback position where the song had got to, so Play resumes from there.
    void IPlayback.Pause()
    {
        if (_audio is null)
        {
            return;
        }

        _audio.Mixer.PauseSequence();
        ShowMixerPosition(_audio);
        ShowPlaybackStopped();
    }

    // Stops the song and takes the playback position back to where the run started.
    void IPlayback.StopWhereStarted()
    {
        _audio?.Mixer.StopSequence();
        ShowStoppedAtPlayStart();
    }

    // Takes the playback position back to the song's start.
    void IPlayback.Rewind()
    {
        StopPlayback();
    }

    // Shows playback stopped and the playback position back where the run started, brought onto the roll and into view.
    private void ShowStoppedAtPlayStart()
    {
        ShowPlaybackStopped();
        ShowPosition(_playStart);
        ClampPositionToRoll();
        FollowPlayhead();
    }

    // Stops the audio and takes the playback position back to the song's start.
    private void StopPlayback()
    {
        _audio?.Mixer.StopSequence();
        ShowPlaybackStopped();
        SetPosition(0);
    }

    // Stops the playhead and turns the transport's button back to a play.
    private void ShowPlaybackStopped()
    {
        _playheadTimer.Stop();
        Transport.Buttons.ShowPlay();
    }

    // Moves the playback position to a tick, jumping a run that is playing there.
    private void SetPosition(int tick)
    {
        ShowPosition(tick / (double)Song.GridTicks);
        if (IsSongPlaying)
        {
            StartPlaybackAtPosition();
        }
    }

    // Where the selected notes stop, or null with none selected.
    private int? SelectionEndTick()
    {
        return Roll.SelectedSpan?.EndTick;
    }

    // Where the selected units, or else the selected notes, start and end, or null with nothing selected.
    private (int StartTick, int EndTick)? SelectedSpan()
    {
        return UnitLaneHoldingSelection() is { } lane ? lane.SelectedSpan : Roll.SelectedSpan;
    }

    // Moves the playback position to the end of what the clipboard just took or laid down, while stopped.
    private void MovePositionAfterClipboard(int? endTick)
    {
        if (endTick is not int tick || IsSongPlaying)
        {
            return;
        }

        SetPosition(tick);
    }

    // Brings the ruler and the lanes to the roll's length, and the playback position back onto it.
    private void RefreshRollExtent()
    {
        RefreshRulerAndLanes();
        ClampPositionToRoll();
    }

    // Brings the playback position back onto the roll where an edit shortened the roll past it.
    private void ClampPositionToRoll()
    {
        if (_positionColumns > _song.RollColumnCount)
        {
            ShowPosition(_song.RollColumnCount);
        }
    }

    // Puts the playback position at a column and draws it over the roll, the ruler and the lanes and on the transport bar, and hands it to the
    // instrument panel, whose envelope graph is drawn at the tempo there.
    private void ShowPosition(double columns)
    {
        _positionColumns = columns;
        Markers.PlayheadStep = columns;
        ShowPlaybackTime();
        Instruments.ShowPlaybackPosition(PositionTicks);
    }

    // Puts the playback position where the mixer's run has got to.
    private void ShowMixerPosition(AudioEngine audio)
    {
        ShowPosition(TickAtMixerPosition(audio) / Song.GridTicks);
    }

    // The tick the mixer's run has got to, under the tempo map as it stands.
    private double TickAtMixerPosition(AudioEngine audio)
    {
        return TempoMap.For(_song).TickAt(audio.Mixer.PlayPositionSeconds);
    }

    // Writes the transport bar's timer - where playback is and how long the song runs - and puts its position slider where the line is.
    private void ShowPlaybackTime()
    {
        Transport.ShowPosition(PositionTicks, _song.RollLengthTicks, TempoMap.For(_song).SecondsAt(PositionTicks), _song.TotalSeconds);
    }

    // Hands the transport bar's playback sliders to the mixer, and its position slider to the playback position.
    private void WireTransport()
    {
        Transport.PlaybackChanged += ApplyPlayback;
        Transport.PositionMoved += ticks => SetPosition((int)Math.Round(ticks));
    }

    // Lines the transport bar's sliders up with the piano keys and its timer with the panels' right edge.
    private void AlignTransport()
    {
        Transport.AlignEnds(Keys, PanelStack.IsVisible ? PanelStack : null);
    }

    // Hands the three playback values to the mixer.
    private void ApplyPlayback()
    {
        if (_audio is null)
        {
            return;
        }

        _audio.Mixer.SetPlaybackVolume(Transport.VolumeGain);
        _audio.Mixer.SetPlaybackSpeed(Transport.SpeedMultiplier);
        _audio.Mixer.SetPlaybackTranspose(Transport.TransposeSemitones);
    }

    // Moves the playhead with the run, or takes it back to where the run started once the song has reached its end.
    private void OnPlayheadTick(object? sender, EventArgs e)
    {
        if (_audio is null)
        {
            return;
        }

        if (!_audio.Mixer.IsPlaying)
        {
            ShowStoppedAtPlayStart();
            return;
        }

        ShowMixerPosition(_audio);
        FollowPlayhead();
    }

    // Scrolls the playback line to the view's left edge where the run has taken it out of view, unless that is turned off or the view is moved by hand.
    private void FollowPlayhead()
    {
        if (!FollowPlaybackItem.IsChecked || IsViewMovedByHand())
        {
            return;
        }

        _rollFollower.KeepInView(_positionColumns * RollMetrics.CellWidth);
    }

    // Whether the user is moving the view, besides by its scroll bar: panning the roll, sweeping a selection or dragging one of the ruler's flags.
    private bool IsViewMovedByHand()
    {
        return Roll.IsPanning || Roll.IsSweeping || Ruler.IsDraggingMarker;
    }

    // The tick playback stops at for a run starting at a column.
    private int PlaybackEndTick(double startColumn)
    {
        return _song.PlaybackEndTick(startColumn * Song.GridTicks);
    }

    // Where a run starting at a column goes back to on reaching the end, in samples, or null for a run that stops there.
    private long? PlaybackLoopSample(double startColumn)
    {
        if (!_song.IsLooping || !_song.IsEndEnabled || startColumn * Song.GridTicks >= _song.EndTick)
        {
            return null;
        }

        return SamplesAtTick(_song.LoopTick);
    }

    // Stops every audition, beside what the stop button does to the song.
    private void OnStopClick(object? sender, RoutedEventArgs e)
    {
        StopAllAuditions();
    }
}
