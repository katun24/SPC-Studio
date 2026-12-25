using Avalonia.Input;

namespace SpcStudio.Controls;

// What the play key, the pause key and the transport's two buttons do, one answer for every window with a playback marker.
public sealed class PlaybackControls
{
    private readonly IPlayback _playback;

    // Ties the transport's buttons to what a window plays: the one plays and pauses, a play looping while Shift turns the button into a loop, and the other
    // stops what plays and rewinds what does not.
    public PlaybackControls(TransportButtons buttons, IPlayback playback)
    {
        _playback = playback;
        buttons.PlayPauseClick += (_, _) => PlayOrPause(buttons.IsShiftHeld);
        buttons.StopClick += (_, _) => StopOrRewind();
    }

    // Answers a key press, given the element that has the focus and whether the window reads the press as its play key: the play key plays, looping where it
    // is asked to, or stops what plays, and the pause key pauses or plays - answering whether it took the key.
    public bool TryTakeKey(KeyEventArgs e, IInputElement? focused, bool isPlayKey, bool isLooping = false)
    {
        if (isPlayKey)
        {
            PlayOrStop(isLooping);
        }
        else if (WindowKeys.IsPauseKey(e, focused))
        {
            PlayOrPause(isLooping: false);
        }
        else
        {
            return false;
        }

        e.Handled = true;
        return true;
    }

    // Stops what plays, or else plays, over and over where it is asked to loop.
    public void PlayOrStop(bool isLooping)
    {
        if (!TryStopWhatPlays())
        {
            _playback.Play(isLooping);
        }
    }

    // Pauses what plays, or else plays, over and over where it is asked to loop.
    private void PlayOrPause(bool isLooping)
    {
        if (_playback.IsPlaying)
        {
            _playback.Pause();
            return;
        }

        _playback.Play(isLooping);
    }

    // Stops what plays where it started, or puts the playback marker at the very start where nothing plays.
    private void StopOrRewind()
    {
        if (!TryStopWhatPlays())
        {
            _playback.Rewind();
        }
    }

    // Stops what plays where it started, answering whether anything played.
    private bool TryStopWhatPlays()
    {
        if (!_playback.IsPlaying)
        {
            return false;
        }

        _playback.StopWhereStarted();
        return true;
    }
}
