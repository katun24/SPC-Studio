using System.IO;
using SpcStudio.Import;

namespace SpcStudio.Web;

// Reads the .spc a song's zip on SMWCentral brings, to hear the song before taking it, downloading the zip into memory and unpacking nothing.
public static class SmwcSongPreview
{
    // The first .spc in name order in a song's zip, throwing a failed download as one and refusing a file that is no zip and a zip holding no .spc.
    public static byte[] SpcOf(SmwcApi api, SmwcFile song, CancellationToken cancel)
    {
        byte[] zipBytes = SmwcSongDownload.ToMemory(api, song, cancel);
        return SongZip.FirstSpcIn(zipBytes, Path.GetFileName(Uri.UnescapeDataString(new Uri(song.DownloadUrl).AbsolutePath)));
    }
}
