using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using SpcStudio.Audio;
using SpcStudio.Controls;
using SpcStudio.Import;
using SpcStudio.Model;
using SpcStudio.Theme;
using SpcStudio.Web;

namespace SpcStudio;

// The box that finds a song on SMWCentral: a field searched on Enter or the search button, the songs found in a table a page at a time with buttons
// for the pages around the one shown, sorted by the Name, Date or Duration heading pressed, a play button on each row that plays one song's .spc at a
// time, and a confirming button, or a double-click on a row, that answers the selected song's number; the play key plays or stops the selected row's
// song as its button does, or stops the song playing where no row is selected.
public partial class SmwcSongDialog : DialogWindow
{
    public const double OpeningWidth = 1000;
    private const int FirstPage = 1;
    private const int MostPageButtons = 3;
    private const double PageNumberButtonWidth = 40;
    private const double NameShare = 2;
    private const double AuthorShare = 1;
    private const string NameHeading = "Name";
    private const string AuthorHeading = "Author";
    private const string DateHeading = "Date";
    private const string SizeHeading = "Size";
    private const string DurationHeading = "Duration";
    private const string SamplesHeading = "Samples";
    private const string LongestDuration = "99:59";

    // The fields SMWCentral orders the songs found by, under the heading of the column showing each, and the way a press on that heading first orders them.
    private static readonly Dictionary<string, SmwcSongOrder> FirstOrderByHeading = new()
    {
        [NameHeading] = new(SmwcSortField.Name, ListSortDirection.Ascending),
        [DateHeading] = new(SmwcSortField.Date, ListSortDirection.Descending),
        [DurationHeading] = new(SmwcSortField.Duration, ListSortDirection.Descending),
    };

    private readonly SmwcApi _api = new(AppConnection.Http);
    private readonly CancellationTokenSource _closing = new();
    private readonly Dictionary<int, SmwcListingPage> _foundPagesByNumber = [];
    private string _searchedText = "";
    private Border? _selectedRow;
    private FoundSong? _selectedSong;
    private bool _isPlayKeyHeld;
    private SpcEngine? _previewEngine;
    private CancellationTokenSource? _previewLoading;
    private int? _previewSongNumber;
    private Button? _previewButton;

    // The order SMWCentral is asked to list the songs found in, the newest first until a heading is pressed.
    private SmwcSongOrder _order = FirstOrderByHeading[DateHeading];

    // The table's columns: the name taking twice the author's share of the width the others leave, and the date, the size, the duration and the
    // samples each as wide as its widest value, those SMWCentral can order by sorting the table.
    private static readonly ListTableColumn[] ResultColumns = WithSortableHeadings(
    [
        ListTableColumn.OfShare(NameHeading, NameShare),
        ListTableColumn.OfShare(AuthorHeading, AuthorShare),
        ListTableColumn.OfTexts(DateHeading, [SmwcDate.DayTextOf(0)]),
        ListTableColumn.OfNumbers(SizeHeading, SmwcFile.LargestInsertSize),
        ListTableColumn.OfTexts(DurationHeading, [LongestDuration]),
        ListTableColumn.OfTexts(SamplesHeading, SmwcFile.ShownSampleAmounts),
    ]);

    // Builds the box at its opening width and as tall as its contents, resizable, with nothing under the field and the confirming button greyed.
    public SmwcSongDialog()
    {
        InitializeComponent();
        SizeToContent = SizeToContent.Height;
        CanResize = true;
        Opened += (_, _) => FitHeightToTable();
        ResultTable.Columns = ResultColumns;
        ResultTable.HasLeadingButtons = true;
        ShowOrderInTable();
        ResultTable.SortChanged += OnSortChanged;
        SearchField.KeyDown += OnFieldKeyDown;
        ShowConfirmEnabled();
    }

    // Shows the box over a window under a title, its confirming button saying given words, and answers the number of the song selected, or null where
    // it was cancelled.
    public static Task<int?> Show(Window owner, string title, string confirmText)
    {
        var dialog = new SmwcSongDialog();
        dialog.ShowTitle(title, null);
        dialog.ButtonRow.ConfirmText = confirmText;
        dialog.Opened += (_, _) => FieldInput.FocusField(dialog.SearchField);
        return dialog.ShowDialog<int?>(owner);
    }

    // Stops a request still running and the song playing once the box is closed.
    protected override void OnClosed(EventArgs e)
    {
        _closing.Cancel();
        StopPreview();
        base.OnClosed(e);
    }

    // The columns given, those whose heading SMWCentral can order by made sortable, first in the way a press on the heading first orders them.
    private static ListTableColumn[] WithSortableHeadings(ListTableColumn[] columns)
    {
        return [.. columns.Select(column => FirstOrderOf(column) is { } firstOrder ? column.SortableFrom(firstOrder.Direction) : column)];
    }

