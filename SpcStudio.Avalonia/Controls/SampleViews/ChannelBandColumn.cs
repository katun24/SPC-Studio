using Avalonia;
using Avalonia.Controls;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// A column beside a waveform's frame holding, for each channel the waveform draws, the channel's name at the top of its band and a control centered
// on its band.
public sealed class ChannelBandColumn : Panel
{
    private readonly List<(TextBlock Name, Control Control)> _channels = [];
    private WaveformView? _waveform;

    // Lines the column's channels up with the bands of the waveform given, again whenever the waveform is laid out anew.
    public void StandBeside(WaveformView waveform)
    {
        _waveform = waveform;
        waveform.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty)
            {
                InvalidateArrange();
            }
        };
    }

    // Adds the next channel: its name, over the control given.
    public void AddChannel(string name, Control control)
    {
        var nameText = new TextBlock { Text = name };
        _channels.Add((nameText, control));
        Children.Add(nameText);
        Children.Add(control);
    }

    // As wide as the widest name or control, taking no height of its own, the frame beside it giving it the frame's.
    protected override Size MeasureOverride(Size availableSize)
    {
        double widestWidth = 0;
        foreach (var child in Children)
        {
            child.Measure(availableSize);
            widestWidth = Math.Max(widestWidth, child.DesiredSize.Width);
        }

        return new Size(widestWidth, 0);
    }

    // Puts each channel's name a gap below the top of the band the waveform draws it in and its control at the band's middle, both centered across the
    // column.
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_waveform?.TranslatePoint(default, this) is not Point waveformOrigin)
        {
            return finalSize;
        }

        for (int channel = 0; channel < _channels.Count; channel++)
        {
            var band = WaveformView.ChannelBand(channel, _channels.Count, _waveform.Bounds.Size);
            var bandBeside = new Rect(0, waveformOrigin.Y + band.Top, finalSize.Width, band.Height);
            var (name, control) = _channels[channel];
            name.Arrange(bandBeside.CenterRect(new Rect(name.DesiredSize)).WithY(bandBeside.Top + Space.Px8));
            control.Arrange(bandBeside.CenterRect(new Rect(control.DesiredSize)));
        }

        return finalSize;
    }
}
