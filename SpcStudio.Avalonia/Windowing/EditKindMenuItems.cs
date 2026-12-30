using Avalonia.Controls;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The editing items both waveform windows' Edit menus hold under a divider, and the wiring of every menu item that asks for a waveform edit: run by a
// click and grayed as its menu opens where the window has nothing for it to act on.
public static class EditKindMenuItems
{
    private static readonly (string Header, string? Shortcut, SampleEditKind Kind)[] PointEdits =
    [
        (MenuHeaders.Cut, Shortcuts.Cut, SampleEditKind.Cut),
        (MenuHeaders.Copy, Shortcuts.Copy, SampleEditKind.Copy),
        (MenuHeaders.Paste, Shortcuts.Paste, SampleEditKind.Paste),
        (MenuHeaders.PasteMixed, null, SampleEditKind.PasteMixed),
        (MenuHeaders.Delete, Shortcuts.Delete, SampleEditKind.Delete),
        (MenuHeaders.Trim, null, SampleEditKind.Trim),
    ];

    // Fills the top of a waveform window's Edit menu - Undo and Redo over the window's history, then a divider and Cut, Copy, Paste, Paste Mixed, Delete
    // and Trim - and wires every item of the menu that carries an edit to the window's own rule and action.
    public static void FillWaveformEditMenu(MenuItem editMenu, IUndoSteps history, Action undo, Action redo, Func<SampleEditKind, bool> canApply,
        Action<SampleEditKind> apply)
    {
        AddPointEditsToTop(editMenu);
        HistoryMenuItems.AddToTop(editMenu, history, undo, redo);
        Wire(editMenu, canApply, apply);
    }

    // Puts a divider and Cut, Copy, Paste, Paste Mixed, Delete and Trim at the top of an Edit menu, each carrying the edit it asks for.
    private static void AddPointEditsToTop(MenuItem editMenu)
    {
        editMenu.Items.Insert(0, new Separator());
        for (int i = 0; i < PointEdits.Length; i++)
        {
            var (header, shortcut, kind) = PointEdits[i];
            var item = KeyedMenuItems.Of(header, shortcut);
            item.Tag = kind;
            editMenu.Items.Insert(i + 1, item);
        }
    }

    // Has every item of a menu that carries an edit run it when clicked, and be grayed as the menu opens where the window cannot apply it.
    public static void Wire(MenuItem menu, Func<SampleEditKind, bool> canApply, Action<SampleEditKind> apply)
    {
        foreach (var (item, kind) in ItemsCarryingEdits(menu))
        {
            item.Click += (_, _) => apply(kind);
        }

        menu.SubmenuOpened += (_, _) =>
        {
            foreach (var (item, kind) in ItemsCarryingEdits(menu))
            {
                item.IsEnabled = canApply(kind);
            }
        };
    }

    // Each item of a menu that carries an edit, with the edit it carries.
    private static IEnumerable<(MenuItem Item, SampleEditKind Kind)> ItemsCarryingEdits(MenuItem menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (item.Tag is SampleEditKind kind)
            {
                yield return (item, kind);
            }
        }
    }
}
