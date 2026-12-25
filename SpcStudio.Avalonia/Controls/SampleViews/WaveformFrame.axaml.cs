using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace SpcStudio.Controls;

// The waveform with its ruler above it, its scrollbar below it and its markers over them, inside the surface's frame, with a column of channels at the
// frame's left: the ruler and the scrollbar follow the waveform's view, a press or a wheel notch on the ruler goes to the waveform, and a drag of the scrollbar scrolls it.
public partial class WaveformFrame : UserControl
{
    private const double ScrollSlackPoints = 0.5;
    private const int ScrollSmallChangesPerViewport = 10;

    private readonly PlayheadFollower _playheadFollower;
    private bool _isSyncingScroll;

    // Builds the frame and ties the waveform, its ruler, its markers, its scrollbar and its column of channels to each other.
    public WaveformFrame()
    {
        InitializeComponent();
        ChannelHeaders.StandBeside(Waveform);
        Waveform.ViewChanged += () => Ruler.SetView(Waveform.LeftmostPoint, Waveform.PixelsPerPoint);
        Waveform.ViewChanged += SyncScrollToView;
        Ruler.Pressed += Waveform.TakeRulerPress;
        Ruler.PointerWheelChanged += (_, e) => Waveform.TakeWheel(e);
        WaveMarkers.ShowOver(Waveform, Ruler, Waveform);
        Waveform.MarkersMoved += Ruler.InvalidateVisual;
        WaveScroll.Scroll += OnWaveScrolled;
        _playheadFollower = new PlayheadFollower(Waveform, WaveScroll);
    }

    // Scrolls the playback marker to the view's left edge where it is out of view, unless the pointer is holding a drag or a pan on the waveform.
    public void KeepPlayheadInView()
    {
        if (Waveform.IsHeldByPointer || Waveform.PlayheadX is not double playheadX)
        {
            return;
        }

        _playheadFollower.KeepInView(Waveform.Offset.X + playheadX);
    }

    // Answers the window keys the waveform takes where nothing else should, answering whether it took the key: select all's shortcut selects
    // everything; Home and End pan to either end, resizing the selection there with Shift and moving to it what the window gives Ctrl, where it gives
    // it anything; and the left and the right arrow key put the playback marker at the selection's start or end with Shift, and with Ctrl what the
    // window gives it.
    public bool TryTakeKey(KeyEventArgs e, IInputElement? focused, Action<int>? controlMove)
    {
        if (Shortcuts.IsPressed(e, Shortcuts.SelectAll) && !WindowKeys.IsOnSelectableText(focused))
        {
            Waveform.SelectAll();
            e.Handled = true;
            return true;
        }

        if (focused is TextBox)
        {
            return false;
        }

        if (!ViewEdges.TryPanToEdgeOfKey(Waveform, e, modifiers => EdgeActionOf(modifiers, controlMove))
            && !SelectionEdgeKeys.TryMoveToEdgeOfKey(e, Waveform.SelectedSpan, modifiers => MarkerMoveOf(modifiers, controlMove)))
        {
            return false;
        }

        e.Handled = true;
        return true;
    }

    // What Home or End does at its edge with modifiers held: Shift resizes the selection there, and any other modifier moves the marker it names there.
    private Action<ViewEdge>? EdgeActionOf(KeyModifiers modifiers, Action<int>? controlMove)
    {
        if (modifiers == KeyModifiers.Shift)
        {
            return edge => Waveform.ResizeSelectionTo(PointAtEdge(edge));
        }

        if (MarkerMoveOf(modifiers, controlMove) is not { } move)
        {
            return null;
        }

        return edge => move(PointAtEdge(edge));
    }

    // Where modifiers held with a key put a marker: Shift the playback marker, and Ctrl what the window gives it.
    private Action<int>? MarkerMoveOf(KeyModifiers modifiers, Action<int>? controlMove)
    {
        return modifiers switch
        {
            KeyModifiers.Shift => Waveform.MoveMarkerTo,
            KeyModifiers.Control => controlMove,
            _ => null,
        };
    }

    // The point boundary at an edge of the audio: its start or the boundary past its last point.
    private int PointAtEdge(ViewEdge edge)
    {
        return ViewEdges.ValueAt(edge, 0, Waveform.PointCount);
    }

    // Scrolls the waveform to where its scrollbar was dragged.
    private void OnWaveScrolled(object? sender, ScrollEventArgs e)
    {
        if (!_isSyncingScroll)
        {
            Waveform.LeftmostPoint = WaveScroll.Value;
        }
    }

    // Puts the scrollbar where the waveform's view is, and hides it where the whole waveform is in view.
    private void SyncScrollToView()
    {
        FlagGuard.RunWithFlagSet(ref _isSyncingScroll, () =>
        {
            double viewportPoints = Waveform.ViewportPoints;
            WaveScroll.Maximum = Waveform.FurthestLeftmostPoint;
            WaveScroll.ViewportSize = viewportPoints;
            WaveScroll.LargeChange = viewportPoints;
            WaveScroll.SmallChange = viewportPoints / ScrollSmallChangesPerViewport;
            WaveScroll.Value = Math.Clamp(Waveform.LeftmostPoint, 0, WaveScroll.Maximum);
            WaveScroll.IsVisible = WaveScroll.Maximum > ScrollSlackPoints;
        });
    }
}
