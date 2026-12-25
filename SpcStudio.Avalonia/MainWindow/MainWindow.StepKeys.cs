using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpcStudio.Controls;

namespace SpcStudio;

// The keys held with the wheel to step through a list from anywhere in this window or its panel windows: C the channels, I the instruments and S the
// snap sizes.
public partial class MainWindow
{
    private Key? _heldStepKey;

    // Hangs the wheel handler that steps with a held key on a window, ahead of every control in it, and forgets the held key when the window is left.
    private void StepWithHeldKeyIn(Window window)
    {
        window.AddHandler(PointerWheelChangedEvent, OnWheelWithStepKeyHeld, RoutingStrategies.Tunnel);
        window.Deactivated += (_, _) => _heldStepKey = null;
    }

    // What a key held with the wheel steps by a number of wheel steps, or nothing for a key that steps nothing.
    private Action<int>? StepOfKey(Key key)
    {
        return key switch
        {
            Key.C => StepChannel,
            Key.I => Instruments.StepInstrument,
            Key.S => steps => FieldSteps.StepCombo(SnapBox, steps),
            _ => null,
        };
    }

    // Holds C, I or S going down with no modifier as the key the wheel steps with, unless the field with the focus takes it as typing.
    private void HoldStepKey(KeyEventArgs e, IInputElement? focused)
    {
        if (e.KeyModifiers != KeyModifiers.None || StepOfKey(e.Key) is null || FieldInput.TakesText(focused, e.KeySymbol))
        {
            return;
        }

        _heldStepKey = e.Key;
    }

    // Lets go of the held step key as it comes up.
    private void ReleaseStepKey(KeyEventArgs e)
    {
        if (e.Key == _heldStepKey)
        {
            _heldStepKey = null;
        }
    }

    // Steps what the held key steps by a notch with no modifier, the notch doing nothing else wherever the pointer is.
    private void OnWheelWithStepKeyHeld(object? sender, PointerWheelEventArgs e)
    {
        if (_heldStepKey is not { } key || e.KeyModifiers != KeyModifiers.None || StepOfKey(key) is not { } step)
        {
            return;
        }

        e.Handled = true;
        int steps = FieldSteps.StepOf(e);
        if (steps != 0)
        {
            step(steps);
        }
    }
}
