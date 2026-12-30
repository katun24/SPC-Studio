using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SpcStudio.Audio;
using SpcStudio.Model;
using SpcStudio.Theme;

namespace SpcStudio.Controls;

// The bar above a waveform: the audio numbered in milliseconds, or in seconds once the labels stand a second or more apart, across the stretch the
// waveform shows, and its presses handed to the waveform.
public sealed class SampleRuler : Control
{
    private const string MsUnitLabel = "ms";
    private const string SecondsUnitLabel = "s";

    private static readonly double[] LabelStepsMs = [0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000, 50000, 100000, 200000, 500000];
    private static readonly RulerScale MsScale = new(LabelStepsMs, Space.Px60, TimeLabel);
    private double _offset;
    private double _zoom = 1;
    private double _pointsPerMs = DspPoint.PointsPerMs;

    // Builds the band, clipping what it draws.
    public SampleRuler()
    {
        ClipToBounds = true;
    }

    // Raised with every press, for the waveform to answer in its own coordinates, which are the ruler's.
    public event Action<PointerPressedEventArgs>? Pressed;

    // Puts the ruler on the stretch of the sample the waveform is showing, redrawing only where it moved.
    public void SetView(double offset, double zoom)
    {
        if (offset == _offset && zoom == _zoom)
        {
            return;
        }

        _offset = offset;
        _zoom = zoom;
        InvalidateVisual();
    }

    // Numbers the ruler in the time it takes to play this many of the waveform's points a second, redrawing only where it changed.
    public void SetPointsPerSecond(double pointsPerSecond)
    {
        double pointsPerMs = pointsPerSecond / TimeUnits.MsPerSecond;
        if (pointsPerMs == _pointsPerMs)
        {
            return;
        }

        _pointsPerMs = pointsPerMs;
        InvalidateVisual();
    }

    // Draws the background, the unit, and the ticks and labels across the view.
    public override void Render(DrawingContext dc)
    {
        double width = Bounds.Width;
        RulerBand.DrawBackground(dc, width);
        if (width < 1 || _zoom <= 0)
        {
            return;
        }

        double pixelsPerMs = _zoom * _pointsPerMs;
        var unit = RulerBand.LabelText(IsInSeconds(MsScale.StepAt(pixelsPerMs)) ? SecondsUnitLabel : MsUnitLabel);
        RulerBand.DrawLabelRightOf(dc, unit, 0);
        double unitRightEdge = RulerBand.LabelRightEdge(unit, 0) + Space.Px5;
        MsScale.Draw(dc, pixelsPerMs, _offset / _pointsPerMs, 0, width, double.PositiveInfinity, unitRightEdge);
    }

    // Asks for the whole width on offer at the band's height.
    protected override Size MeasureOverride(Size availableSize)
    {
        return new Size(availableSize.Width, RulerBand.Height);
    }

    // Hands the press to the waveform.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Pressed?.Invoke(e);
    }

    // A label: the time at so many milliseconds, in seconds or milliseconds as the step decides, to as many decimals as the step needs.
    private static string TimeLabel(double ms, double stepMs)
    {
        double msPerLabelUnit = IsInSeconds(stepMs) ? TimeUnits.MsPerSecond : 1;
        return (ms / msPerLabelUnit).ToString("F" + DecimalsOfStep(stepMs / msPerLabelUnit), CultureInfo.InvariantCulture);
    }

    // Whether the ruler is numbered in seconds at a label step of this many milliseconds, which it is from a second up.
    private static bool IsInSeconds(double stepMs)
    {
        return stepMs >= TimeUnits.MsPerSecond;
    }

    // How many decimals a label on a step of this size, in the label's own unit, needs.
    private static int DecimalsOfStep(double stepInLabelUnit)
    {
        if (stepInLabelUnit >= 1)
        {
            return 0;
        }

        return stepInLabelUnit >= 0.1 ? 1 : 2;
    }
}
