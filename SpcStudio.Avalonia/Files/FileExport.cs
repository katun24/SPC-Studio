using Avalonia.Controls;

namespace SpcStudio;

// Writing one file to a path the user picks and names in a save picker.
internal static class FileExport
{
    // Asks where to write one file in an export's save picker, offering a name, answering the path or null where the picker was dismissed.
    public static Task<string?> AskPath(Window owner, FileExportKind kind, string suggestedFileName)
    {
        return FilePickers.SaveFile(owner, kind.PickerTitle, kind.Filter, suggestedFileName, kind.Extension, kind.PickerId, kind.StartFolder);
    }

    // Asks where to write one file, offering its own name, and writes it there, saying so only where it could not be written.
    public static async Task WriteOne(Window owner, FileExportKind kind, ExportedFile file)
    {
        string? path = await AskPath(owner, kind, file.FileName);
        if (path is null)
        {
            return;
        }

        await MessageDialog.TryOrSayFailure(owner, () => file.WriteTo(path), kind.FailureTitle);
    }
}
