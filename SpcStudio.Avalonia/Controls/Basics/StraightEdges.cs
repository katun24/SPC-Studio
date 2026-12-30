using Avalonia;
using Avalonia.Media;

namespace SpcStudio.Controls;

// The shapes drawn as straight edges through points in order: a lane region's band, the ruler's flags and playback marker head, the envelope graph's
// curve and the area under it, and a note's blocks, its ramps and its sweeps' waves.
public static class StraightEdges
{
    private const double MaxRoundedEdgeShare = 0.5;

    // A filled shape whose edge runs straight through the corners in order and back to the first.
    public static StreamGeometry Filled(params Point[] corners)
    {
        return GeometryOf(context => AddFilled(context, corners));
    }

    // A filled shape whose edge runs straight through the corners in order, with its first and last corner rounded by a share of the edge between the two.
    public static StreamGeometry FilledWithRoundedStart(double roundedShare, params Point[] corners)
    {
        return GeometryOf(context => AddFilledWithRoundedStart(context, corners, roundedShare));
    }

    // An open line running straight through the points in order.
    public static StreamGeometry Line(IReadOnlyList<Point> points)
    {
        return GeometryOf(context => AddLine(context, points));
    }

    // Adds to a geometry being drawn a filled figure whose edge runs straight through the corners in order and back to the first.
    public static void AddFilled(StreamGeometryContext context, IReadOnlyList<Point> corners)
    {
        context.BeginFigure(corners[0], isFilled: true);
        LineToEachAfterFirst(context, corners);
        context.EndFigure(isClosed: true);
    }

    // Adds to a geometry being drawn a filled figure with its first and last corner rounded by a share of the edge between the two, a share of zero rounding neither.
    public static void AddFilledWithRoundedStart(StreamGeometryContext context, IReadOnlyList<Point> corners, double roundedShare)
    {
        if (roundedShare == 0)
        {
            AddFilled(context, corners);
            return;
        }

        var (firstCorner, lastCorner) = (corners[0], corners[^1]);
        double radius = Point.Distance(firstCorner, lastCorner) * roundedShare;
        var straightEdge = corners.ToArray();
        straightEdge[0] = PointToward(firstCorner, corners[1], radius);
        straightEdge[^1] = PointToward(lastCorner, corners[^2], radius);
        context.BeginFigure(PointToward(firstCorner, lastCorner, radius), isFilled: true);
        context.QuadraticBezierTo(firstCorner, straightEdge[0]);
        LineToEachAfterFirst(context, straightEdge);
        context.QuadraticBezierTo(lastCorner, PointToward(lastCorner, firstCorner, radius));
        context.EndFigure(isClosed: true);
    }

    // Adds to a geometry being drawn an open line running straight through the points in order.
    public static void AddLine(StreamGeometryContext context, IReadOnlyList<Point> points)
    {
        context.BeginFigure(points[0], isFilled: false);
        LineToEachAfterFirst(context, points);
        context.EndFigure(isClosed: false);
    }

    // A geometry holding whatever the drawing adds to it.
    private static StreamGeometry GeometryOf(Action<StreamGeometryContext> draw)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            draw(context);
        }

        return geometry;
    }

    // The point a distance along the straight edge from one corner toward another, never past the most of an edge a rounding takes.
    private static Point PointToward(Point from, Point to, double distance)
    {
        double edgeLength = Point.Distance(from, to);
        return edgeLength == 0 ? from : from + (to - from) * Math.Min(distance / edgeLength, MaxRoundedEdgeShare);
    }

    // Runs the figure begun at the first point straight on through every point after it.
    private static void LineToEachAfterFirst(StreamGeometryContext context, IReadOnlyList<Point> points)
    {
        for (int index = 1; index < points.Count; index++)
        {
            context.LineTo(points[index]);
        }
    }
}
