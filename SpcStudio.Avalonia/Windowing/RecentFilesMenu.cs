using System.IO;
using Avalonia.Controls;

namespace SpcStudio;

// The Recent Files menu item of a window: its header, the divider above it, the files listed under it and the files loaded again from it.
public static class RecentFilesMenu
{
    // Shows a list of files under a window's Recent Files item now and whenever the list changes, until the window closes, a click loading the file by its path.
    public static void Wire(Window window, MenuItem recentFilesItem, RecentFiles<RecentFile> recentFiles, Func<string, Task> loadFile)
    {
        Wire(window, recentFilesItem, recentFiles, async recentFile =>
        {
            await loadFile(recentFile.Path);
            return true;
        });
    }

    // Shows a list of files under a window's Recent Files item now and whenever the list changes, until the window closes, a click trying to load the file and answering whether it was tried.
    public static void Wire<TFile>(Window window, MenuItem recentFilesItem, RecentFiles<TFile> recentFiles, Func<TFile, Task<bool>> tryLoadFile) where TFile : RecentFile
    {
        void ShowFiles()
        {
            ShowRecentFiles(recentFilesItem, recentFiles, tryLoadFile);
        }

        recentFilesItem.Header = MenuHeaders.RecentFiles;
        AddDividerAbove(recentFilesItem);
        recentFiles.ListChanged += ShowFiles;
        window.Closed += (_, _) => recentFiles.ListChanged -= ShowFiles;
        ShowFiles();
    }

    // Puts a divider above the item in the menu it stands in.
    private static void AddDividerAbove(MenuItem recentFilesItem)
    {
        if (recentFilesItem.Parent is MenuItem menu)
        {
            menu.Items.Insert(menu.Items.IndexOf(recentFilesItem), new Separator());
        }
    }

    // Lists the files under the item, each by its full path, the item greyed out where there are none.
    private static void ShowRecentFiles<TFile>(MenuItem recentFilesItem, RecentFiles<TFile> recentFiles, Func<TFile, Task<bool>> tryLoadFile) where TFile : RecentFile
    {
        recentFilesItem.Items.Clear();
        foreach (var recentFile in recentFiles.FilesNewestFirst)
        {
            var fileItem = new MenuItem { Header = recentFile.Path };
            fileItem.Click += async (_, _) => await LoadAgain(recentFile, recentFiles, tryLoadFile);
            recentFilesItem.Items.Add(fileItem);
        }

        recentFilesItem.IsEnabled = recentFilesItem.Items.Count > 0;
    }

    // Loads a listed file again, and takes it off the list where it turns out to be gone.
    private static async Task LoadAgain<TFile>(TFile recentFile, RecentFiles<TFile> recentFiles, Func<TFile, Task<bool>> tryLoadFile) where TFile : RecentFile
    {
        if (await tryLoadFile(recentFile) && !File.Exists(recentFile.Path))
        {
            recentFiles.Forget(recentFile.Path);
        }
    }
}
