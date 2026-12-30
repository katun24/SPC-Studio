namespace SpcStudio.Web;

// Finds songs on SMWCentral for a typed text: the one song a song number or a song page's address names, or the songs whose names hold the text.
public static class SmwcSongSearch
{
    private const int OnlyPage = 1;

    // One page of the songs a typed text finds in an order, a number or an address finding its song or none on a page of its own, any failure but a
    // cancel thrown as SMWCentral not reached.
    public static SmwcListingPage Page(SmwcApi api, string typedText, SmwcSongOrder order, int page, CancellationToken cancel)
    {
        try
        {
            if (!SmwcSongReference.TryReadNumber(typedText, out int songNumber))
            {
                return api.SongSearchPage(typedText.Trim(), order, page, cancel);
            }

            List<SmwcFile> found = api.SongDetails(songNumber, cancel) is { } song ? [song] : [];
            return new SmwcListingPage(OnlyPage, found, found.Count);
        }
        catch (Exception ex) when (!cancel.IsCancellationRequested)
        {
            throw SmwcException.Unreachable(ex);
        }
    }
}
