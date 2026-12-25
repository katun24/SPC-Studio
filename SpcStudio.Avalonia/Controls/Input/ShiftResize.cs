namespace SpcStudio.Controls;

// How Shift steers a surface a click places on - the roll and a lane of units alike: a running drag switched between moving and resizing, and with no
// drag running the placement preview's own resize begun and ended, the latch a Shift+wheel sets holding the resize off until Shift is let go.
public sealed class ShiftResize<T>
{
    private readonly PlacementPreview<T> _preview;
    private readonly IShiftResizeSurface _surface;

    // Whether the running drag holds what its press placed and resizes it, with or without Shift.
    private bool _isPlacementResize;

    // Takes the preview Shift resizes and the surface whose drag it switches.
    public ShiftResize(PlacementPreview<T> preview, IShiftResizeSurface surface)
    {
        _preview = preview;
        _surface = surface;
    }

    // Whether the running drag resizes what it holds rather than moving it.
    public bool IsDragResizing { get; set; }

    // The side of the grabbed block the running drag resizes it by, which Shift leaves alone, or null for a drag of the whole block.
    public BlockSide? DraggedSide { get; private set; }

    // Starts a drag of whole blocks, or of one side of them, moving or resizing what it holds.
    public void BeginDrag(BlockSide? draggedSide, bool isResizing)
    {
        DraggedSide = draggedSide;
        IsDragResizing = isResizing;
        _isPlacementResize = false;
    }

    // Has the drag just started resize what its press placed, where that is what dragging a placement does, once it leaves the snap step pressed in.
    public void HoldPlacement()
    {
        if (!PlacementDrag.DoesResize)
        {
            return;
        }

        _isPlacementResize = true;
        IsDragResizing = false;
    }

    // Starts the resize of what the press placed where the drag has left the snap step it was pressed in.
    public void FollowPlacement(int ticksMoved)
    {
        if (_isPlacementResize && ticksMoved != 0)
        {
            IsDragResizing = true;
        }
    }

    // Tells a running drag, or the preview under the cursor, whether Shift is down.
    public void SetModifier(bool isShiftHeld)
    {
        if (!_preview.ShouldActOnShift(isShiftHeld))
        {
            return;
        }

        if (_surface.IsDragRunning)
        {
            SwitchDragMode(isShiftHeld);
            return;
        }

        if (isShiftHeld == _preview.IsResizing)
        {
            return;
        }

        if (!isShiftHeld)
        {
            _preview.EndResize();
            _surface.ShowPreviewAtCursor();
            return;
        }

        if (_preview.TryBeginResize())
        {
            _surface.RebasePreviewResize();
        }
    }

    // Turns the resize off until Shift is let go.
    public void Suppress()
    {
        SetModifier(false);
        _preview.SuppressResizeUntilShiftReleased();
    }

    // Switches a running drag of whole blocks between moving and resizing, keeping what the last mode did, or leaves alone one resizing what it placed.
    private void SwitchDragMode(bool isResizing)
    {
        if (DraggedSide is not null || _isPlacementResize || IsDragResizing == isResizing)
        {
            return;
        }

        _surface.RebaseDrag();
        IsDragResizing = isResizing;
        _surface.FollowCursorWithDrag();
    }
}
