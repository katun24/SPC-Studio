using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SpcStudio.Controls;

// What an undo step is, for the whole app: a gesture, which every pointer press in a window starts afresh, and the key an edit is recorded under is
// that gesture paired with the control the edit came from; everything one press makes while it is being handled being one step but the typing a
// field it takes the focus from saves, and a claim the press makes and the first edit it goes on to make being one step.
public static class EditStep
{
    private static object _currentGesture = new();
    private static object? _pressBeingHandled;

    // The source every claim records under: a press turning an inert control live, which the first edit the same press goes on to make joins.
    public static readonly object ClaimSource = new();

    // Starts a new gesture on every pointer press in every window, and marks every press in a window or a popup for as long as it is being handled.
    public static void StartGestureOnEveryPress()
    {
        InputElement.PointerPressedEvent.AddClassHandler<Window>((_, _) => StartGesture(), RoutingStrategies.Tunnel);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => MarkPressBeingHandled(), RoutingStrategies.Tunnel);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => _pressBeingHandled = null, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // Parts what a window press makes from here on from what it made before, the typing a field it took the focus from saved being a step of its own.
    public static void PartPressFromSavedTyping()
    {
        StartGesture();
        MarkPressBeingHandled();
    }

    // The key an edit is recorded under - the gesture, the control and the press being handled - or null for an edit that is no control's made outside
    // a press, which never merges.
    public static object? UndoKeyFor(object? source)
    {
        if (source is null && _pressBeingHandled is null)
        {
            return null;
        }

        return new UndoKey(_currentGesture, source, _pressBeingHandled);
    }

    // Starts a gesture, which no edit made before it shares.
    private static void StartGesture()
    {
        _currentGesture = new object();
    }

    // Marks a press as being handled, which no edit made before it shares.
    private static void MarkPressBeingHandled()
    {
        _pressBeingHandled = new object();
    }
}
