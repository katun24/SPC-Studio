using Avalonia;
using Avalonia.Layout;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// A button under a section's rows that adds one, a '+' unless it is given another icon: a square icon button, a gap below the last of the rows.
public class AddRowButton : ThemedButton
{
    // Builds the button with its icon, its place and its look.
    public AddRowButton()
    {
        Classes.Add(ThemeClasses.SquareIcon);
        HorizontalAlignment = HorizontalAlignment.Left;
        Margin = new Thickness(0, Space.Px6, 0, 0);
        Content = new IconShape { Data = AppIcons.Plus };
    }
}
