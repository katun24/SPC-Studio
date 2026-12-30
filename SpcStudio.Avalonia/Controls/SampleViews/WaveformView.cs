using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SpcStudio.Audio;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// Audio's points drawn as a waveform across the stretch in view - a sample's or an opened file's, each of its channels in a band of its own - with its
// selection and its playback marker each on one channel or several, where the loop marker stands, and the zoom and scroll over them, panned along under a
// drag held past either edge.
public sealed class WaveformView : MarkedSurface, IScrolledView
{
    private const double MaxPixelsPerPoint = 32;
    private const double MinPixelsPerPointForJoinedPoints = 1;
    private const double MinPixelsPerPointForNodes = 8;
    private const double NodeRadius = 2.5;
    private const double ScrollFractionPerNotch = 0.1;
    private const double WaveLineThickness = 1;
    private const double MinPeakLineLength = 1;
    private const double MinDrawnWidth = 1;
    private const double MinDrawnHeight = 2;
    private const int OffscreenPointsEachSide = 1;
    private const int NoLoopBlockAsked = -1;

    private readonly Pen _centerLinePen = new Pen(new SolidColorBrush(Palette.SlateGray), WaveLineThickness);
    private readonly Pen _wavePen = new Pen(new SolidColorBrush(Palette.SkyBlue), WaveLineThickness);
    private readonly Brush _nodeBrush = new SolidColorBrush(Palette.SkyBlue);
    private readonly Pen _selectedWavePen = new Pen(new SolidColorBrush(Palette.Amber), WaveLineThickness);
    private readonly Brush _selectedNodeBrush = new SolidColorBrush(Palette.Amber);
    private readonly Brush _selectionBrush = new SolidColorBrush(Palette.WaveformSelection);
    private readonly WindowCursor _windowCursor = new();
    private readonly EdgeScroll _edgeScroll;
    private WaveAudio? _wave;
    private bool _isDraggingLoop;
    private bool _isDraggingMarker;
    private bool _isSelecting;
    private int _lastLoopBlockAsked = NoLoopBlockAsked;
    private int _markerPoint;
    private int _anchorPoint;
    private int _focusPoint;
    private ChannelRange _selectedChannels;
    private ChannelRange _markerChannels;
    private int? _channelAtPress;
    private int? _playPoint;
    private double _pixelsPerPoint = MaxPixelsPerPoint;
    private double _leftmostPoint;
    private double _pixelsFromDraggedSide;
    private KeyModifiers _modifiersAtLastMove;
    private bool _isPanning;
    private object? _fittedIdentity;
    private bool _wasWholeSampleInView;

    // Raised with the block the loop is to start at, as Ctrl and the wheel button or the ruler's loop flag place or drag the loop marker.
    public event Action<int>? LoopBlockDragged;

    // Raised by the four editing keys with the edit they ask for.
    public event Action<SampleEditKind>? EditRequested;

    // Raised whenever the zoom, the scroll or the sample changes what can be scrolled through.
    public event Action? ViewChanged;

    // Raised whenever the marker moves.
    public event Action? MarkerMoved;

    // Raised whenever the selection changes.
    public event Action? SelectionChanged;

    // Makes the control take the focus, clip what it draws, follow its own size and pan under a drag held past an edge.
    public WaveformView()
    {
        _edgeScroll = new EdgeScroll(this, EdgeScroll.UnzoomedRollColumn);
        Focusable = true;
        ClipToBounds = true;
        SizeChanged += (_, _) => FollowNewExtent();
    }

    public bool IsAudioReadOnly { get; set; }

    // The audio being drawn, or null for none; different audio resets the view and the same audio keeps it, a view zoomed out to the whole of it
    // staying zoomed out to the whole of it and the marker staying on the same moment of the same audio at another rate.
    public WaveAudio? Wave
    {
        get
        {
            return _wave;
        }
        set
        {
            var waveDrawnBefore = _wave;
            _wave = value;
            if (!Equals(_fittedIdentity, value?.Identity))
            {
                _fittedIdentity = value?.Identity;
                ResetView();
                return;
            }

            _markerPoint = Sample.PointAfterRateChange(_markerPoint, WaveAudio.RateChangeBetween(waveDrawnBefore, value));
            FollowNewExtent();
        }
    }

    // The points in the audio, or none where there is no audio.
    public int PointCount
    {
        get
        {
            return _wave?.PointCount ?? 0;
        }
    }

