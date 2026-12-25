namespace SpcStudio.Model;

// The Audio Editor's own undo and redo stacks: each state is the audio showing, which of its channels are soloed, whether it plays them mixed into one
// and the view they were changed through.
public sealed class AudioEditorHistory : UndoHistory<AudioEditorState>
{
    // A history starting from the editor before any audio is opened.
    public AudioEditorHistory() : base(AudioEditorState.Empty)
    {
    }

    // Starts again from a state, as audio is opened.
    public void Reset(AudioEditorState state)
    {
        ResetTo(state);
    }

    // Takes a state as an undo step, an undo and a redo each putting the editor back where the state they restore was seen from; false where nothing
    // changed.
    public bool Record(AudioEditorState newState, AudioEditorView viewBefore, object? source)
    {
        return RecordState(newState, Current with { View = viewBefore }, source);
    }
}
