namespace SpcStudio.Audio;

// Runs of points sounded together: added point by point from their first, as long as the longest, and the sum turned down only as far as it needs to
// be to fit a point.
public static class PointMix
{
    private const double UnchangedLevel = 1.0;

    // The runs added together, each from its first point and each read only as it is added, the sum scaled down to fit where its loudest point would not.
    public static short[] Summed(IEnumerable<short[]> runs)
    {
        return SummedAlike([runs])[0];
    }

    // Each channel's runs added together, each from its first point and each read only as it is added, every channel's sum scaled down by the one amount
    // that fits the loudest point of them all where it would not fit.
    public static short[][] SummedAlike(IReadOnlyList<IEnumerable<short[]>> runsOfEachChannel)
    {
        int[][] sumsOfEachChannel = [.. runsOfEachChannel.Select(SumOf)];
        double peak = sumsOfEachChannel.Max(sums => DspPoint.PeakOf<int>(sums));
        double multiplier = peak > short.MaxValue ? short.MaxValue / peak : UnchangedLevel;
        return [.. sumsOfEachChannel.Select(sums => Scaled(sums, multiplier))];
    }

    // The runs added point by point from their first, as long as the longest.
    private static int[] SumOf(IEnumerable<short[]> runs)
    {
        var sums = Array.Empty<int>();
        foreach (var run in runs)
        {
            if (run.Length > sums.Length)
            {
                Array.Resize(ref sums, run.Length);
            }

            for (int i = 0; i < run.Length; i++)
            {
                sums[i] += run[i];
            }
        }

        return sums;
    }

    // Sums multiplied by an amount and rounded to points.
    private static short[] Scaled(int[] sums, double multiplier)
    {
        var mixed = new short[sums.Length];
        for (int i = 0; i < sums.Length; i++)
        {
            mixed[i] = DspPoint.Rounded(sums[i] * multiplier);
        }

        return mixed;
    }
}