    // The channels the selection is on: those a selection was last swept across, or every channel after Ctrl+A.
    public ChannelRange SelectedChannels
    {
        get
        {
            return _selectedChannels;
        }
    }

    // The channels the marker is on: those its press and its drag last crossed.
    public ChannelRange MarkerChannels
    {
        get
        {
            return _markerChannels;
        }
    }

    // The lower end of the selection, as a point boundary.
    public int SelectionStart
    {
        get
        {
            return Math.Min(_anchorPoint, _focusPoint);
        }
    }

    // The upper end of the selection, as a point boundary past its last point.
    public int SelectionEnd
    {
        get
        {
            return Math.Max(_anchorPoint, _focusPoint);
        }
    }

    // How many points the selection covers.
    public int SelectedPointCount
    {
        get
        {
            return SelectionEnd - SelectionStart;
        }
    }

    // Whether the selection covers any point at all.
    public bool HasSelection
    {
        get
        {
            return SelectedPointCount > 0;
        }
    }

    // The selection's two ends as point boundaries, or null where it covers no point.
    public (int Start, int End)? SelectedSpan
    {
        get
        {
            return HasSelection ? (SelectionStart, SelectionEnd) : null;
        }
    }

    // The marker, as a point boundary.
    public int MarkerPoint
    {
        get
        {
            return _markerPoint;
        }
    }

    // The point a running preview has reached, where the marker is drawn while it runs, or null where none is loaded.
    public int? PlayPoint
    {
        get
        {
            return _playPoint;
        }
        set
        {
            if (_playPoint == value)
            {
                return;
            }

            _playPoint = value;
            ReportMarkersMoved();
        }
    }

    // Where the marker is drawn - at the point a running preview has reached, or on the marker's own point otherwise - or null where there is no wave.
    public override double? PlayheadX
    {
        get
        {
            return HasPoints ? XOfPoint(_playPoint ?? _markerPoint) : null;
        }
    }

    // Where the audio loops back to, or null where there is no wave or it has no loop.
    public override double? LoopMarkerX
    {
        get
        {
            return HasPoints && _wave!.LoopStartPoint is int loopStartPoint ? XOfPoint(loopStartPoint) : null;
        }
    }

    // Whether the sample loops, the loop marker being dimmed where it does not.
    public override bool IsLoopMarkerOn
    {
        get
        {
            return _wave?.DoesLoop ?? false;
        }
    }

    // The markers' lines run the waveform's whole height.
    public override double MarkerLineTop
    {
        get
        {
            return 0;
        }
    }

    // The marker's line starts at the top of the first channel it is on.
    public override double PlayheadLineTop
    {
        get
        {
            return ChannelBand(_markerChannels.First, ChannelCount, Bounds.Size).Top;
        }
    }

    // The marker's line ends at the foot of the last channel it is on.
    public override double? PlayheadLineBottom
    {
        get
        {
            return ChannelBand(_markerChannels.Last, ChannelCount, Bounds.Size).Bottom;
        }
    }

    // How many pixels one point is drawn across, held between the whole sample in view and the closest zoom.
    public double PixelsPerPoint
    {
        get
        {
            return _pixelsPerPoint;
        }
        set
        {
            _pixelsPerPoint = Math.Clamp(value, WholeSamplePixelsPerPoint, MaxPixelsPerPoint);
            ClampScrollAndReportView();
        }
    }

    // The leftmost point drawn, held inside the sample.
    public double LeftmostPoint
    {
        get
        {
            return _leftmostPoint;
        }
        set
        {
            _leftmostPoint = value;
            ClampScrollAndReportView();
        }
    }

    // How many points fit across the view at the current zoom.
    public double ViewportPoints
    {
        get
        {
            return Bounds.Width < MinDrawnWidth ? 0 : Bounds.Width / _pixelsPerPoint;
        }
    }

    // The furthest right the leftmost point drawn can be, with the sample's end at the view's right edge.
    public double FurthestLeftmostPoint
    {
        get
        {
            return Math.Max(0, PointCount - ViewportPoints);
        }
    }

    // Where the view starts across the zoomed sample, in pixels, held inside the sample as it is set.
    public Vector Offset
    {
        get
        {
            return new Vector(_leftmostPoint * _pixelsPerPoint, 0);
        }
        set
        {
            LeftmostPoint = value.X / _pixelsPerPoint;
        }
    }

    // The view's own size.
    public Size Viewport
    {
        get
        {
            return Bounds.Size;
        }
    }

