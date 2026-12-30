namespace SpcStudio;

// One file the main window's Recent Files lists: its full path and what it becomes the song by.
public sealed record RecentSongFile(string Path, SongSourceKind Kind) : RecentFile(Path);
