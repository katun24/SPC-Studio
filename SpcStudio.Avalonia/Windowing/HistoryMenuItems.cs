using Avalonia.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The Undo and Redo items a window's Edit menu holds at its top, each showing its key, running the window's own undo or redo, and grayed as the menu
// opens where the window's history has no step to take.
public static class HistoryMenuItems
{
    // Puts Undo and Redo at the top of an Edit menu, running the undo and the redo given and grayed by the history given as the menu opens.
    public static void AddToTop(MenuItem editMenu, IUndoSteps history, Action undo, Action redo)
    {
        var undoItem = Item(MenuHeaders.Undo, Shortcuts.Undo, undo);
        var redoItem = Item(MenuHeaders.Redo, Shortcuts.Redo, redo);
        editMenu.Items.Insert(0, redoItem);
        editMenu.Items.Insert(0, undoItem);
        editMenu.SubmenuOpened += (_, _) =>
        {
            undoItem.IsEnabled = history.CanUndo;
            redoItem.IsEnabled = history.CanRedo;
        };
    }

    // A menu item with a header and a key shown beside it, running an action when clicked.
    private static MenuItem Item(string header, string gesture, Action action)
    {
        var item = KeyedMenuItems.Of(header, gesture);
        item.Click += (_, _) => action();
        return item;
    }
}
