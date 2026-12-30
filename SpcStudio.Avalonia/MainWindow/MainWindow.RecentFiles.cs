namespace SpcStudio;

// The files each window's Recent Files lists, held for the app's whole run, and the File menu's own item.
public partial class MainWindow
{
    private readonly RecentFiles<RecentSongFile> _recentSongFiles = new();
    private readonly RecentFiles<RecentFile> _recentSpcPlayerFiles = new();
    private readonly RecentFiles<RecentFile> _recentSampleEditorFiles = new();
    private readonly RecentFiles<RecentFile> _recentAudioEditorFiles = new();

    // Shows the recent song files under the File menu's Recent Files, a click opening, importing or transcribing the file as its own File menu item does.
    private void WireRecentFiles()
    {
        RecentFilesMenu.Wire(this, RecentFilesItem, _recentSongFiles, songFile => ReplaceSongWithKnownFile(songFile.Kind, songFile.Path));
    }
}
