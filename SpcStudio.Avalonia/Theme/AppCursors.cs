using Avalonia.Input;

namespace SpcStudio.Theme;

// The pointer shapes the app sets in code rather than through the theme.
public static class AppCursors
{
    public static readonly Cursor Hand = new(StandardCursorType.Hand);
    public static readonly Cursor HorizontalResize = new(StandardCursorType.SizeWestEast);
}
