using System.Collections.Immutable;

namespace SpcStudio.Model;

// The driver's vibrato: what p accepts, the one fade $EA can give it, and the triangle it sweeps the note value with.
public static class SnesVibrato
{
    public const int MinExtent = 0;
    public const int MaxExtent = 255;
    public const int MinSweptExtent = MinExtent + 1;
    public const int MinFadeTicks = 0;
    public const int MaxFadeTicks = 255;
    public const int DefaultExtent = 0;
    public const int CoarseExtent = 0xF1;
    public const int PeakPhase = 0x40;
    public const int StartPhase = 0;
    private const int SignBit = 0x80;
    private const int FallingQuarterBit = 0x40;
    private const int TriangleShift = 2;
    private const int CoarseMultiplierMask = 0x0F;

    public static readonly VibratoSetting[] Settings = Enum.GetValues<VibratoSetting>();
    public static readonly ValueRange ExtentRange = new(MinExtent, MaxExtent);
    public static readonly ValueRange SweptExtentRange = new(MinSweptExtent, MaxExtent);
    public static readonly ValueRange FadeTicksRange = new(MinFadeTicks, MaxFadeTicks);

    // The range one of the three accepts.
    public static ValueRange Range(VibratoSetting setting)
    {
        return setting switch
        {
            VibratoSetting.Rate => SnesSweep.RateRange,
            VibratoSetting.Extent => SweptExtentRange,
            _ => FadeTicksRange,
        };
    }

    // How much wider the sweep gets on each tick of a fade: the extent over the fade's length, in whole numbers.
    public static int FadeStep(int extent, int fadeTicks)
    {
        return fadeTicks == MinFadeTicks ? 0 : extent / fadeTicks;
    }

    // The longest fade the row at an index may hold: none where another row that is on already fades, and its own extent otherwise.
    public static int MaxFadeIn(ImmutableArray<VibratoRow> rows, int rowIndex)
    {
        return IsFadeTaken(rows, rowIndex) ? MinFadeTicks : Math.Min(MaxFadeTicks, rows[rowIndex].Extent);
    }

    // Whether a row that is on, other than the one at an index, already fades, which leaves that one no fade to play.
    public static bool IsFadeTaken(ImmutableArray<VibratoRow> rows, int rowIndex)
    {
        return Enumerable.Range(0, rows.Length).Any(index => index != rowIndex && rows[index].IsFading);
    }

    // The rows with one of them turned on or off, one turned on losing its fade where another row already fades.
    public static ImmutableArray<VibratoRow> WithRowOff(ImmutableArray<VibratoRow> rows, int rowIndex, bool isOff)
    {
        var row = rows[rowIndex] with { IsOff = isOff };
        return rows.SetItem(rowIndex, !isOff && IsFadeTaken(rows, rowIndex) ? row with { FadeTicks = MinFadeTicks } : row);
    }

    // The shallowest a row may be: no shallower than its own fade is long.
    public static int MinExtentOf(VibratoRow row)
    {
        return Math.Max(MinSweptExtent, row.FadeTicks);
    }

    // The extent after some ticks of a fade have run: a whole number of steps up from nothing, and the exact extent once the fade's length is reached.
    public static int FadedExtent(int extent, int fadeTicks, int steps)
    {
        return steps >= fadeTicks ? extent : (FadeStep(extent, fadeTicks) * steps) & byte.MaxValue;
    }

    // Rows with every value held to its range, at most one row that is on fading, and no fade longer than the extent it widens into.
    public static ImmutableArray<VibratoRow> Sanitized(ImmutableArray<VibratoRow> rows)
    {
        var sanitizedRows = ImmutableArray.CreateBuilder<VibratoRow>(rows.Length);
        bool isFadeTaken = false;
        foreach (var row in rows)
        {
            int extent = ClampToRange(row.Extent, VibratoSetting.Extent);

            // The row with its values in range, its fade dropped where it is on and one in front of it that is on already fades.
            var sanitizedRow = row with
            {
                Rate = ClampToRange(row.Rate, VibratoSetting.Rate),
                Extent = extent,
                FadeTicks = isFadeTaken && !row.IsOff ? MinFadeTicks : Math.Min(ClampToRange(row.FadeTicks, VibratoSetting.Fade), extent),
            };
            isFadeTaken |= sanitizedRow.IsFading;
            sanitizedRows.Add(sanitizedRow);
        }

        return sanitizedRows.MoveToImmutable();
    }

    // The phase a sweep reaches some steps on from a phase, wrapping round at the end of each cycle.
    public static int PhaseAfter(int phase, int rate, int steps)
    {
        return (phase + rate * steps) & byte.MaxValue;
    }

    // The magnitude of the triangle the driver makes of an 8-bit phase, from zero up to the byte's top, its sign being whether the phase is rising.
    public static int TriangleAt(int phase)
    {
        int shiftedPhase = (phase << TriangleShift) & byte.MaxValue;
        return (phase & FallingQuarterBit) != 0 ? shiftedPhase ^ byte.MaxValue : shiftedPhase;
    }

    // Whether the sweep is above the note at a phase, which is the first half of each cycle.
    public static bool IsRisingAt(int phase)
    {
        return (phase & SignBit) == 0;
    }

    // The signed offset a phase and an extent add to the note value, in fine-tune steps.
    public static int OffsetAt(int phase, int extent)
    {
        int triangle = TriangleAt(phase);
        int magnitude = extent < CoarseExtent ? (extent * triangle) >> ByteUnits.BitsPerByte : (extent & CoarseMultiplierMask) * triangle;
        return IsRisingAt(phase) ? magnitude : -magnitude;
    }

    // How far above the note the sweep reaches at its peak, in fine-tune steps.
    public static int PeakOffset(int extent)
    {
        return OffsetAt(PeakPhase, extent);
    }

    // How wide the sweep is either side of the note, in cents.
    public static double PeakCents(int extent)
    {
        return PeakOffset(extent) * (double)SnesPitch.CentsPerSemitone / SnesPitch.FineTuneStepsPerSemitone;
    }

    // The extent whose sweep reaches nearest a width either side of the note, in semitones, the shallowest of two that reach it equally.
    public static int ExtentReaching(double peakSemitones)
    {
        return SnesSweep.NearestSetting(SweptExtentRange, extent => PeakOffset(extent), peakSemitones * SnesPitch.FineTuneStepsPerSemitone);
    }

    // A value held to the range of one of the three.
    private static int ClampToRange(int value, VibratoSetting setting)
    {
        return Range(setting).Clamp(value);
    }
}
