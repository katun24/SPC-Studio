using SpcStudio.Audio;

namespace SpcStudio.Model;

// What the Audio Editor shows - its audio, which of its channels are soloed and whether it plays them mixed into one - with the view it was changed
// through.
public sealed record AudioEditorState(OpenedAudio? Audio, bool[] SoloedChannels, bool IsPlayedAsMono, AudioEditorView View) : IUndoState<AudioEditorState>
{
    // The editor before any audio is opened.
    public static readonly AudioEditorState Empty = new(null, [], false, default);

    // Whether the two show the same audio with the same channels soloed, played mixed into one or not alike, the view aside.
    public bool HoldsSameStateAs(AudioEditorState other)
    {
        return ReferenceEquals(Audio, other.Audio) && SoloedChannels.SequenceEqual(other.SoloedChannels) && IsPlayedAsMono == other.IsPlayedAsMono;
    }
}
