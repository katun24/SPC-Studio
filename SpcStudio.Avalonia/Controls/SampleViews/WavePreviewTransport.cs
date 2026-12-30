using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SpcStudio.Audio;

namespace SpcStudio.Controls;

// A waveform's preview driven from its window's transport, keys and markers: the rest of the audio from the marker, or the selection, played once or over
// and over, re-aimed as the marker or the selection moves, with a playhead over the waveform - the window starting and re-aiming its own player.
public sealed class WavePreviewTransport : IPlayback
{
    private readonly DispatcherTimer _playheadTimer = PlayheadTimer.Build();
    private readonly WaveformView _waveform;
    private readonly TransportButtons _transport;
    private readonly PlaybackControls _playbackControls;
    private readonly Func<PointPreview?> _player;
    private readonly Action<WaveSpan> _startOn;
    private readonly Action<WaveSpan, double> _retargetOn;
    private bool _isPreviewingSelection;
    private bool _isPreviewLooped;
    private bool _isLoaded;
    private bool _isPauseMovingMarker;

    // Ties a window's transport buttons, keys and waveform to its player, which is started on a span and re-aimed at one - with the new rate over the old
    // one - by the window, and stops it as the window closes.
    public WavePreviewTransport(Window window, WaveformView waveform, TransportButtons transport, Func<PointPreview?> player, Action<WaveSpan> startOn,
        Action<WaveSpan, double> retargetOn)
    {
        _waveform = waveform;
        _transport = transport;
        _player = player;
        _startOn = startOn;
        _retargetOn = retargetOn;
        transport.FollowShiftIn(window, () => !IsPlaying);
        _playbackControls = new PlaybackControls(transport, this);
        waveform.MarkerMoved += OnMarkerMoved;
        waveform.SelectionChanged += OnSelectionChanged;
        _playheadTimer.Tick += OnPlayheadTick;
        window.Closed += (_, _) => Stop();
    }

    // Raised whenever the preview is stopped, from here or by the window.
    public event Action? Stopped;

    // Raised wherever playing moves the playhead: on every tick of a running preview, and where stopping one takes it back to the marker.
    public event Action? PlayheadMoved;

    // Whether the preview is sounding.
    public bool IsPlaying
    {
        get
        {
            return _player()?.IsPlaying == true;
        }
    }

    // Answers the play key, which plays or stops, and the selection's shortcut, which plays the selection - either looping with Shift - and the pause key,
    // given the element that has the focus, answering whether it took the key.
    public bool TryTakeKey(KeyEventArgs e, IInputElement? focused)
    {
        if (Shortcuts.IsPressed(e, Shortcuts.PlaySelection, Shortcuts.PlaySelectionLooping))
        {
            PlaySelection(isLooping: Shortcuts.IsPressed(e, Shortcuts.PlaySelectionLooping));
            e.Handled = true;
            return true;
        }

        bool isLoopKey = Shortcuts.IsPressed(e, Shortcuts.PlayLooping);
        return _playbackControls.TryTakeKey(e, focused, isLoopKey || Shortcuts.IsPressed(e, Shortcuts.Play), isLoopKey);
    }

    // Stops the preview and takes its playhead off the waveform.
    public void Stop()
    {
        _playheadTimer.Stop();
        _player()?.Stop();
        _isLoaded = false;
        _waveform.PlayPoint = null;
        _transport.ShowStart();
        Stopped?.Invoke();
    }

    // Re-aims a running preview at what would be played now, the audio moved to the same moment of points at a new rate - the new rate over the old one -
    // inside the new range.
    public void RetargetAtRate(double newRateOverOld)
    {
        if (RetargetedPreview(newRateOverOld) is not null)
        {
            ShowPlayPoint();
        }
    }

    // Re-aims a running preview at what would be played now, leaving the audio where it is inside the new range.
    public void Retarget()
    {
        RetargetAtRate(Sample.WholeRateFraction);
    }

    // Stops the preview, its playhead going back to the marker it started from.
    void IPlayback.StopWhereStarted()
    {
        Stop();
        PlayheadMoved?.Invoke();
    }

    // Drops a paused preview and puts the marker back at the start.
    void IPlayback.Rewind()
    {
        Stop();
        _waveform.MoveMarkerTo(0);
    }

    // Pauses the preview and puts the marker where it paused, which is where a resume plays from.
    void IPlayback.Pause()
    {
        _player()?.Pause();
        _playheadTimer.Stop();
        if (_player()?.Point is int pausedPoint)
        {
            FlagGuard.RunWithFlagSet(ref _isPauseMovingMarker, () => _waveform.MoveMarkerTo(pausedPoint));
            Retarget();
        }

        _transport.ShowStart();
    }

    // Resumes a paused preview, or starts one at the marker where none is loaded, over and over where it is asked to loop.
    void IPlayback.Play(bool isLooping)
    {
        if (_player() is not { } player)
        {
            return;
        }

        if (player.Point is not null)
        {
            ResumePreview(player, isLooping);
            return;
        }

        _isPreviewingSelection = false;
        StartPreview(isLooping);
    }

