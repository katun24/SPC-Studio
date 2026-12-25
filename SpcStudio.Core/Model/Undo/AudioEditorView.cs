using SpcStudio.Audio;

namespace SpcStudio.Model;

// Where the Audio Editor was looking when a state was recorded: the waveform's zoom and scroll, the channels its selection is on and the run of points
// selected.
public readonly record struct AudioEditorView(double PixelsPerPoint, double LeftmostPoint, ChannelRange SelectedChannels, int SelectionStart, int SelectionEnd);
