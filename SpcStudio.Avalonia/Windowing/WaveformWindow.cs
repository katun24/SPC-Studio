using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SpcStudio.Controls;
using SpcStudio.Theme;

namespace SpcStudio;

// A window around a waveform that keeps the waveform at the height its window was last dragged to: whatever the controls around it gain or lose is
// added to or taken from the window, and the window can be made no lower than leaves the waveform its least height.
public abstract class WaveformWindow : StandaloneWindow
{
    protected const double OneChannelWaveformHeight = 300;
    private const double LeastWaveformHeight = 200;

    public static readonly Thickness ContentMargin = new(Space.Px8, Space.Px8, Space.Px8, Space.Px6);
    public static readonly Thickness GapAboveTransport = new(0, Space.Px6, 0, 0);
    public static readonly Thickness ContentMarginAboveTransportBar = new(ContentMargin.Left, ContentMargin.Top, ContentMargin.Right, 0);
    private WaveformFrame? _keptWaveFrame;
    private double _clientHeightAtLastWaveLayout;
    private double _openingWaveformHeight = OneChannelWaveformHeight;

    // Gives the window the width it opens at and the narrowest width it can be made.
    protected WaveformWindow(double openingWidth, double leastWidth)
    {
        Width = openingWidth;
        MinWidth = leastWidth;
    }

    // Has the window keep a waveform's height from here on.
    protected void KeepWaveformHeight(WaveformFrame waveFrame)
    {
        _keptWaveFrame = waveFrame;
        waveFrame.SizeChanged += OnKeptWaveFrameResized;
    }

    // Makes the waveform a height: the height it opens at while the window is not yet shown, and afterwards by growing or shrinking the window by the
    // difference.
    protected void SetWaveformHeight(double waveHeight)
    {
        if (!IsVisible)
        {
            _openingWaveformHeight = waveHeight;
            return;
        }

        if (_keptWaveFrame is null)
        {
            return;
        }

        GrowWindowBy(waveHeight - _keptWaveFrame.Bounds.Height);
    }

    // Takes the keys a waveform window answers ahead of whatever has the focus: undo's and redo's, the play keys and the waveform's own, Ctrl with Home,
    // End or an arrow key moving what the window gives it to a point, where it gives it anything.
    protected void TakeWaveformWindowKey(KeyEventArgs e, WavePreviewTransport wavePreview, WaveformFrame waveFrame, Action undo, Action redo, Action<int>? controlMove)
    {
        var focused = FocusManager?.GetFocusedElement();
        if (WindowKeys.StepHistory(e, focused, undo, redo) || wavePreview.TryTakeKey(e, focused))
        {
            return;
        }

        waveFrame.TryTakeKey(e, focused, controlMove);
    }

    // Makes the window as tall as its content needs with the waveform at its opening height.
    protected override void FitBeforeShowing()
    {
        if (_keptWaveFrame is null || Content is not Control content)
        {
            return;
        }

        _keptWaveFrame.Height = _openingWaveformHeight;
        content.Measure(new Size(Width, double.PositiveInfinity));
        _keptWaveFrame.Height = double.NaN;
        Height = content.DesiredSize.Height;
        KeepLeastWaveformHeight(Height, _openingWaveformHeight);
    }

    // Gives the window whatever height the waveform gained or lost while the window kept its own, and moves the window's least height with what stands
    // around the waveform.
    private void OnKeptWaveFrameResized(object? sender, SizeChangedEventArgs e)
    {
        if (!e.HeightChanged)
        {
            return;
        }

        double clientHeight = ClientSize.Height;
        double waveGrowth = e.NewSize.Height - e.PreviousSize.Height;
        double windowGrowth = clientHeight - _clientHeightAtLastWaveLayout;
        _clientHeightAtLastWaveLayout = clientHeight;
        if (e.PreviousSize.Height != 0 && waveGrowth != windowGrowth)
        {
            GrowWindowBy(windowGrowth - waveGrowth);
        }

        KeepLeastWaveformHeight(clientHeight, e.NewSize.Height);
    }

    // Makes the window taller by a height, or lower by a negative one, where it is neither maximized nor minimized.
    private void GrowWindowBy(double growth)
    {
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        Height = ClientSize.Height + growth;
    }

    // Lets the window be made no lower than leaves the waveform its least height, from the window's and the waveform's heights at one layout.
    private void KeepLeastWaveformHeight(double clientHeight, double waveHeight)
    {
        MinHeight = clientHeight - waveHeight + LeastWaveformHeight;
    }
}
