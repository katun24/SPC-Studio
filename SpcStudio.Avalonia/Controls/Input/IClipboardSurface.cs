namespace SpcStudio.Controls;

// What a surface does with its selection, the roll and a lane of units alike: the copy, the delete and the cut made of the two, and the duplicate.
public interface IClipboardSurface
{
    // Puts the selection on the clipboard, and answers whether anything was selected.
    bool CopySelected();

    // Takes the selection off the song, and answers whether anything was removed.
    bool DeleteSelected();

    // Puts a copy of the selection down where the selection ends and selects the copy, leaving the clipboard alone, and answers whether anything was selected.
    bool DuplicateSelected();

    // Copies and then deletes a surface's selection, as one edit, and answers whether the song changed.
    static bool CutSelected(IClipboardSurface surface)
    {
        return surface.CopySelected() && surface.DeleteSelected();
    }
}