    // The order a press on a column's heading first asks SMWCentral for, or null where SMWCentral cannot order by the column.
    private static SmwcSongOrder? FirstOrderOf(ListTableColumn column)
    {
        return FirstOrderByHeading.TryGetValue(column.Header, out var firstOrder) ? firstOrder : null;
    }

    // Marks the heading of the column the songs found are ordered by with the way they are.
    private void ShowOrderInTable()
    {
        int orderedColumn = Array.FindIndex(ResultColumns, column => FirstOrderOf(column)?.Field == _order.Field);
        ResultTable.ShowSort(orderedColumn, _order.Direction);
    }

    // Asks for the first page of what the text searched for finds in the order the table is now sorted in, forgetting the pages of the order before.
    private async void OnSortChanged()
    {
        if (ResultTable.SortedColumn is not { } column || FirstOrderOf(ResultColumns[column]) is not { } firstOrder)
        {
            return;
        }

        _order = firstOrder with { Direction = ResultTable.SortDirection };
        _foundPagesByNumber.Clear();
        await ShowPage(FirstPage);
    }

    // The authors of a song as a sentence lists them.
    private static string AuthorsOf(SmwcFile song)
    {
        return SentenceList.Of(song.Authors.Select(author => author.Name).OfType<string>());
    }

    // Searches for what the field holds on Enter, which then presses nothing else.
    private async void OnFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        await StartSearch();
    }

    // Searches for what the field holds.
    private async void OnSearchClick(object? sender, RoutedEventArgs e)
    {
        await StartSearch();
    }

    // Shows the first page of what the field holds finds, keeping the text for the page buttons and forgetting the pages another text found.
    private Task StartSearch()
    {
        string typedText = SearchField.Text ?? "";
        if (typedText != _searchedText)
        {
            _foundPagesByNumber.Clear();
            _searchedText = typedText;
        }

        return ShowPage(FirstPage);
    }

    // Shows a page of what the text searched for finds, from what it found before where it has shown that page already.
    private async Task ShowPage(int page)
    {
        if (_foundPagesByNumber.TryGetValue(page, out var foundBefore))
        {
            ShowResults(foundBefore, page);
            return;
        }

        await FetchAndShowPage(page);
    }

    // Asks SMWCentral for a page of what the text searched for finds and shows it, taking the selection off at once, greying the field, the buttons
    // and the table while it is asked for and saying where SMWCentral failed.
    private async Task FetchAndShowPage(int page)
    {
        bool hadFieldFocus = SearchField.IsFocused;
        SelectRow(null, null);
        ShowSearching(true);
        try
        {
            var found = await Task.Run(() => SmwcSongSearch.Page(_api, _searchedText, _order, page, _closing.Token));
            _foundPagesByNumber[page] = found;
            ShowResults(found, page);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return;
        }
        catch (SmwcException ex)
        {
            await MessageDialog.Show(this, ex.Message, WindowTitles.Failures.FailedToReachSmwc);
        }

        ShowSearching(false);
        if (hadFieldFocus)
        {
            FieldInput.FocusField(SearchField);
        }
    }

    // Greys the field, the search button, the page buttons and the table while a request runs, or gives them back.
    private void ShowSearching(bool isSearching)
    {
        SearchField.IsEnabled = !isSearching;
        SearchButton.IsEnabled = !isSearching;
        PageButtons.IsEnabled = !isSearching;
        ResultTable.IsEnabled = !isSearching;
    }

    // Shows the songs of a page in the table, hidden where there are none, with nothing selected but a song found alone, how many were found and the
    // page buttons around it, the row of the song playing showing its stop button.
    private void ShowResults(SmwcListingPage found, int page)
    {
        SelectRow(null, null);
        ResultTable.ClearRows();
        foreach (var song in found.Data)
        {
            var playButton = RowIconButton.Build(AppIcons.Play);
            playButton.Click += async (_, _) => await TogglePreview(song, playButton);
            var cells = new TextBlock[ResultColumns.Length];
            var row = ResultTable.BuildRowWithLeadingButton(cells, playButton);
            ResultTable.WriteRow(cells, song.Name, AuthorsOf(song), song.ModeratedAt is { } moderatedAt ? SmwcDate.DayTextOf(moderatedAt) : "",
                song.InsertSizeBytes?.ToString() ?? "", song.Duration ?? "", song.ShownSamples ?? "");
            var foundSong = new FoundSong(song, playButton);
            row.PointerPressed += (_, e) => SelectOnLeftPress(row, foundSong, e);
            ListRows.OnDoubleClickOutsideControls(row, ConfirmSelection);
            if (song.Id == _previewSongNumber)
            {
                MakePreviewButton(playButton);
            }
            else
            {
                ShowStoppedPreviewButton(playButton);
            }

            ResultTable.Rows.Add(row);
            if (found.Total == 1)
            {
                SelectRow(row, foundSong);
            }
        }

        ResultTable.IsVisible = found.Data.Count > 0;
        ResultCount.Text = CountedNoun.Of(found.Total, CountedNoun.ResultNoun);
        ShowPageButtons(page, found.LastPage);
        FitHeightToTable();
    }

    // Makes the box as tall as its contents with the whole table shown, up to the Song List's opening height, and lets it be dragged taller only
    // while the table scrolls, up to where it would not; a height dragged to is kept where the table still allows it.
    private void FitHeightToTable()
    {
        if (Content is not Control body)
        {
            return;
        }

        UpdateLayout();
        body.Measure(new Size(ClientSize.Width, double.PositiveInfinity));
        double wholeTableHeight = body.DesiredSize.Height;
        double leastHeight = Math.Min(wholeTableHeight, SongListWindow.OpeningHeight);
        double oldHeight = ClientSize.Height;
        double newHeight = Math.Clamp(oldHeight, leastHeight, wholeTableHeight);
        SizeToContent = SizeToContent.Manual;
        MinHeight = leastHeight;
        MaxHeight = wholeTableHeight;
        Height = newHeight;
        KeepMiddleOnScreen(oldHeight, newHeight);
    }

    // Moves the box up or down by half of what its height changed by, so it grows and shrinks around its middle, but no further than keeps all of it
    // on its screen.
    private void KeepMiddleOnScreen(double oldHeight, double newHeight)
    {
        if (newHeight == oldHeight)
        {
            return;
        }

        double scaling = DesktopScaling;
        int top = Position.Y - (int)Math.Round((newHeight - oldHeight) / 2 * scaling);
        if (Screens.ScreenFromWindow(this) is { } screen)
        {
            double titleBarHeight = (FrameSize?.Height ?? oldHeight) - oldHeight;
            int frameHeight = (int)Math.Ceiling((newHeight + titleBarHeight) * scaling);
            var area = screen.WorkingArea;
            top = Math.Clamp(top, area.Y, Math.Max(area.Y, area.Bottom - frameHeight));
        }

        Position = new PixelPoint(Position.X, top);
    }

    // Selects a row with its song on a left press on it.
    private void SelectOnLeftPress(Border row, FoundSong foundSong, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
        {
            return;
        }

        SelectRow(row, foundSong);
    }

    // Marks a row as the one selected with its song, or none where given none, enabling the confirming button exactly while one is.
    private void SelectRow(Border? row, FoundSong? foundSong)
    {
        _selectedRow = ListRows.MoveSelectedMark(_selectedRow, row);
        _selectedSong = foundSong;
        ShowConfirmEnabled();
    }

    // Enables the confirming button exactly while a song is selected.
    private void ShowConfirmEnabled()
    {
        ButtonRow.IsConfirmEnabled = _selectedSong is not null;
    }

    // Shows '<', the numbers of up to three pages with the one shown in the middle where it can be, and '>', or nothing where the results fit on one page.
    private void ShowPageButtons(int page, int lastPage)
    {
        PageButtons.Children.Clear();
        PageButtons.IsVisible = lastPage > FirstPage;
        if (!PageButtons.IsVisible)
        {
            return;
        }

        int firstShown = Math.Clamp(page - MostPageButtons / 2, FirstPage, Math.Max(FirstPage, lastPage - MostPageButtons + 1));
        int lastShown = Math.Min(lastPage, firstShown + MostPageButtons - 1);
        AddPageButton(ArrowButton(AppIcons.ArrowLeft, Tooltips.PreviousPage), page - 1, page > FirstPage);
        for (int shown = firstShown; shown <= lastShown; shown++)
        {
            var numberButton = new Button { Content = shown.ToString(), Width = PageNumberButtonWidth, Classes = { ThemeClasses.TextButton } };
            numberButton.Classes.Set(ThemeClasses.Selected, shown == page);
            numberButton.IsHitTestVisible = shown != page;
            AddPageButton(numberButton, shown, true);
        }

        AddPageButton(ArrowButton(AppIcons.ArrowRight, Tooltips.NextPage), page + 1, page < lastPage);
    }

    // A square page button showing an arrow, with its tooltip.
    private static Button ArrowButton(Geometry arrow, string tooltip)
    {
        var button = new Button { Content = new IconShape { Data = arrow }, Classes = { ThemeClasses.SquareIcon } };
        ToolTip.SetTip(button, tooltip);
        return button;
    }

    // Adds a page button that shows a page when pressed, greyed where it cannot be pressed.
    private void AddPageButton(Button button, int targetPage, bool isEnabled)
    {
        button.IsEnabled = isEnabled;
        button.Click += async (_, _) => await ShowPage(targetPage);
        PageButtons.Children.Add(button);
    }

    // Stops the song playing where a row's play button is its own, and otherwise plays the row's song in its place.
    private async Task TogglePreview(SmwcFile song, Button playButton)
    {
        bool isSongPlaying = song.Id == _previewSongNumber;
        StopPreview();
        if (isSongPlaying)
        {
            return;
        }

        await StartPreview(song, playButton);
    }

    // Downloads a song's .spc and plays it, its row's button showing the hourglass from the press on and stop once the song plays, saying where the
    // download or the playing fails and nothing where it is stopped first.
    private async Task StartPreview(SmwcFile song, Button playButton)
    {
        var loading = new CancellationTokenSource();
        _previewLoading = loading;
        _previewSongNumber = song.Id;
        MakePreviewButton(playButton);
        try
        {
            byte[] spc = await Task.Run(() => SmwcSongPreview.SpcOf(_api, song, loading.Token));
            if (loading.IsCancellationRequested)
            {
                return;
            }

            _previewEngine = new SpcEngine(new MiniAudioOutput(), spc);
            _previewEngine.Play();
            if (_previewButton is not null)
            {
                ShowRunningPreviewButton(_previewButton);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SmwcException or SongZipException or InvalidOperationException or DllNotFoundException)
        {
            if (loading.IsCancellationRequested)
            {
                return;
            }

            StopPreview();
            await MessageDialog.Show(this, ex.Message, ex is SmwcException ? WindowTitles.Failures.FailedToReachSmwc : WindowTitles.Failures.FailedToPlaySong);
        }
    }

    // Stops the song playing or downloading, if any, and turns its row's button back to play.
    private void StopPreview()
    {
        _previewLoading?.Cancel();
        _previewLoading = null;
        _previewEngine?.Dispose();
        _previewEngine = null;
        _previewSongNumber = null;
        if (_previewButton is not null)
        {
            ShowStoppedPreviewButton(_previewButton);
        }

        _previewButton = null;
    }

    // Makes a row's button the one of the song being played and shows it so.
    private void MakePreviewButton(Button button)
    {
        _previewButton = button;
        ShowRunningPreviewButton(button);
    }

    // Shows a row's button as the button of the song being played, kept in sight: the hourglass while the song downloads and stop once it plays.
    private void ShowRunningPreviewButton(Button button)
    {
        RowIconButton.ShowIcon(button, _previewEngine is null ? AppIcons.TimerSand : AppIcons.Stop);
        ToolTip.SetTip(button, Tooltips.StopSong);
        button.Classes.Set(ThemeClasses.Lit, true);
    }

    // Shows a row's button as its play button.
    private static void ShowStoppedPreviewButton(Button button)
    {
        RowIconButton.ShowIcon(button, AppIcons.Play);
        ToolTip.SetTip(button, Tooltips.PlaySongWithoutShortcut);
        button.Classes.Set(ThemeClasses.Lit, false);
    }

    // Answers the selected song on the confirming button's click.
    private void OnConfirmClick(object? sender, RoutedEventArgs e)
    {
        ConfirmSelection();
    }

    // Closes the box answering the selected song's number, where a song is selected.
    private void ConfirmSelection()
    {
        if (_selectedSong is not { } selected)
        {
            return;
        }

        Close(selected.Song.Id);
    }

    // Plays or stops the selected row's song on the play key as its button does, or stops the song playing where no row is selected, ahead of whatever
    // has the focus but a field that takes the key as a character, and once for as long as the key is held.
    protected override void HandleWindowKeyDown(KeyEventArgs e)
    {
        if (!WindowKeys.IsPlayKey(e, FocusManager?.GetFocusedElement()))
        {
            return;
        }

        e.Handled = true;
        if (_isPlayKeyHeld)
        {
            return;
        }

        _isPlayKeyHeld = true;
        OnPlayKeyPressed();
    }

    // Lets the play key act again once it comes up.
    protected override void HandleWindowKeyUp(KeyEventArgs e)
    {
        if (!Shortcuts.IsKeyOf(e, Shortcuts.Play))
        {
            return;
        }

        _isPlayKeyHeld = false;
    }

    // Plays or stops the selected row's song as its button does, or stops the song playing where no row is selected.
    private async void OnPlayKeyPressed()
    {
        if (_selectedSong is not { } selected)
        {
            StopPreview();
            return;
        }

        await TogglePreview(selected.Song, selected.PlayButton);
    }

    // A song the search found, with its row's play button.
    private sealed record FoundSong(SmwcFile Song, Button PlayButton);
}
