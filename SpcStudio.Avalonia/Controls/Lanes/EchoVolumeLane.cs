using Avalonia;
using SpcStudio.Model;

namespace SpcStudio.Controls;

// The lane holding the song's echo volume, both sides of it in one row of regions, with the $F2 fades laid over them.
public sealed class EchoVolumeLane : ChangeLane
{
    // Draws the lane in the echo lanes' two colors.
    public EchoVolumeLane() : base(LaneCellBrushes.Echo)
    {
    }

    // The left side's dividers, which stand on the same ticks as the right side's.
    protected override IEnumerable<LaneValueChange> Changes
    {
        get
        {
            return Song is null ? [] : Song.EchoChanges(EchoSetting.VolumeLeft).Select(LaneValueChange.Of);
        }
    }

    public override bool CanFade
    {
        get
        {
            return true;
        }
    }

    // The left side's base volume.
    public override int BaseValue
    {
        get
        {
            return Song?.BaseEchoVolume(EchoSetting.VolumeLeft) ?? DefaultValue;
        }
    }

    // The default of either side, the two sides sharing one.
    public override int DefaultValue
    {
        get
        {
            return SnesEcho.DefaultVolume;
        }
    }

    // Whether either side carries a divider.
    public override bool HasChanges
    {
        get
        {
            return Song is not null && (Song.EchoChanges(EchoSetting.VolumeLeft).Count > 0 || Song.EchoChanges(EchoSetting.VolumeRight).Count > 0);
        }
    }

    public override ValueRange ValueRange
    {
        get
        {
            return SnesEcho.VolumeRange;
        }
    }

    // The signed range the DSP reads the echo volumes over.
    public override ValueRange ShownRange
    {
        get
        {
            return SnesEcho.ShownRange(EchoSetting.VolumeLeft);
        }
    }

    // An echo volume as the DSP reads it, signed.
    public override int ShownValueOf(int value)
    {
        return SnesEcho.ShownValueOf(EchoSetting.VolumeLeft, value);
    }

    // The byte an echo volume shown signed is held as.
    public override int HeldValueOf(int shownValue)
    {
        return SnesEcho.HeldValueOf(EchoSetting.VolumeLeft, shownValue);
    }

    // A fade across the turn between the top and the bottom of the signed range drawn as the driver plays it: to one edge of the lane, and on from the
    // other.
    protected override IEnumerable<(Point From, Point To)> LinePieces(DrawnRegion region, double x0, double x1)
    {
        if (!region.DoesFade || SnesEcho.SignFlipFractionOf(region.Value, region.FadeTo) is not double flipFraction)
        {
            return base.LinePieces(region, x0, x1);
        }

        bool isRising = region.FadeTo > region.Value;
        int lastByteBeforeFlip = isRising ? SnesEcho.FirstNegativeByte - 1 : SnesEcho.FirstNegativeByte;
        int firstByteAfterFlip = isRising ? SnesEcho.FirstNegativeByte : SnesEcho.FirstNegativeByte - 1;
        double flipX = x0 + (x1 - x0) * flipFraction;
        return [(new Point(x0, YOfValue(region.Value)), new Point(flipX, YOfValue(lastByteBeforeFlip))),
            (new Point(flipX, YOfValue(firstByteAfterFlip)), new Point(x1, YOfValue(region.FadeTo)))];
    }

    // The left side's regions, the right side's standing on the same ticks.
    protected override IEnumerable<LaneRegion> OwnRegions(Song song)
    {
        return LaneRegions.EchoVolume(song).Select(region => region.Left);
    }

    // The right side's value and fade target across the region starting at a tick, or null where no region starts there.
    protected override (int Value, int? To)? SecondValueAt(int tick)
    {
        if (Song is null)
        {
            return null;
        }

        foreach (var (_, right) in LaneRegions.EchoVolume(Song))
        {
            if (right.Start == tick)
            {
                return (right.Value, right.Fades ? right.FadeTo : null);
            }
        }

        return null;
    }

    // The left side's divider value at a tick, or null where none stands there.
    public override int? ChangeValueAt(int tick)
    {
        return Song?.EchoChangeAt(EchoSetting.VolumeLeft, tick)?.Value;
    }
}
