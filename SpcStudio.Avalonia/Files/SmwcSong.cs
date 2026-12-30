using Avalonia.Controls;
using SpcStudio.Import;
using SpcStudio.Model;
using SpcStudio.Web;

namespace SpcStudio;

// A song taken from SMWCentral by its number, downloaded and unpacked into the install, which Import From SMWCentral, the song list's Add From SMWCentral
// and the extract and add items share.
public static class SmwcSong
{
    public const int StageCount = DownloadStageCount + MmlOrZip.ZipStageCount;
    private const int DownloadStageCount = 1;
    private const string SongDownloadedStage = "song downloaded";

    // Downloads a song into a zip and unpacks it into the install, asking in a box over a window before overwriting samples and failing as an unpacking once the
    // download is done, and answers the .txt it put there; the zip and the working folder it was put in are deleted either way.
    public static string MmlPathOf(int songNumber, string? amkRoot, Window owner, EqualStepsProgress steps, Action<FailureTitle> setFailureTitle, CancellationToken cancel)
    {
        Directory.CreateDirectory(AppPaths.WorkingDirectory);
        string zipPath = Path.Combine(AppPaths.WorkingDirectory, songNumber + SongZip.Extension);
        try
        {
            SmwcSongDownload.ToZip(new SmwcApi(AppConnection.Http), songNumber, zipPath, cancel);
            steps.Report(SongDownloadedStage, DownloadStageCount, DownloadStageCount);
            setFailureTitle(WindowTitles.Failures.FailedToExtractSong);
            return MmlOrZip.MmlPathOf(zipPath, amkRoot, owner, steps.Report, cancel);
        }
        finally
        {
            File.Delete(zipPath);
            EmptyFolders.DeleteWhereEmpty(AppPaths.WorkingDirectory);
        }
    }
}
