namespace SpcStudio.Controls;

// What a lane of units offers the window, with the unit's own type left out: the selection, the clipboard and the keys that act on them.
public interface IUnitLane : IClipboardSurface
{
    // Raised where this lane has taken the unit selection, for every other lane to drop its own and for the window to drop the roll's.
    event Action? SelectionTaken;

    // Whether any unit is selected, which is what Delete and copy act on.
    bool HasSelection { get; }

    // Where the earliest selected unit starts and the latest ends, or null with nothing selected.
    (int StartTick, int EndTick)? SelectedSpan { get; }

    // Whether this lane is the one a paste should read.
    bool HasClipboard { get; }

    // Whether a unit covers the song's first tick.
    bool HasStartUnit { get; }

    // Puts a fresh unit at the song's start, or takes the unit covering it away, as one edit recorded under the control it came from.
    void SetStartUnit(bool isOn, object undoSource);

    // Puts the clipboard down at a tick.
    bool Paste(int anchorTick);

    // Moves the selection along by a tick count as one group held off the song's start, as an edit recorded under a source.
    void MoveSelected(int stepTicks, object undoSource);

    // Lays the selected units down again at the one default length from now on, until the selection changes.
    void UsePlacedLengthForSelection();

    // Drops the unit selection, which selecting notes does.
    void ClearUnitSelection();

    // Tells a drag in progress, or the preview under the cursor, whether Shift is down.
    void SetResizeModifier(bool isShiftHeld);

    // Turns the resize off until Shift is let go.
    void SuppressResize();

    // Re-runs the cursor over content a scroll or a zoom has moved under it.
    void ContentMoved();
}
