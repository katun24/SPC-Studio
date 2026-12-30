using Avalonia.Controls;
using SpcStudio.Controls;
using SpcStudio.Model;

namespace SpcStudio;

// The Instrument Picker's search: the field above the tree showing only the instruments whose names hold its text and the folders holding one, every
// folder it shows standing open, and the icon in the field while it is empty and unfocused.
public partial class InstrumentPickerWindow
{
    // The folders shut by their arrow while a search is shown, forgotten when the field is emptied.
    private readonly HashSet<string> _folderKeysShutForSearch = [];

    // The text the tree is searched for: the field's own, spaces at its end left off.
    private string SearchText
    {
        get
        {
            return (SearchField.Text ?? string.Empty).TrimEnd();
        }
    }

    // Whether the field holds a search, which it does where any text is left once the spaces at its end are.
    private bool IsSearching
    {
        get
        {
            return SearchText.Length > 0;
        }
    }

    // Hangs the search and the icon on the field.
    private void WireSearchField()
    {
        SearchField.TextChanged += (_, _) => OnSearchTextChanged();
        SearchField.GotFocus += (_, _) => ShowSearchIcon();
        SearchField.LostFocus += (_, _) => ShowSearchIcon();
    }

    // Shows the tree as the field now asks, forgetting the folders shut during a search once the field is emptied, and drops a selection that is out of sight then.
    private void OnSearchTextChanged()
    {
        ShowSearchIcon();
        if (!IsSearching)
        {
            _folderKeysShutForSearch.Clear();
        }

        ShowFoldsAndSearch();
        DeselectIfOutOfSight();
    }

    // Shows the icon in the field while it is empty and has no focus, and hides it otherwise.
    private void ShowSearchIcon()
    {
        SearchIcon.IsVisible = !SearchField.IsFocused && string.IsNullOrEmpty(SearchField.Text);
    }

    // Empties the field, showing the whole tree.
    private void ClearSearch()
    {
        SearchField.Text = string.Empty;
    }

    // Whether a folder stands open: during a search, unless its arrow shut it then, and otherwise where the song's set holds it.
    private bool IsShownOpen(string folderKey)
    {
        if (IsSearching)
        {
            return !_folderKeysShutForSearch.Contains(folderKey);
        }

        return _openFolderKeys.Contains(folderKey);
    }

    // The set of folders a press on a folder's arrow writes into: the ones shut during a search while there is one, the song's open set otherwise.
    private HashSet<string> FolderKeysToggledByArrow()
    {
        return IsSearching ? _folderKeysShutForSearch : _openFolderKeys;
    }

    // Folds every folder as it stands, shows only the rows the search leaves and loads the instruments that come into sight.
    private void ShowFoldsAndSearch()
    {
        foreach (var (key, folder) in _foldersByKey)
        {
            ShowFold(folder, IsShownOpen(key));
        }

        ShowSearchMatches(TreeList.RowsPanel, isInsideMatchingFolder: false);
        LoadShownInstruments();
    }

    // Shows each row in a panel that the search leaves and hides the rest, answering whether an instrument is among those shown: an instrument whose
    // name holds the search or that stands in a folder whose name does, and a folder holding such an instrument, every folder showing while there is
    // no search.
    private bool ShowSearchMatches(Panel rows, bool isInsideMatchingFolder)
    {
        bool isShowingInstrument = false;
        foreach (var row in rows.Children.OfType<Border>())
        {
            if (!_entriesByRow.TryGetValue(row, out var entry))
            {
                continue;
            }

            bool isMatch = isInsideMatchingFolder || IsSearchMatch(entry);
            bool isHoldingShownInstrument = entry.IsFolder ? ShowSearchMatches(_foldersByKey[FolderKeyOf(entry.Path)].ContentRows, isMatch) : isMatch;
            row.IsVisible = isHoldingShownInstrument || (entry.IsFolder && !IsSearching);
            isShowingInstrument |= isHoldingShownInstrument;
        }

        return isShowingInstrument;
    }

    // Whether an instrument's or a folder's name holds the search, whatever the case of either.
    private bool IsSearchMatch(InstrumentLibraryEntry entry)
    {
        return InstrumentLibrary.NameOf(entry.Path, entry.IsFolder).Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    // Takes the selection off a row the search hides or a shut folder holds.
    private void DeselectIfOutOfSight()
    {
        if (_selectedRow is null || IsInSight(_selectedRow))
        {
            return;
        }

        Deselect();
    }
}
