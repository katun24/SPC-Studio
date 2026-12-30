using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SpcStudio.Theme;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace SpcStudio.Controls;

// The transport's play/pause and stop buttons, which each window starts and stops its own playback with.
public sealed class TransportButtons : StackPanel
{
    private const double ButtonWidth = 68;
    private const double ButtonHeight = 56;

    private readonly ShapePath _playPauseGlyph;
    private readonly Button _playPauseButton;
    private readonly Button _stopButton;
    private string? _playTooltip;
    private string? _pauseTooltip;
    private string? _stopTooltip;
    private string? _stopWhilePlayingTooltip;
    private HeldShiftKey? _heldShiftKey;
    private Func<bool> _isShowingStart = () => true;

    // Lays the two buttons out side by side, the play/pause one showing play.
    public TransportButtons()
    {
        Orientation = Orientation.Horizontal;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;

        var glyphBrush = ThemeResource.TextPrimaryBrush;
        _playPauseGlyph = NewGlyph(glyphBrush, TransportIcons.Play);

        _playPauseButton = NewTransportButton(_playPauseGlyph);
        _playPauseButton.Click += (_, e) => PlayPauseClick?.Invoke(this, e);

        _stopButton = NewTransportButton(NewGlyph(glyphBrush, TransportIcons.Stop));
        _stopButton.Margin = new Thickness(Space.Px12, 0, 0, 0);
        _stopButton.Click += (_, e) => StopClick?.Invoke(this, e);

        Children.Add(_playPauseButton);
        Children.Add(_stopButton);
    }

    // Raised by a press on the play/pause button.
    public event EventHandler<RoutedEventArgs>? PlayPauseClick;

    // Raised by a press on the stop button.
    public event EventHandler<RoutedEventArgs>? StopClick;

    // Whether the play/pause button can be pressed, the stop button left as it is.
    public bool IsPlayPauseEnabled
    {
        get
        {
            return _playPauseButton.IsEnabled;
        }
        set
        {
            _playPauseButton.IsEnabled = value;
        }
    }

    // Whether Shift is held in the window the buttons follow it in, which turns a press of the play button into a loop.
    public bool IsShiftHeld
    {
        get
        {
            return _heldShiftKey?.IsHeld == true;
        }
    }

    // Follows Shift in a window, the play button showing a loop while Shift is held whenever a test given says it shows what a press starts.
    public void FollowShiftIn(Window window, Func<bool> isShowingStart)
    {
        _isShowingStart = isShowingStart;
        _heldShiftKey = new HeldShiftKey(window, ShowStartWhereShowing);
    }

    // Gives the two buttons the tooltips of what the window plays: each button's while nothing plays and while something does, which follow the play/pause
    // button's glyph - none of the second kind in a window whose button never pauses.
    public void UseTooltips(string playTooltip, string stopTooltip, string? pauseTooltip = null, string? stopWhilePlayingTooltip = null)
    {
        _playTooltip = playTooltip;
        _pauseTooltip = pauseTooltip;
        _stopTooltip = stopTooltip;
        _stopWhilePlayingTooltip = stopWhilePlayingTooltip;
        ShowPlayPauseFace(_playPauseGlyph.Data);
    }

    // Shows the play glyph, which is what the button does next while nothing plays.
    public void ShowPlay()
    {
        ShowPlayPauseFace(TransportIcons.Play);
    }

    // Shows what a press starts: the loop glyph while Shift is held and the play glyph otherwise.
    public void ShowStart()
    {
        ShowPlayPauseFace(IsShiftHeld ? TransportIcons.Loop : TransportIcons.Play);
    }

    // Shows the pause glyph, which is what the button does next while playing.
    public void ShowPause()
    {
        ShowPlayPauseFace(TransportIcons.Pause);
    }

    // Shows what a press starts where the window's test says the button shows it, as Shift goes down or up.
    private void ShowStartWhereShowing()
    {
        if (_isShowingStart())
        {
            ShowStart();
        }
    }

    // Shows a glyph on the play/pause button with the tooltips that go with it on both buttons: those of something playing with the pause glyph, and those of
    // nothing playing otherwise.
    private void ShowPlayPauseFace(Geometry? glyph)
    {
        _playPauseGlyph.Data = glyph;
        bool isShowingPause = glyph == TransportIcons.Pause;
        ToolTip.SetTip(_playPauseButton, isShowingPause ? _pauseTooltip : _playTooltip);
        ToolTip.SetTip(_stopButton, isShowingPause ? _stopWhilePlayingTooltip : _stopTooltip);
    }

    // One of the transport's glyphs, drawn at its own size.
    private static ShapePath NewGlyph(IBrush brush, Geometry glyph)
    {
        return new ShapePath { Stretch = Stretch.None, Fill = brush, Data = glyph };
    }

    // One of the two buttons, carrying a glyph.
    private static Button NewTransportButton(Control glyph)
    {
        var button = new Button { Width = ButtonWidth, Height = ButtonHeight, Content = glyph };
        button.Classes.Add(ThemeClasses.Emphasized);
        return button;
    }
}
