namespace SpcStudio.Model;

// Whether a history has a step to undo and a step to redo.
public interface IUndoSteps
{
    public bool CanUndo { get; }
    public bool CanRedo { get; }
}
