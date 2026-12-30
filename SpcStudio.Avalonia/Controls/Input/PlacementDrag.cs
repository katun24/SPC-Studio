namespace SpcStudio.Controls;

// What dragging a just placed note or lane unit does before the mouse button is released.
public static class PlacementDrag
{
    // Whether the drag resizes what was placed rather than moving it.
    public static bool DoesResize { get; set; }
}