    // The furthest the view can start across the zoomed sample, in pixels.
    public Vector FurthestOffset
    {
        get
        {
            return new Vector(FurthestLeftmostPoint * _pixelsPerPoint, 0);
        }
    }

    // Whether the pointer is holding a drag or a pan on the waveform.
    public bool IsHeldByPointer
    {
        get
        {
            return IsDragHeld || _isPanning;
        }
    }

    // Whether the loop marker, the marker or a selection is being dragged.
    private bool IsDragHeld
    {
        get
        {
            return _isDraggingLoop || _isDraggingMarker || _isSelecting;
        }
    }

    // Whether there is a sample with any points to draw.
    private bool HasPoints
    {
        get
        {
            return PointCount > 0;
        }
    }

    // How many channels are drawn: the audio's, or one where there is no audio.
    private int ChannelCount
    {
        get
        {
            return _wave?.Channels.Length ?? 1;
        }
    }

    // The blocks the audio fills, or none where there is no audio.
    private int BlockCount
    {
        get
        {
            return BrrSample.BlockCountFor(PointCount);
        }
    }

    // The last block the loop can start on, the first where there are none.
    private int LastBlock
    {
        get
        {
            return Math.Max(0, BlockCount - 1);
        }
    }

    // The zoom that fits the whole sample in the view, never closer than the closest zoom.
    private double WholeSamplePixelsPerPoint
    {
        get
        {
            return PointCount == 0 || Bounds.Width < MinDrawnWidth ? MaxPixelsPerPoint : Math.Min(MaxPixelsPerPoint, Bounds.Width / PointCount);
        }
    }

    // The band a channel is drawn in: the view's whole width, and its height shared out between the channels with a gap between each two.
    public static Rect ChannelBand(int channel, int channelCount, Size viewSize)
    {
        double bandHeight = Math.Max(0, (viewSize.Height - Space.Px4 * (channelCount - 1)) / channelCount);
        return new Rect(0, channel * (bandHeight + Space.Px4), viewSize.Width, bandHeight);
    }

    // Puts the selection on a range of point boundaries, the marker staying where it is.
    public void Select(int anchorPoint, int focusPoint)
    {
        _anchorPoint = anchorPoint;
        _focusPoint = focusPoint;
        ClampViewMarkerAndSelection();
        RedrawAndReportSelection();
    }

    // Puts the selection on a range of point boundaries on a run of channels, the marker staying where it is.
    public void SelectOnChannels(ChannelRange channels, int anchorPoint, int focusPoint)
    {
        _selectedChannels = channels.HeldInside(ChannelCount);
        Select(anchorPoint, focusPoint);
    }

    // Selects every point of every channel, the marker staying where it is.
    public void SelectAll()
    {
        if (_wave is null)
        {
            return;
        }

        _selectedChannels = ChannelRange.All(ChannelCount);
        _anchorPoint = 0;
        _focusPoint = PointCount;
        RedrawAndReportSelection();
    }

    // Moves the marker to a point boundary, the selection staying as it is.
    public void MoveMarkerTo(int point)
    {
        if (_wave is null)
        {
            return;
        }

        _markerPoint = point;
        ReportPlaybackMarkerMoved();
    }

    // The block nearest a point boundary that the loop marker can stand on, or null where there are no points to loop.
    public int? LoopBlockNearest(int point)
    {
        return HasPoints ? BlockNearestPoint(point) : null;
    }

    // Moves the selection's end on a point boundary's side of its middle to that boundary, or selects from the marker to it on the marker's channels where
    // nothing is selected.
    public void ResizeSelectionTo(int point)
    {
        if (_wave is null)
        {
            return;
        }

        if (!HasSelection)
        {
            _selectedChannels = _markerChannels;
        }

        _anchorPoint = HasSelection ? SelectionEndHeldFrom(point) : _markerPoint;
        MoveSelectionFocusTo(point);
    }

    // Takes a press on the ruler above, whose coordinates are this control's: a left press on the loop marker's flag, or anywhere with Ctrl,
    // drags the loop marker, and any other press is answered as it is here.
    public void TakeRulerPress(PointerPressedEventArgs e)
    {
        _windowCursor.Remember(this, e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || LoopMarkerX is not double loopX)
        {
            TakePress(e);
            return;
        }

        if (IsLoopMarkerKeyHeld(e))
        {
            TryStartLoopDrag(e);
            return;
        }

        if (RulerBand.IsFlagGrabbed(e.GetPosition(this).X, loopX, doesPointRight: true) && TryStartLoopDrag(e))
        {
            return;
        }

        TakePress(e);
    }

