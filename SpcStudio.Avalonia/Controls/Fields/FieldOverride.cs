using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// The slot between a panel row's label and its rail, one square button wide or as wide as the buttons the markup puts there side by side, holding the
// switch that says where the row's value comes from, those buttons, or nothing.
public sealed class FieldOverride : StackPanel
{
    private readonly IconSwitch _iconSwitch;

    // Builds the slot holding a hidden switch, at least the theme's square button wide, its buttons and its sides spaced by its gap between two controls.
    public FieldOverride()
    {
        _iconSwitch = new IconSwitch { IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
        _iconSwitch.Cycled += state => Cycled?.Invoke(state);
        Children.Add(_iconSwitch);
        Orientation = Orientation.Horizontal;
        Spacing = Space.Px8;
        MinWidth = ThemeResource.FieldHeight;
        Margin = new Thickness(0, 0, Space.Px8, 0);
    }

    // Raised with the state a press on the switch asked for.
    public event Action<int>? Cycled;

    // The glyphs the switch cycles through, in order; setting a non-empty run is what shows the switch.
    public IReadOnlyList<Geometry>? Icons
    {
        get
        {
            return _iconSwitch.Icons;
        }
        set
        {
            _iconSwitch.Icons = value;
            _iconSwitch.IsVisible = value is { Count: > 0 };
        }
    }

    // Where a press out of the switch's mixed state goes.
    public int MixedGoesTo
    {
        get
        {
            return _iconSwitch.MixedGoesTo;
        }
        set
        {
            _iconSwitch.MixedGoesTo = value;
        }
    }

    // Which state the switch shows, or null for its mixed state.
    public int? State
    {
        get
        {
            return _iconSwitch.State;
        }
        set
        {
            _iconSwitch.State = value;
        }
    }
}
