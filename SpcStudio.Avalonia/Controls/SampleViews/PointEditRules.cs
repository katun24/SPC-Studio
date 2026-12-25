namespace SpcStudio.Controls;

// What the editing items the Sample Editor and the Audio Editor share - Cut, Copy, Paste, Paste Mixed, Delete and Trim - do with the selection, and when
// each has something to act on.
public static class PointEditRules
{
    // Whether an edit puts the selection on the clipboard: Copy and Cut.
    public static bool CopiesSelection(SampleEditKind kind)
    {
        return kind is SampleEditKind.Copy or SampleEditKind.Cut;
    }

    // Whether an edit takes the selection out: Cut and Delete.
    public static bool RemovesSelection(SampleEditKind kind)
    {
        return kind is SampleEditKind.Cut or SampleEditKind.Delete;
    }

    // Where a paste goes in a waveform: over the selection on its channels where points are selected, and at the marker on its channels otherwise,
    // replacing nothing.
    public static PastePlace PastePlaceIn(WaveformView waveform)
    {
        if (waveform.HasSelection)
        {
            return new PastePlace(waveform.SelectedChannels, waveform.SelectionStart, waveform.SelectedPointCount);
        }

        return new PastePlace(waveform.MarkerChannels, waveform.MarkerPoint, 0);
    }

    // Whether one of the shared editing items has something to act on in a waveform: points copied for a paste, a selection short of the whole audio for
    // a trim, and points selected for the rest.
    public static bool HasSomethingToActOn(SampleEditKind kind, WaveformView waveform)
    {
        return kind switch
        {
            SampleEditKind.Paste or SampleEditKind.PasteMixed => WaveformClipboard.HasPoints,
            SampleEditKind.Trim => waveform.HasSelection && waveform.SelectedPointCount < waveform.PointCount,
            _ => waveform.HasSelection,
        };
    }
}
