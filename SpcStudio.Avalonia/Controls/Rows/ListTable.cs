using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// A list of rows under a line of column headings, a press on a sortable column's heading sorting by it; the headings and every row are laid out on
// one grid, and what a row says, what a press on it does and how the rows are sorted are the window's.
public sealed class ListTable : DockPanel
{
    private const double ColumnGap = Space.Px10;
    private const double LeadingButtonWidth = ListRows.RowHeight;

    private readonly ListFrame _frame = new() { Margin = new Thickness(0, Space.Px4, 0, 0) };
    private ListTableColumn[] _columns = [];
    private bool _hasLeadingButtons;
    private ListSortDirection _sortDirection;

    private readonly Decorator _header = new();

    // The column whose heading shows the sort arrow, or null where none does.
    private int? _sortedColumn;

    // Raised once a press on a sortable column's heading has changed which column the table is sorted by or which way.
    public event Action? SortChanged;

    // Builds the headings and the framed, scrolling list under them.
    public ListTable()
    {
        SetDock(_header, Dock.Top);
        Children.Add(_header);
        Children.Add(_frame);
        _frame.RowsPanel.SizeChanged += (_, _) => StandHeadingsOverRows();
        SizeChanged += (_, _) => StandHeadingsOverRows();
    }

    // What each column says and how wide its widest content is; setting it lays the headings out.
    public ListTableColumn[] Columns
    {
        get
        {
            return _columns;
        }
        set
        {
            _columns = value;
            ShowHeadings();
        }
    }

    // Whether every row carries a button before its first column, a column gap after it, the headings standing in as far over it; setting it lays the
    // headings out.
    public bool HasLeadingButtons
    {
        get
        {
            return _hasLeadingButtons;
        }
        set
        {
            _hasLeadingButtons = value;
            ShowHeadings();
        }
    }

    // The column the table is sorted by, or null where it is sorted by none.
    public int? SortedColumn
    {
        get
        {
            return _sortedColumn;
        }
    }

    // Which way the table is sorted by its sorted column.
    public ListSortDirection SortDirection
    {
        get
        {
            return _sortDirection;
        }
    }

    // The rows under the headings, which the window fills.
    public Avalonia.Controls.Controls Rows
    {
        get
        {
            return _frame.RowsPanel.Children;
        }
    }

    // One list row laid out on the headings' grid, its cells handed back through the array to be written, those of a column as wide as its widest
    // content drawn in tabular figures, with controls standing at its right end in the order given.
    public Border BuildRow(TextBlock[] cells, params Control[] controlsAtRight)
    {
        return BuildRow(cells, [], controlsAtRight);
    }

    // One list row as a plain one is built, with a button a column gap before its first column that keeps its place while hidden, so the cells never move.
    public Border BuildRowWithLeadingButton(TextBlock[] cells, Button leadingButton)
    {
        leadingButton.Margin = new Thickness(0, 0, ColumnGap, 0);
        var row = BuildRow(cells, [leadingButton], []);
        row.Classes.Add(ThemeClasses.ButtonPlacesKept);
        return row;
    }

    // One list row with controls standing before its first column and at its right end, each in the order given.
    private Border BuildRow(TextBlock[] cells, Control[] controlsAtLeft, Control[] controlsAtRight)
    {
        var content = new DockPanel();
        foreach (var control in controlsAtLeft)
        {
            SetDock(control, Dock.Left);
            content.Children.Add(control);
        }

        for (int i = controlsAtRight.Length - 1; i >= 0; i--)
        {
            SetDock(controlsAtRight[i], Dock.Right);
            content.Children.Add(controlsAtRight[i]);
        }

        content.Children.Add(BuildCellGrid(cells));
        for (int i = 0; i < cells.Length; i++)
        {
            if (_columns[i].IsShared)
            {
                continue;
            }

            cells[i].FontFeatures = AppFonts.Tabular;
        }

        return ListRows.Build(content);
    }

    // Takes every row off the list and scrolls it back to its top.
    public void ClearRows()
    {
        Rows.Clear();
        _frame.Scroll.Offset = default;
    }

    // Marks a column's heading with the sort arrow pointing the way the table is sorted, taking it off any other heading.
    public void ShowSort(int column, ListSortDirection direction)
    {
        _sortedColumn = column;
        _sortDirection = direction;
        ShowHeadings();
    }

    // Shows a check mark in a row's cell where a flag is set and nothing where it is not.
    public static void ShowCheck(TextBlock cell, bool isSet)
    {
        ClearCell(cell);
        if (!isSet)
        {
            return;
        }

        cell.Inlines = [CenteredOnLine(IconInTextColorOf(cell, AppIcons.Check))];
    }

    // Empties a row's cell of its text and of any check mark in it.
    public static void ClearCell(TextBlock cell)
    {
        cell.Inlines = null;
        cell.Text = "";
    }

    // Writes a row's texts into its cells in column order, from the first, a column of hex numbers standing each hex digit in a slot of one width.
    public void WriteRow(TextBlock[] cells, params string[] texts)
    {
        for (int column = 0; column < texts.Length; column++)
        {
            if (_columns[column].HasDigitSlots)
            {
                WriteInDigitSlots(cells[column], texts[column]);
                continue;
            }

            cells[column].Text = texts[column];
        }
    }