    // Carries a paused preview on from where it stopped, looping it from then on where it is asked to.
    private void ResumePreview(PointPreview player, bool isLooping)
    {
        if (isLooping && !_isPreviewLooped)
        {
            _isPreviewLooped = true;
            Retarget();
        }

        player.Resume();
        ShowPreviewRunning();
    }

    // Plays the selection from its start with the marker put there, over and over where it is asked to loop - from its start again where a preview is
    // playing or paused - or plays, stops or resumes as the play key does where nothing is selected.
    private void PlaySelection(bool isLooping)
    {
        if (_player() is null)
        {
            return;
        }

        if (!_waveform.HasSelection)
        {
            _playbackControls.PlayOrStop(isLooping);
            return;
        }

        Stop();
        _waveform.MoveMarkerTo(_waveform.SelectionStart);
        _isPreviewingSelection = true;
        StartPreview(isLooping);
    }

    // Starts a preview of what would be played now, over and over where it is asked to loop, and shows it running, where there is anything to play.
    private void StartPreview(bool isLooping)
    {
        _isPreviewLooped = isLooping;
        if (SpanToPreview() is not { } span)
        {
            return;
        }

        _isLoaded = true;
        _startOn(span);
        ShowPreviewRunning();
    }

    // Shows the transport's pause button and sets the playhead moving.
    private void ShowPreviewRunning()
    {
        _transport.ShowPause();
        _playheadTimer.Start();
    }

    // Re-aims a running preview at the rest of the audio from the marker that moved, jumping the audio to it, unless a pause moved the marker.
    private void OnMarkerMoved()
    {
        if (_isPauseMovingMarker)
        {
            return;
        }

        _isPreviewingSelection = false;
        if (RetargetedPreview(Sample.WholeRateFraction) is not { } player)
        {
            return;
        }

        player.SeekToStart();
        ShowPlayPoint();
    }

    // Re-aims a running preview of the selection at the selection as it now is, or at the rest of the audio from the marker where nothing is left
    // selected, leaving the audio where it is.
    private void OnSelectionChanged()
    {
        if (!_isPreviewingSelection)
        {
            return;
        }

        _isPreviewingSelection = _waveform.HasSelection;
        Retarget();
    }

    // Hands a running preview what would be played now, at a new rate over the old one, and answers the player, or null where none runs, stopping one
    // that has nothing left to play.
    private PointPreview? RetargetedPreview(double newRateOverOld)
    {
        if (_player() is not { } player || !_isLoaded)
        {
            return null;
        }

        if (SpanToPreview() is not { } span)
        {
            Stop();
            return null;
        }

        _retargetOn(span, newRateOverOld);
        return player;
    }

    // What would be played as things stand - the selection where it is what plays, or the rest of the audio from the marker - or null where there is
    // nothing to play.
    private WaveSpan? SpanToPreview()
    {
        if (_waveform.Wave is not { } wave)
        {
            return null;
        }

        int pointCount = wave.PointCount;
        int start = _isPreviewingSelection ? _waveform.SelectionStart : _waveform.MarkerPoint;
        int end = _isPreviewingSelection ? _waveform.SelectionEnd : pointCount;
        if (start >= Math.Min(end, pointCount))
        {
            return null;
        }

        return new WaveSpan(start, end, LoopPointOf(wave, start));
    }

    // Where a preview starting at a point goes back to at its end: the selection's own start, the audio's loop point, the audio's first point for a
    // preview looped by Shift of audio that does not loop, or nowhere for any other preview of audio that does not loop.
    private int LoopPointOf(WaveAudio wave, int startPoint)
    {
        int loopStartPoint = wave.LoopStartPoint ?? 0;
        if (_isPreviewingSelection && (wave.DoesLoop || _isPreviewLooped))
        {
            return startPoint;
        }

        return _isPreviewLooped ? PointPreview.LoopPointOfWholeLooped(wave.DoesLoop, loopStartPoint) : PointPreview.LoopPointOfWhole(wave.DoesLoop, loopStartPoint);
    }

    // Moves the playhead to where the preview has reached, and notices a preview that ran to its end.
    private void OnPlayheadTick(object? sender, EventArgs e)
    {
        if (_player() is not { } player)
        {
            return;
        }

        ShowPlayPoint();
        PlayheadMoved?.Invoke();
        if (player.IsPlaying)
        {
            return;
        }

        _playheadTimer.Stop();
        _transport.ShowStart();
    }

    // Draws the playhead where the preview has reached.
    private void ShowPlayPoint()
    {
        _waveform.PlayPoint = _player()?.Point;
    }

    // One stretch of audio to preview: where it starts and ends, and where it loops back to.
    public readonly record struct WaveSpan(int StartPoint, int EndPoint, int LoopPoint);
}
