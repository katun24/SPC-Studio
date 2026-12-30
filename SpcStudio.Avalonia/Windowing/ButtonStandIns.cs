using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SpcStudio;

// The menu items and shortcuts that do a window's buttons' work, each pressable only where its button is.
public static class ButtonStandIns
{
    // Whether a button can be pressed now: shown and not grayed.
    public static bool IsPressable(Button button)
    {
        return button.IsVisible && button.IsEnabled;
    }

    // Grays each menu item whose button cannot be pressed now.
    public static void GrayLikeButtons(IEnumerable<(MenuItem Item, Button Button)> itemButtons)
    {
        foreach (var (item, button) in itemButtons)
        {
            item.IsEnabled = IsPressable(button);
        }
    }

    // Presses the button of the shortcut a key press is, where the button can be pressed, marking the press handled, and answers whether it was any of them.
    public static bool TryPressOnShortcut(KeyEventArgs e, IEnumerable<(string Shortcut, Button Button)> shortcutButtons)
    {
        return Shortcuts.TryRun(e, shortcutButtons.Select(shortcutButton => (shortcutButton.Shortcut, (Action)(() => PressIfPressable(shortcutButton.Button)))));
    }

    // Raises a button's click as a press would, where the button can be pressed.
    private static void PressIfPressable(Button button)
    {
        if (IsPressable(button))
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        }
    }
}
