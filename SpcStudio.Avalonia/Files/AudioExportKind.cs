using SpcStudio.Export;

namespace SpcStudio;

// What one audio export menu item writes and under which words: the file format, the picker's title, the picker's memory and the failure box's title.
internal sealed record AudioExportKind(AudioFileFormat Format, string Title, string PickerId, FailureTitle FailureTitle)
{
    // The save picker's terms for this export, starting in the folder given.
    public FileExportKind FileExportKindIn(string startFolder)
    {
        return new FileExportKind(Title, Format.DialogFilter, Format.Extension, PickerId, startFolder, FailureTitle);
    }
}
