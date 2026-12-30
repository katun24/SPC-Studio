using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// A header's word at the left of a row, in the panel header look, an hourglass beside it while what stands under it is worked out, and whatever controls
// the row is given standing at its right end.
public class HeaderRow : ThemedGrid
{
    private const string ColumnLayout = "Auto,*,Auto";
    private const int WaitIconColumn = 1;
    private const int ControlColumn = 2;

    private readonly TextBlock _header = new() { VerticalAlignment = VerticalAlignment.Center };

    // The hourglass beside the word.
    private readonly IconShape _waitIcon = new()
    {
        Data = AppIcons.TimerSand,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(Space.Px8, 0, 0, 0),
        IsVisible = false,
    };

    // Builds the row's columns, its word and its hourglass.
    public HeaderRow()
    {
        ColumnDefinitions = new ColumnDefinitions(ColumnLayout);
        _header.Classes.Add(ThemeClasses.PanelHeader);
        _waitIcon.Fill = ThemeResource.TextSecondaryBrush;
        SetColumn(_waitIcon, WaitIconColumn);
        Children.Add(_header);
        Children.Add(_waitIcon);
    }

    // The word at the left of the row.
    public string? Header
    {
        get
        {
            return _header.Text;
        }
        set
        {
            _header.Text = value;
        }
    }

    // Whether the hourglass stands beside the word.
    public bool IsWaitIconShown
    {
        get
        {
            return _waitIcon.IsVisible;
        }
        set
        {
            _waitIcon.IsVisible = value;
        }
    }

    // Stands every control the row was given in its right-hand column.
    protected override void OnInitialized()
    {
        base.OnInitialized();
        foreach (var control in Children.Where(child => child != _header && child != _waitIcon))
        {
            SetColumn(control, ControlColumn);
        }
    }
}
