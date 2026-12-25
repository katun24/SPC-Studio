using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace SpcStudio.Controls;

// Keeps a playback line in a scrolled view, scrolling it to the view's left edge where playback has taken it out of view, and leaving the view
// alone while the view's horizontal scroll bar is held.
public sealed class PlayheadFollower
{
    private const string HorizontalScrollBarName = "PART_HorizontalScrollBar";

    private readonly IScrolledView _view;
    private readonly Func<ScrollBar?> _findScrollBar;
    private ScrollBar? _scrollBar;
    private RepeatButton[]? _scrollBarTrackButtons;
    private bool _isScrollBarThumbDragged;

    // Follows playback in a scroll viewer, whose horizontal scroll bar is its template's own.
    public PlayheadFollower(ScrollViewer viewer) : this(new ScrollViewerView(viewer), () => HorizontalScrollBarOf(viewer))
    {
    }

    // Follows playback in a scrolled view whose horizontal scroll bar stands beside it.
    public PlayheadFollower(IScrolledView view, ScrollBar scrollBar) : this(view, () => scrollBar)
    {
    }

    // Follows playback in a scrolled view, its horizontal scroll bar found on asking, or null until there is one.
    private PlayheadFollower(IScrolledView view, Func<ScrollBar?> findScrollBar)
    {
        _view = view;
        _findScrollBar = findScrollBar;
    }

    // Scrolls a line at a horizontal position in the view's content to the view's left edge where it is out of view, unless the scroll bar is held.
    public void KeepInView(double lineX)
    {
        if (IsScrollBarHeld())
        {
            return;
        }

        double offsetX = _view.Offset.X;
        if (lineX >= offsetX && lineX <= offsetX + _view.Viewport.Width)
        {
            return;
        }

        _view.Offset = _view.Offset.WithX(lineX);
    }

    // A scroll viewer's horizontal scroll bar, or null until its template has made it.
    private static ScrollBar? HorizontalScrollBarOf(ScrollViewer viewer)
    {
        return viewer.GetVisualDescendants().OfType<ScrollBar>().FirstOrDefault(bar => bar.Name == HorizontalScrollBarName);
    }

    // A scroll bar's track buttons, or null until its template has made them.
    private static RepeatButton[]? TrackButtonsOf(ScrollBar bar)
    {
        var buttons = bar.GetVisualDescendants().OfType<RepeatButton>().ToArray();
        return buttons.Length > 0 ? buttons : null;
    }

    // Whether the view's horizontal scroll bar is scrolling the view under the pointer: its thumb dragged or one of its track buttons held.
    private bool IsScrollBarHeld()
    {
        if (HookedScrollBar() is not { } bar)
        {
            return false;
        }

        if (_isScrollBarThumbDragged)
        {
            return true;
        }

        _scrollBarTrackButtons ??= TrackButtonsOf(bar);
        return _scrollBarTrackButtons?.Any(button => button.IsPressed) == true;
    }

    // The view's horizontal scroll bar with its thumb's drag followed, found the first time it is asked for, or null until there is one.
    private ScrollBar? HookedScrollBar()
    {
        if (_scrollBar is not null)
        {
            return _scrollBar;
        }

        _scrollBar = _findScrollBar();
        _scrollBar?.AddHandler(Thumb.DragStartedEvent, (_, _) => _isScrollBarThumbDragged = true);
        _scrollBar?.AddHandler(Thumb.DragCompletedEvent, (_, _) => _isScrollBarThumbDragged = false);
        return _scrollBar;
    }
}
