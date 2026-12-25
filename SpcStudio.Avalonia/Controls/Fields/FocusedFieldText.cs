using Avalonia.Controls;
using Avalonia.Input;

namespace SpcStudio.Controls;

// The field that took the focus last and the text it held as it took it, which an undo puts back in a text field typed into since, the whole of the
// typing going as one step.
public static class FocusedFieldText
{
    private static TextBox? _focusedField;
    private static string? _textWhenFocused;

    // Remembers every field's text as it takes the focus, in every window.
    public static void RememberEveryField()
    {
        InputElement.GotFocusEvent.AddClassHandler<TextBox>((box, _) => Remember(box));
    }

    // Remembers a field as the one with the focus and the text it holds now, turning a text field's own undo off, which takes back a character at a time.
    public static void Remember(TextBox box)
    {
        _focusedField = box;
        _textWhenFocused = box.Text;
        if (FieldInput.IsTextField(box))
        {
            box.IsUndoEnabled = false;
        }
    }

    // Whether a field is the one that took the focus last and still holds the text it held then.
    public static bool IsUnchanged(TextBox box)
    {
        return box == _focusedField && box.Text == _textWhenFocused;
    }

    // Takes back everything typed into the text field with the focus since it took it, a rename field dropping its rename, answering whether anything was.
    public static bool TryEraseTyping(IInputElement? focused)
    {
        if (focused is not TextBox box || box != _focusedField || !FieldInput.IsTextField(box) || IsUnchanged(box))
        {
            return false;
        }

        if (!RenameField.TryDrop(box))
        {
            FieldInput.WriteText(box, _textWhenFocused ?? "");
        }

        return true;
    }
}
