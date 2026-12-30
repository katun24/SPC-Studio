using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SpcStudio.Controls;

// What the mouse buttons are doing, asked the same way everywhere.
public static class PointerButtons
{
    // Whether the left, middle or right button is down now, as the last press, movement or release over any window or popup left it.
    public static bool IsAnyHeldNow { get; private set; }

    // Follows which buttons are down over every window and popup.
    public static void FollowEveryButton()
    {
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>(NoteButtons, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>(NoteButtons, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerReleasedEvent.AddClassHandler<TopLevel>(NoteButtons, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // Whether the left, middle or right button is down.
    public static bool IsAnyHeld(PointerPointProperties buttons)
    {
        return buttons.IsLeftButtonPressed || buttons.IsMiddleButtonPressed || buttons.IsRightButtonPressed;
    }

    // Whether the left or right button is down.
    public static bool IsLeftOrRightHeld(PointerPointProperties buttons)
    {
        return buttons.IsLeftButtonPressed || buttons.IsRightButtonPressed;
    }

    // Whether a press is the right button's own, not any press while it happens to be held.
    public static bool IsRightPress(PointerEventArgs e)
    {
        return e.GetCurrentPoint(null).Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed;
    }

    // Whether a movement is the right button going down while the left one is held, which arrives as a movement rather than as a press of its own.
    public static bool IsRightPressWithLeftHeld(PointerEventArgs e)
    {
        return IsRightPress(e) && e.GetCurrentPoint(null).Properties.IsLeftButtonPressed;
    }

    // Notes whether any button is down after a pointer event.
    private static void NoteButtons(TopLevel topLevel, PointerEventArgs e)
    {
        IsAnyHeldNow = IsAnyHeld(e.GetCurrentPoint(topLevel).Properties);
    }
}