    // Writes a text into a cell a character at a time, each hex digit centered in a slot of one width so that the digits of every row stand in line.
    private static void WriteInDigitSlots(TextBlock cell, string text)
    {
        cell.Inlines = [.. text.Select(character => CenteredOnLine(new TextBlock
        {
            Text = character.ToString(),
            Width = ListTableColumn.IsSlotted(character) ? ListTableColumn.HexDigitSlotWidth : double.NaN,
            TextAlignment = TextAlignment.Center,
            FontFeatures = AppFonts.Tabular,
        }))];
    }

    // An icon to stand in a cell's line, drawn in whatever color the cell's text is painted.
    private static IconShape IconInTextColorOf(TextBlock cell, Geometry icon)
    {
        return new IconShape
        {
            Data = icon,
            [!Shape.FillProperty] = cell[!TextBlock.ForegroundProperty],
        };
    }

    // A control standing inline in a cell's text, centered on the line rather than on the baseline, which would sit it high in the row.
    private static InlineUIContainer CenteredOnLine(Control control)
    {
        return new InlineUIContainer(control) { BaselineAlignment = BaselineAlignment.Center };
    }

    // Lays the headings out on the columns' grid, stood in by a button's width and a column gap where the rows carry one before their first column.
    private void ShowHeadings()
    {
        var cells = new TextBlock[_columns.Length];
        var row = BuildCellGrid(cells);
        row.Margin = new Thickness(_hasLeadingButtons ? LeadingButtonWidth + ColumnGap : 0, 0, 0, 0);
        for (int i = 0; i < _columns.Length; i++)
        {
            cells[i].Classes.Add(ThemeClasses.ListTableHeading);
            if (_columns[i].IsSortable)
            {
                ShowSortableHeading(cells[i], i);
                continue;
            }

            cells[i].Text = _columns[i].Header;
        }

        _header.Child = row;
    }

    // Writes a sortable column's heading into its cell, with the sort arrow after it where the table is sorted by it, the whole cell sorting the
    // table on a press.
    private void ShowSortableHeading(TextBlock cell, int column)
    {
        cell.Classes.Add(ThemeClasses.SortableHeading);
        cell.HorizontalAlignment = HorizontalAlignment.Stretch;
        cell.Background = Brushes.Transparent;
        cell.Cursor = AppCursors.Hand;
        cell.PointerPressed += (_, e) => OnSortableHeadingPressed(cell, column, e);
        string header = _columns[column].Header;
        if (column != _sortedColumn)
        {
            cell.Text = header;
            return;
        }

        var arrow = IconInTextColorOf(cell, _sortDirection == ListSortDirection.Descending ? AppIcons.MenuDown : AppIcons.MenuUp);
        arrow.Margin = new Thickness(ListTableColumn.SortArrowGap, 0, 0, 0);
        cell.Inlines = [new Run(header), CenteredOnLine(arrow)];
    }

    // Sorts the table by a column on a left press on its heading: the other way where it is sorted by it already, and its first way otherwise.
    private void OnSortableHeadingPressed(TextBlock cell, int column, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed || _columns[column].FirstSortDirection is not { } firstDirection)
        {
            return;
        }

        bool isSortedByColumn = column == _sortedColumn;
        ShowSort(column, isSortedByColumn ? ReversedDirection(_sortDirection) : firstDirection);
        SortChanged?.Invoke();
    }

    // The other way of sorting from a direction.
    private static ListSortDirection ReversedDirection(ListSortDirection direction)
    {
        return direction == ListSortDirection.Descending ? ListSortDirection.Ascending : ListSortDirection.Descending;
    }

    // Stands the headings' line in from the table's two sides as far as the rows' stack is, so each heading is over its column and none is drawn past
    // where the rows are cut off.
    private void StandHeadingsOverRows()
    {
        var rows = _frame.RowsPanel;
        if (rows.TranslatePoint(default, this) is not { } rowsTopLeft)
        {
            return;
        }

        var padding = new Thickness(rowsTopLeft.X, 0, Bounds.Width - rowsTopLeft.X - rows.Bounds.Width, Space.Px4);
        if (_header.Padding != padding)
        {
            _header.Padding = padding;
        }
    }

    // The grid the headings and every row share, one left-aligned cell per column, each cell written into the array: a column taking a share of the
    // room gets it and cuts its text off with a tip, and any other column is its widest content and one gap wide whatever room it is given; held in a
    // frame that cuts off what the room given does not hold.
    private Panel BuildCellGrid(TextBlock[] cells)
    {
        bool isStretched = _columns.Any(column => column.IsShared);
        var grid = new Grid
        {
            Width = isStretched ? double.NaN : _columns.Sum(column => column.ContentWidth + ColumnGap),
            HorizontalAlignment = isStretched ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
        };
        for (int i = 0; i < _columns.Length; i++)
        {
            grid.ColumnDefinitions.Add(ColumnDefinitionOf(_columns[i]));
            var cell = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, ColumnGap, 0),
            };
            if (_columns[i].IsShared)
            {
                CutOffTextTips.CutOffWithTip(cell);
            }

            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
            cells[i] = cell;
        }

        return new Panel { ClipToBounds = true, Children = { grid } };
    }

    // A column's place on the grid: its shares of the room, never narrower than its heading and a gap, or its widest content and a gap.
    private static ColumnDefinition ColumnDefinitionOf(ListTableColumn column)
    {
        double widestWithGap = column.ContentWidth + ColumnGap;
        if (!column.IsShared)
        {
            return new ColumnDefinition(widestWithGap, GridUnitType.Pixel);
        }

        return new ColumnDefinition(column.WidthShare, GridUnitType.Star) { MinWidth = widestWithGap };
    }
}
