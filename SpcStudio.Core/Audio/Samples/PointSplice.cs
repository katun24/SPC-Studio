namespace SpcStudio.Audio;

// Runs of points cut and joined: a run taken out and another put in its place, and a run lengthened with silence before or after it.
public static class PointSplice
{
    // The points with a run taken out and another put in its place.
    public static short[] Replaced(short[] points, int firstPoint, int removedCount, short[] replacement)
    {
        var splicedPoints = new short[points.Length - removedCount + replacement.Length];
        points.AsSpan(0, firstPoint).CopyTo(splicedPoints);
        replacement.CopyTo(splicedPoints.AsSpan(firstPoint));
        points.AsSpan(firstPoint + removedCount).CopyTo(splicedPoints.AsSpan(firstPoint + replacement.Length));
        return splicedPoints;
    }

    // The points lengthened with silence at their end to a count, or as they are where they are that long already.
    public static short[] PaddedTo(short[] points, int pointCount)
    {
        return points.Length >= pointCount ? points : [.. points, .. new short[pointCount - points.Length]];
    }

    // The points with silence before them, so that their first stands at a point.
    public static short[] StartingAt(short[] points, int firstPoint)
    {
        return [.. new short[firstPoint], .. points];
    }
}
