using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SpcStudio.Controls;
using SpcStudio.Theme;

namespace SpcStudio;

// Every window of the app: its title bar darkened, its keys heard ahead of whatever has the focus, closed by a bare Escape unless it is the main
// window, a field's focus dropped by any press outside it, and a close held back while the window has a question to ask first.
public abstract class AppWindow : Window
{
    private bool _isCloseConfirmed;

    // The field a press outside it last took the focus out of to nothing, which the window would otherwise give the focus back to as it comes to the front.
    private TextBox? _fieldDroppedByPress;

    // Darkens the title bar, hooks the window's key handlers ahead of every control in it, and hooks the press handler that drops a field's focus and the
    // focus handler that ends a dropped field's being kept unfocused.
    protected AppWindow()
    {
        DarkTitleBar.Apply(this);
        AddHandler(KeyDownEvent, (_, e) => OnKeyDownInWindow(e), RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => HandleWindowKeyUp(e), RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, (_, _) => ForgetDroppedFieldWhileActive(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerPressedEvent, (_, e) => TakeFocusOutOfFieldOnPressOutside(e), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // Whether a bare Escape closes the window, which it does in every window but the main one.
    protected virtual bool IsClosedByEscape
    {
        get
        {
            return true;
        }
    }

    // Whether closing the window has a question to ask first.
    protected virtual bool HasCloseQuestion
    {
        get
        {
            return false;
        }
    }

    // Shows a secondary window centered on this one by its frame, and owned by nothing.
    public void ShowBeside(AppWindow window)
    {
        window.FitBeforeShowing();
        var frameSize = FrameSize ?? ClientSize;
        var chromeSize = frameSize - ClientSize;
        var windowFrameSize = new Size(window.Width + chromeSize.Width, window.Height + chromeSize.Height);
        window.Position = WindowPlacement.CenteredOn(Position, frameSize, windowFrameSize, RenderScaling);
        window.Show();
    }

    // Sizes the window to what it holds just before it is shown beside another, which a window does nothing for unless it says otherwise.
    protected virtual void FitBeforeShowing()
    {
    }

    // Asks the window's question before it closes, answering whether it may, and lets it close without asking again where it may.
    public async Task<bool> ConfirmClose()
    {
        if (HasCloseQuestion && !await AskCloseQuestion())
        {
            return false;
        }

        _isCloseConfirmed = true;
        return true;
    }

    // Closes the window without asking its question, the caller having asked what it needed to already.
    protected void CloseWithoutAsking()
    {
        _isCloseConfirmed = true;
        Close();
    }

    // Holds a close back where the window has a question to ask first, to ask it, and otherwise does what the window does as it closes, unless the close was called off.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!_isCloseConfirmed && HasCloseQuestion)
        {
            e.Cancel = true;
            ConfirmThenClose();
            return;
        }

        if (e.Cancel)
        {
            return;
        }

        OnCloseGoingAhead();
    }

    // Does what the window does once a close is going ahead.
    protected virtual void OnCloseGoingAhead()
    {
    }

    // Asks the window's question before it closes, answering whether it may.
    protected virtual Task<bool> AskCloseQuestion()
    {
        return Task.FromResult(true);
    }

    // Takes the keyboard's focus off an element of another window or of a closed one once this window is active, so the keys pressed here come here,
    // and off a field a press took it out of, which the window has just given it back to.
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsActiveProperty || !IsActive)
        {
            return;
        }

        var focused = FocusManager?.GetFocusedElement();
        if (!IsFocusElsewhere(focused) && !IsFieldDroppedByPress(focused))
        {
            return;
        }

        FocusManager?.ClearFocus();
    }

    // Answers a key going down anywhere in the window, ahead of whatever has the focus, bar the Escape that closes it.
    protected virtual void HandleWindowKeyDown(KeyEventArgs e)
    {
    }

    // Answers a key coming up anywhere in the window, ahead of whatever has the focus.
    protected virtual void HandleWindowKeyUp(KeyEventArgs e)
    {
    }

    // Takes back what was typed into a text field with the focus on the undo key, closes the window on a bare Escape, leaving it to a rename field that
    // has the focus, and hands every other key to the window's own keys.
    private void OnKeyDownInWindow(KeyEventArgs e)
    {
        if (WindowKeys.IsUndo(e) && FocusedFieldText.TryEraseTyping(FocusManager?.GetFocusedElement()))
        {
            e.Handled = true;
            return;
        }

        if (!IsClosedByEscape || !WindowKeys.IsBareEscape(e) || RenameField.TakesEscape(FocusManager?.GetFocusedElement()))
        {
            HandleWindowKeyDown(e);
            KeepTabFromMovingFocus(e);
            return;
        }

        Close();
        e.Handled = true;
    }

    // Keeps Tab, with or without a modifier, from moving the focus from one control to the next.
    private static void KeepTabFromMovingFocus(KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
        {
            e.Handled = true;
        }
    }

    // Whether the focused element stands in another window or in one that has closed, a pop-up of this window's counting as this window.
    private bool IsFocusElsewhere(IInputElement? focused)
    {
        return focused is Visual element && ElementWindow.Of(element) != this;
    }

    // Whether the focused element is the field a press last took the focus out of to nothing.
    private bool IsFieldDroppedByPress(IInputElement? focused)
    {
        return focused is TextBox field && field == _fieldDroppedByPress;
    }

    // Stops keeping the dropped field unfocused once the focus goes anywhere while the window is the active one, which is never the window's own restore.
    private void ForgetDroppedFieldWhileActive()
    {
        if (IsActive)
        {
            _fieldDroppedByPress = null;
        }
    }

    // Takes the focus out of a field at a left or right press anywhere else in the window, before anything the press lands on acts: to the first element
    // up from the one pressed that can hold the focus, or to nothing where none can, the typing the field saves being an undo step apart from the press's.
    private void TakeFocusOutOfFieldOnPressOutside(PointerPressedEventArgs e)
    {
        if (FocusManager?.GetFocusedElement() is not TextBox field || e.Source is not Visual pressed || pressed.GetVisualRoot() != this)
        {
            return;
        }

        if (!PointerButtons.IsLeftOrRightHeld(e.GetCurrentPoint(this).Properties) || pressed.FindAncestorOfType<TextBox>(includeSelf: true) == field)
        {
            return;
        }

        if (!Presses.FocusFirstFocusableFrom(pressed, e))
        {
            FocusManager.ClearFocus();
            _fieldDroppedByPress = field;
        }

        EditStep.PartPressFromSavedTyping();
    }

    // Asks the question the held-back close could not wait for, and closes again where the answer allows it.
    private async void ConfirmThenClose()
    {
        if (await ConfirmClose())
        {
            Close();
        }
    }
}
