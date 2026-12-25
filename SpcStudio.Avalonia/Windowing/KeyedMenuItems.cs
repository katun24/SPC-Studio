using Avalonia.Controls;
using Avalonia.Input;

namespace SpcStudio;

// Menu items built in code, each showing the key that does the same beside it.
public static class KeyedMenuItems
{
    // A menu item with a header and the key of a shortcut shown beside it, or no key where none is given.
    public static MenuItem Of(string header, string? shortcut)
    {
        return new MenuItem { Header = header, InputGesture = shortcut is null ? null : KeyGesture.Parse(shortcut) };
    }
}
