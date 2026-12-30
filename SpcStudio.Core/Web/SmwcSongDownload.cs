namespace SpcStudio.Web;

// Downloads one song from SMWCentral, by its number into a zip or as found into memory.
public static class SmwcSongDownload
{
    // Downloads the song under a number into a zip, refusing a number that is no song's and throwing a failed download as one.
    public static void ToZip(SmwcApi api, int songNumber, string zipPath, CancellationToken cancel)
    {
        WithFailedDownloadAsOne(() =>
        {
            if (api.SongDetails(songNumber, cancel) is not { } song)
            {
                throw SmwcException.NoSong(songNumber);
            }

            api.Download(song.DownloadUrl, zipPath, cancel);
        }, cancel);
    }

    // Downloads a song's zip into memory, throwing a failed download as one.
    public static byte[] ToMemory(SmwcApi api, SmwcFile song, CancellationToken cancel)
    {
        byte[] zipBytes = [];
        WithFailedDownloadAsOne(() => zipBytes = api.DownloadBytes(song.DownloadUrl, cancel), cancel);
        return zipBytes;
    }

    // Runs a download, throwing any way it fails on the way, a timeout included, as a failed download.
    private static void WithFailedDownloadAsOne(Action download, CancellationToken cancel)
    {
        try
        {
            download();
        }
        catch (Exception ex) when (HttpDownload.IsFailedDownload(ex, cancel))
        {
            throw SmwcException.DownloadFailed(ex);
        }
    }
}