    // Ctrl and the wheel zooms around the point under the cursor, and the wheel alone scrolls, Shift held or not - over this control or the ruler above,
    // whose coordinates are this control's.
    public void TakeWheel(PointerWheelEventArgs e)
    {
        if (_wave is null)
        {
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            ZoomAroundCursor(e);
            return;
        }

        if (e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            e.Handled = true;
            LeftmostPoint = _leftmostPoint - e.Delta.Y * ViewportPoints * ScrollFractionPerNotch;
        }
    }

    // Draws each channel in its band, the gaps between the bands left clear but still taking presses.
    public override void Render(DrawingContext dc)
    {
        var viewSize = Bounds.Size;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(viewSize));
        int channelCount = ChannelCount;
        for (int channel = 0; channel < channelCount; channel++)
        {
            RenderChannel(dc, channel, ChannelBand(channel, channelCount, viewSize));
        }
    }

    // Answers a press on the waveform itself: a left press on a side of the selection takes hold of that side, and any other is answered as on the ruler.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _windowCursor.Remember(this, e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && SelectionSideAt(e.GetPosition(this), e.KeyModifiers) is BlockSide grabbedSide)
        {
            StartSideDrag(grabbedSide, e);
            return;
        }

        TakePress(e);
    }

    // Carries on whichever drag a press started, or shows the cursor for what a press would take hold of.
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _windowCursor.Remember(this, e);
        _modifiersAtLastMove = e.KeyModifiers;
        if (_isPanning || !IsDragHeld)
        {
            ShowCursorShape();
            return;
        }

        FollowDragAt(e.GetPosition(this));
    }

    // Lets the pointer go at the end of whichever drag a press started, which ends it.
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (IsHeldByPointer)
        {
            e.Pointer.Capture(null);
        }
    }

    // Ends whichever drag a press started once the pointer is let go or taken away.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _isDraggingLoop = false;
        _isDraggingMarker = false;
        _isSelecting = false;
        _isPanning = false;
        _channelAtPress = null;
        _pixelsFromDraggedSide = 0;
        _edgeScroll.Stop();
        ShowCursorShape();
    }

    // Answers the wheel over this control.
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        TakeWheel(e);
    }

    // Raises the edit a delete key or the copy, cut or paste shortcut asks for.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_wave is null)
        {
            return;
        }

        SampleEditKind? askedEditKind = e switch
        {
            _ when e.KeyModifiers == KeyModifiers.None && WindowKeys.IsDeleteKey(e.Key) => SampleEditKind.Delete,
            _ when Shortcuts.IsPressed(e, Shortcuts.Copy) => SampleEditKind.Copy,
            _ when Shortcuts.IsPressed(e, Shortcuts.Cut) => SampleEditKind.Cut,
            _ when Shortcuts.IsPressed(e, Shortcuts.Paste) => SampleEditKind.Paste,
            _ => null,
        };
        if (askedEditKind is not { } asked)
        {
            return;
        }

        e.Handled = true;
        EditRequested?.Invoke(asked);
    }

    // Holds the view inside a new width or a new length of the same sample, a view that had the whole sample in it zoomed out to the whole of it again.
    private void FollowNewExtent()
    {
        if (_wasWholeSampleInView)
        {
            FitWholeSample();
        }

        ClampAllAndReportView();
    }

    // Puts the view where a freshly opened sample starts: the whole sample in view, the marker at the start and nothing selected, both on every channel.
    private void ResetView()
    {
        _markerPoint = 0;
        _anchorPoint = 0;
        _focusPoint = 0;
        _selectedChannels = ChannelRange.All(ChannelCount);
        _markerChannels = _selectedChannels;
        FitWholeSample();
        RedrawAndReportView();
    }

    // Zooms out to the whole sample.
    private void FitWholeSample()
    {
        _leftmostPoint = 0;
        _pixelsPerPoint = WholeSamplePixelsPerPoint;
    }

    // Holds the zoom, the scroll, the marker and both ends of the selection inside the sample, and the marker's and the selection's channels inside its
    // channels.
    private void ClampViewMarkerAndSelection()
    {
        _selectedChannels = _selectedChannels.HeldInside(ChannelCount);
        _markerChannels = _markerChannels.HeldInside(ChannelCount);
        _pixelsPerPoint = Math.Clamp(_pixelsPerPoint, WholeSamplePixelsPerPoint, MaxPixelsPerPoint);
        _markerPoint = Math.Clamp(_markerPoint, 0, PointCount);
        _anchorPoint = Math.Clamp(_anchorPoint, 0, PointCount);
        _focusPoint = Math.Clamp(_focusPoint, 0, PointCount);
        ClampLeftmostPoint();
    }

    // Holds the zoom, the scroll, the marker and the selection inside the sample, redraws, and reports the view.
    private void ClampAllAndReportView()
    {
        ClampViewMarkerAndSelection();
        RedrawAndReportView();
    }

    // Holds the scroll inside the sample, redraws, and reports the view.
    private void ClampScrollAndReportView()
    {
        ClampLeftmostPoint();
        RedrawAndReportView();
    }

    // Holds the scroll where the view stays inside the sample.
    private void ClampLeftmostPoint()
    {
        _leftmostPoint = Math.Clamp(_leftmostPoint, 0, FurthestLeftmostPoint);
    }

    // Remembers whether the whole sample is in view, redraws and tells the scrollbar beside the view what can be scrolled through now.
    private void RedrawAndReportView()
    {
        _wasWholeSampleInView = _pixelsPerPoint <= WholeSamplePixelsPerPoint;
        RedrawWithCursorShape();
        ViewChanged?.Invoke();
    }

    // Tells the marker layer and the window that the marker moved.
    private void ReportPlaybackMarkerMoved()
    {
        ReportMarkersMoved();
        MarkerMoved?.Invoke();
    }

    // Redraws the waveform and shows the cursor for what now stands under a still pointer.
    private void RedrawWithCursorShape()
    {
        Redraw();
        ShowCursorShape();
    }

    // Redraws the selection's wash and tells the window that the selection changed.
    private void RedrawAndReportSelection()
    {
        RedrawWithCursorShape();
        SelectionChanged?.Invoke();
    }

    // Moves the selection's far end to a point boundary, its anchor staying where it is.
    private void MoveSelectionFocusTo(int point)
    {
        _focusPoint = point;
        RedrawAndReportSelection();
    }

    // The selection's end a resize toward a point boundary holds still: its start where the boundary is right of its middle, its end otherwise.
    private int SelectionEndHeldFrom(int point)
    {
        return point > (SelectionStart + SelectionEnd) / 2.0 ? SelectionStart : SelectionEnd;
    }

    // Draws a channel in its band: the background, the center line, and over audio the selection's wash where it is on this channel, under the wave,
    // the wave inside the selection in the selection's color.
    private void RenderChannel(DrawingContext dc, int channel, Rect band)
    {
        dc.DrawRectangle(DrawnSurface.Background, null, band);
        double middle = band.Center.Y;
        dc.DrawLine(_centerLinePen, new Point(band.Left, middle), new Point(band.Right, middle));
        if (_wave is null || PointCount == 0 || band.Width < MinDrawnWidth || band.Height < MinDrawnHeight)
        {
            return;
        }

        short[] points = _wave.Channels[channel];
        if (!_selectedChannels.Includes(channel) || SelectedStretchIn(band) is not { } selected)
        {
            DrawWaveInside(dc, points, band, band, _wavePen, _nodeBrush);
            return;
        }

        dc.DrawRectangle(_selectionBrush, null, selected);
        DrawWaveInside(dc, points, band, new Rect(band.Left, band.Top, selected.Left - band.Left, band.Height), _wavePen, _nodeBrush);
        DrawWaveInside(dc, points, band, selected, _selectedWavePen, _selectedNodeBrush);
        DrawWaveInside(dc, points, band, new Rect(selected.Right, band.Top, band.Right - selected.Right, band.Height), _wavePen, _nodeBrush);
    }

    // The part of a channel's band the selection covers, or null where nothing selected is in view.
    private Rect? SelectedStretchIn(Rect band)
    {
        if (!HasSelection)
        {
            return null;
        }

        double left = Math.Max(XOfPoint(SelectionStart), 0);
        double right = Math.Min(XOfPoint(SelectionEnd), band.Width);
        if (right <= left)
        {
            return null;
        }

        return new Rect(left, band.Top, right - left, band.Height);
    }

    // Draws the part of a channel's wave inside a stretch of its band, in a line color and a node color: a peak line per pixel column zoomed out, the
    // points joined zoomed in, and each point's node closer still.
    private void DrawWaveInside(DrawingContext dc, short[] points, Rect band, Rect stretch, Pen linePen, IBrush nodeBrush)
    {
        if (stretch.Width <= 0)
        {
            return;
        }

        using (dc.PushClip(stretch))
        {
            if (_pixelsPerPoint < MinPixelsPerPointForJoinedPoints)
            {
                DrawColumnPeaks(dc, points, band, stretch, linePen);
                return;
            }

            DrawJoinedPoints(dc, points, band, linePen);
            if (_pixelsPerPoint >= MinPixelsPerPointForNodes)
            {
                DrawNodes(dc, points, band, nodeBrush);
            }
        }
    }

    // Draws one line per pixel column of a stretch, from the highest to the lowest of the column's points and the point before them, so the columns join.
    private void DrawColumnPeaks(DrawingContext dc, short[] points, Rect band, Rect stretch, Pen linePen)
    {
        int firstColumn = Math.Max(0, (int)stretch.Left);
        int endColumn = Math.Min((int)band.Width, (int)Math.Ceiling(stretch.Right));
        for (int column = firstColumn; column < endColumn; column++)
        {
            int first = (int)(_leftmostPoint + column / _pixelsPerPoint);
            int last = (int)(_leftmostPoint + (column + 1) / _pixelsPerPoint);
            if (first >= points.Length)
            {
                break;
            }

            if (last <= first)
            {
                last = first + 1;
            }

            if (last > points.Length)
            {
                last = points.Length;
            }

            int firstSpannedPoint = Math.Max(0, first - 1);
            int low = points[firstSpannedPoint];
            int high = points[firstSpannedPoint];
            for (int i = firstSpannedPoint + 1; i < last; i++)
            {
                if (points[i] < low)
                {
                    low = points[i];
                }

                if (points[i] > high)
                {
                    high = points[i];
                }
            }

            double x = DrawnSurface.PixelCenter(column);
            double top = YOfValue(high, band);
            double bottom = YOfValue(low, band);
            if (bottom - top < MinPeakLineLength)
            {
                bottom = top + MinPeakLineLength;
            }

            dc.DrawLine(linePen, new Point(x, top), new Point(x, bottom));
        }
    }

    // Draws the points in view joined by lines in a color, each at the center of the stretch it owns.
    private void DrawJoinedPoints(DrawingContext dc, short[] points, Rect band, Pen linePen)
    {
        var (first, last) = PointsInViewOf(points);
        var previous = CenterOfPoint(points, first, band);
        for (int i = first + 1; i <= last; i++)
        {
            var next = CenterOfPoint(points, i, band);
            dc.DrawLine(linePen, previous, next);
            previous = next;
        }
    }

    // Draws every point in view as a node in a color.
    private void DrawNodes(DrawingContext dc, short[] points, Rect band, IBrush nodeBrush)
    {
        var (first, last) = PointsInViewOf(points);
        for (int i = first; i <= last; i++)
        {
            dc.DrawEllipse(nodeBrush, null, CenterOfPoint(points, i, band), NodeRadius, NodeRadius);
        }
    }

    // The first and last points to draw, one past each edge of the view.
    private (int First, int Last) PointsInViewOf(short[] points)
    {
        int first = Math.Max(0, (int)_leftmostPoint - OffscreenPointsEachSide);
        int last = Math.Min(points.Length - 1, (int)(_leftmostPoint + ViewportPoints) + OffscreenPointsEachSide);
        return (first, last);
    }

    // Where a point is drawn: the center of the stretch it owns, at its value's height in its channel's band.
    private Point CenterOfPoint(short[] points, int index, Rect band)
    {
        return new Point(XOfPoint(index) + _pixelsPerPoint / 2, YOfValue(points[index], band));
    }

    // The height a point's value is drawn at in a channel's band, full scale reaching the band's edges.
    private static double YOfValue(int value, Rect band)
    {
        double halfHeight = band.Height / 2;
        return band.Center.Y - value / DspPoint.FullScale * halfHeight;
    }

    // The channel whose band a height falls in, a height in the gap under a band counting as that band's.
    private int ChannelAt(double y)
    {
        int channelCount = ChannelCount;
        for (int channel = 0; channel < channelCount - 1; channel++)
        {
            if (y < ChannelBand(channel + 1, channelCount, Bounds.Size).Top)
            {
                return channel;
            }
        }

        return channelCount - 1;
    }

    // Where a point index sits: the left edge of the stretch it owns.
    private double XOfPoint(double index)
    {
        return (index - _leftmostPoint) * _pixelsPerPoint;
    }

    // The point boundary nearest a position, the boundary past the last point included.
    private int PointBoundaryNearest(double x)
    {
        return Math.Clamp((int)Math.Round(_leftmostPoint + x / _pixelsPerPoint), 0, PointCount);
    }

    // The block nearest a position, which is always a block the sample has.
    private int BlockNearest(double x)
    {
        return BlockNearestPoint(_leftmostPoint + x / _pixelsPerPoint);
    }

    // The block nearest a point, which is always a block the sample has.
    private int BlockNearestPoint(double point)
    {
        return Math.Clamp((int)Math.Round(point / BrrSample.PointsPerBlock), 0, LastBlock);
    }

    // Starts panning the wave sideways with the middle button.
    private void StartPan(PointerPressedEventArgs e)
    {
        _isPanning = true;
        WheelDrag.Follow(this, e, moved => LeftmostPoint = _leftmostPoint - moved.X / _pixelsPerPoint);
    }

    // Starts dragging the loop marker where the audio has one and is not read-only, asking for the block under the press at once, and says whether it
    // started.
    private bool TryStartLoopDrag(PointerPressedEventArgs e)
    {
        if (IsAudioReadOnly || _wave?.LoopStartPoint is null)
        {
            return false;
        }

        _isDraggingLoop = true;
        _lastLoopBlockAsked = NoLoopBlockAsked;
        e.Pointer.Capture(this);
        AskForLoopBlockAt(e.GetPosition(this).X);
        return true;
    }

    // Answers a press here or on the ruler: the left button places and drags the marker, the right sweeps a selection - with Shift, resizes it - and the
    // wheel button places and drags the marker with Shift, drags the loop marker with Ctrl where the audio has one and is not read-only and pans with
    // neither.
    private void TakePress(PointerPressedEventArgs e)
    {
        if (_wave is null)
        {
            return;
        }

        var properties = e.GetCurrentPoint(this).Properties;
        if (WheelDrag.IsPlayheadPress(e))
        {
            StartMarkerDrag(e);
            return;
        }

        if (properties.IsMiddleButtonPressed && IsLoopMarkerKeyHeld(e))
        {
            TryStartLoopDrag(e);
            return;
        }

        if (IsPanPress(e))
        {
            StartPan(e);
            return;
        }

        if (properties.IsRightButtonPressed)
        {
            StartSelection(e);
            return;
        }

        if (properties.IsLeftButtonPressed)
        {
            StartMarkerDrag(e);
        }
    }

    // Whether a press pans the view: the wheel button with neither the marker's Shift nor the loop marker's Ctrl.
    private bool IsPanPress(PointerPressedEventArgs e)
    {
        return e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed && !WheelDrag.IsPlayheadPress(e) && !IsLoopMarkerKeyHeld(e);
    }

    // Whether a press holds the key that names the loop marker.
    private static bool IsLoopMarkerKeyHeld(PointerPressedEventArgs e)
    {
        return TimeRuler.MarkerOfKeys(e.KeyModifiers) == TimeRuler.Marker.Loop;
    }

    // Puts the marker where a press landed, on the channel under it, and goes on moving it for as long as the button is held.
    private void StartMarkerDrag(PointerPressedEventArgs e)
    {
        _isDraggingMarker = true;
        var position = TakeHoldOfPress(e);
        _channelAtPress = ChannelAt(position.Y);
        _markerChannels = ChannelRange.Only(_channelAtPress.Value);
        MoveMarkerTo(PointBoundaryNearest(position.X));
    }

    // Moves the marker to the point boundary nearest a position, where that moves it, onto the channels from the press's to the one under the position.
    private void FollowMarkerDrag(Point position)
    {
        var channels = ChannelsSweptTo(position.Y);
        if (channels != _markerChannels)
        {
            _markerChannels = channels;
            ReportMarkersMoved();
        }

        int point = PointBoundaryNearest(position.X);
        if (point != _markerPoint)
        {
            MoveMarkerTo(point);
        }
    }

    // Starts a selection where a press landed, on the channel under it, or with Shift resizes the selection to it on its own channels, the marker staying
    // where it is.
    private void StartSelection(PointerPressedEventArgs e)
    {
        _isSelecting = true;
        var position = TakeHoldOfPress(e);
        int point = PointBoundaryNearest(position.X);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            ResizeSelectionTo(point);
            return;
        }

        _channelAtPress = ChannelAt(position.Y);
        _selectedChannels = ChannelRange.Only(_channelAtPress.Value);
        Select(point, point);
    }

    // The side of the selection a left press at a position takes hold of, or null away from its sides, on a channel it is not on and where nothing is selected.
    private BlockSide? SelectionSideAt(Point position, KeyModifiers modifiers)
    {
        if (!HasSelection || !_selectedChannels.Includes(ChannelAt(position.Y)))
        {
            return null;
        }

        return BlockSides.SideBetween(position.X, XOfPoint(SelectionStart), XOfPoint(SelectionEnd), modifiers);
    }

    // Shows the resize cursor where a left press would take hold of a side of the selection and the plain one everywhere else, a drag or a pan held
    // keeping the one it has.
    private void ShowCursorShape()
    {
        if (IsHeldByPointer || _windowCursor.PositionOver(this) is not Point position)
        {
            return;
        }

        Cursor = BlockSides.CursorOver(SelectionSideAt(position, _modifiersAtLastMove));
    }

    // Takes hold of one side of the selection, its other side and its channels staying as they are, and leaves it where it is until the drag moves.
    private void StartSideDrag(BlockSide grabbedSide, PointerPressedEventArgs e)
    {
        _isSelecting = true;
        (_anchorPoint, _focusPoint) = grabbedSide == BlockSide.Left ? (SelectionEnd, SelectionStart) : (SelectionStart, SelectionEnd);
        _pixelsFromDraggedSide = TakeHoldOfPress(e).X - XOfPoint(_focusPoint);
    }

    // Moves the selection's far end to the point boundary nearest a position, where that moves it, and a swept selection onto the channels from the
    // press's to the one under the position.
    private void FollowSelection(Point position)
    {
        var channels = _channelAtPress is null ? _selectedChannels : ChannelsSweptTo(position.Y);
        int point = PointBoundaryNearest(position.X - _pixelsFromDraggedSide);
        if (point == _focusPoint && channels == _selectedChannels)
        {
            return;
        }

        _selectedChannels = channels;
        MoveSelectionFocusTo(point);
    }

    // Moves the focus here and takes the pointer for a drag, answering where the press landed.
    private Point TakeHoldOfPress(PointerPressedEventArgs e)
    {
        Focus();
        e.Pointer.Capture(this);
        return e.GetPosition(this);
    }

    // The channels from the one the drag was pressed on to the one under a height.
    private ChannelRange ChannelsSweptTo(double y)
    {
        int channelUnderPointer = ChannelAt(y);
        return ChannelRange.Between(_channelAtPress ?? channelUnderPointer, channelUnderPointer);
    }

    // Carries whichever drag is held to a position, and pans the view toward it while it is past either edge.
    private void FollowDragAt(Point position)
    {
        if (_isDraggingLoop)
        {
            AskForLoopBlockAt(position.X);
        }

        if (_isDraggingMarker)
        {
            FollowMarkerDrag(position);
        }

        if (_isSelecting)
        {
            FollowSelection(position);
        }

        _edgeScroll.FollowDrag(Offset.X + position.X, null, FollowCursor);
    }

    // Re-runs the drag held from where the cursor now is over the view, answering whether one is held.
    private bool FollowCursor()
    {
        return _windowCursor.FollowOver(this, IsDragHeld, FollowDragAt);
    }

    // Zooms by the wheel's notches, keeping the point under the cursor where it is.
    private void ZoomAroundCursor(PointerWheelEventArgs e)
    {
        double x = e.GetPosition(this).X;
        double pixelsPerPointBefore = _pixelsPerPoint;
        double viewStartBefore = _leftmostPoint * pixelsPerPointBefore;
        PixelsPerPoint = _pixelsPerPoint * RollMetrics.ZoomFactorForNotches(e.Delta.Y);
        LeftmostPoint = RollMetrics.ViewStartHolding(viewStartBefore, x, pixelsPerPointBefore, _pixelsPerPoint) / _pixelsPerPoint;
    }

    // Asks for the block nearest a position as the loop's start, where it is not the block last asked for.
    private void AskForLoopBlockAt(double x)
    {
        if (_wave is null || PointCount == 0 || Bounds.Width < MinDrawnWidth)
        {
            return;
        }

        int block = BlockNearest(x);
        if (block == _lastLoopBlockAsked)
        {
            return;
        }

        _lastLoopBlockAsked = block;
        LoopBlockDragged?.Invoke(block);
    }
}
