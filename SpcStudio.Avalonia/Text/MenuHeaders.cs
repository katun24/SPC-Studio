namespace SpcStudio;

// The header of every menu item that more than one window's menus hold, of every menu item a button also shows, and of every menu item whose header
// names what it acts on.
public static class MenuHeaders
{
    public const string ImportSamples = "Import Sample(s)...";
    public const string ExportAllSamples = "Export All Samples...";
    public const string OpenAudioEditor = $"{OpenWord} {WindowTitles.AudioEditor}";
    public const string RecentFiles = "Recent Files";
    public const string Edit = "Edit";
    public const string Undo = "Undo";
    public const string Redo = "Redo";
    public const string Cut = "Cut";
    public const string Copy = "Copy";
    public const string Paste = "Paste";
    public const string PasteMixed = "Paste Mixed";
    public const string Delete = "Delete";
    public const string Trim = "Trim";
    public const string ApplyLoop = "Apply Loop";
    public const string MixToMono = "Mix To Mono";
    private const string OpenWord = "Open";
    private const string CurrentSampleWords = "Current Sample";
    private const string NameQuote = "'";

    // A name in single quotes, as a menu item's header names what it acts on.
    public static string Quoted(string name)
    {
        return NameQuote + name + NameQuote;
    }

    // The Sample Editor's item opening the sample showing in the Audio Editor, naming the sample, or the current sample where none is showing.
    public static string OpenSampleInAudioEditor(string? sampleName)
    {
        string sampleWords = sampleName is null ? CurrentSampleWords : Quoted(sampleName);
        return $"{OpenWord} {sampleWords} In {WindowTitles.AudioEditor}";
    }
}
