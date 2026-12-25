namespace SpcStudio.Controls;

// What a window hands the controls that play, pause and stop: whether it is playing, and the steps that start and end what it plays.
public interface IPlayback
{
    // Whether what the window plays is sounding, which a paused one is not.
    bool IsPlaying { get; }

    // Plays from the playback marker, carrying a paused run on, over and over where it is asked to loop and the window has a loop to offer.
    void Play(bool isLooping);

    // Pauses with the playback marker left where playback got to.
    void Pause();

    // Stops with the playback marker back where playback started.
    void StopWhereStarted();

    // Puts the playback marker at the very start of what the window plays.
    void Rewind();
}
