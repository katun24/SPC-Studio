using Avalonia.Input;

namespace SpcStudio.Controls;

// The left and right arrow keys' move of a marker to the start or the end of a selection.
public static class SelectionEdgeKeys
{
    // Runs the move the modifiers held with the left or the right arrow key name, to the selection's start or its end, answering whether the key was taken.
    public static bool TryMoveToEdgeOfKey(KeyEventArgs e, (int Start, int End)? selection, Func<KeyModifiers, Action<int>?> moveOf)
    {
        if (selection is not (int start, int end) || EdgeOfKey(e.Key, start, end) is not int edge || moveOf(e.KeyModifiers) is not { } move)
        {
            return false;
        }

        move(edge);
        return true;
    }

    // The selection's start for the left arrow key and its end for the right, or null for any other key.
    private static int? EdgeOfKey(Key key, int start, int end)
    {
        return key switch
        {
            Key.Left => start,
            Key.Right => end,
            _ => null,
        };
    }
}
