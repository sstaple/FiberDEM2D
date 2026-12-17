using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using FDEMCore.FxTMesh.Geometry;
using FDEMCore.FxTMesh.Meshing.Elements;

namespace RandomRVEGenerator;

internal sealed class FxTFiberMatrixDetail
{
    private static readonly Point2D LeftFiber = new(0.22, 0.68);
    private static readonly Point2D RightFiber = new(0.90, 0.60);
    private static readonly Point2D LowerFiber = new(0.33, -0.06);
    private const double LeftRadius = 0.31;
    private const double RightRadius = 0.245;
    private const double LowerRadius = 0.29;

    // The arc midpoint between the two centerline directions is the matrix triangle's corner.
    private static readonly Point2D LeftMatrixCorner =
        ElementBuilderBase.FiberSurfaceArcPoint(LeftFiber, RightFiber, LowerFiber, LeftRadius, 0.5);
    private static readonly Point2D RightMatrixCorner =
        ElementBuilderBase.FiberSurfaceArcPoint(RightFiber, LeftFiber, LowerFiber, RightRadius, 0.5);
    private static readonly Point2D LowerMatrixCorner =
        ElementBuilderBase.FiberSurfaceArcPoint(LowerFiber, LeftFiber, RightFiber, LowerRadius, 0.5);
    private static readonly Point2D LeftQuadTop = OnCircle(LeftFiber, LeftRadius, 22);
    private static readonly Point2D RightQuadTop = OnCircle(RightFiber, RightRadius, 150);

    private readonly Point2D[] leftSector;
    private readonly Point2D[] rightSector;
    private readonly Point2D[] matrixQuad;
    private readonly Point2D[] matrixTriangle;
    private readonly Point2D[] nodes;

    public FxTFiberMatrixDetail(IElementBuilder builder, Point2D[] referenceQuad)
    {
        Point2D[] leftArc = SampleArc(LeftSurface);
        Point2D[] rightArc = SampleArc(RightSurface);
        leftSector = [LeftFiber, .. leftArc];
        rightSector = [RightFiber, .. rightArc];
        matrixQuad = [.. leftArc, .. rightArc.Reverse()];
        matrixTriangle = [leftArc[0], rightArc[0], LowerMatrixCorner];

        var leftFiberElement = builder.BuildFiberTriangle(LeftFiber, leftArc[0], leftArc[^1], LeftRadius);
        var rightFiberElement = builder.BuildFiberTriangle(RightFiber, rightArc[0], rightArc[^1], RightRadius);
        var matrixTriangleElement = builder.BuildInteriorMatrixTriangle(matrixTriangle[0], matrixTriangle[1], matrixTriangle[2]);

        // Wrap the reference quad's nodes between the two fiber arcs so the example shares their edge nodes.
        var quadNodes = referenceQuad.Select(point =>
            (1 - point.X) * LeftSurface(point.Y) + point.X * RightSurface(point.Y));

        nodes = leftFiberElement.Nodes.Concat(rightFiberElement.Nodes).Concat(matrixTriangleElement.Nodes)
            .Concat(quadNodes).DistinctBy(point => (Math.Round(point.X, 10), Math.Round(point.Y, 10))).ToArray();
    }

    public void Draw(Graphics graphics, RectangleF bounds, float dotRadius)
    {
        GraphicsState state = graphics.Save();
        try
        {
            graphics.SetClip(bounds, CombineMode.Intersect);
            using var background = new SolidBrush(Color.FromArgb(249, 235, 198));
            using var fiber = new SolidBrush(Color.FromArgb(169, 176, 185));
            using var fiberElement = new SolidBrush(Color.FromArgb(137, 146, 157));
            using var quad = new SolidBrush(Color.FromArgb(244, 214, 137));
            using var triangle = new SolidBrush(Color.FromArgb(237, 184, 73));
            using var outline = new Pen(Color.FromArgb(53, 54, 57), Math.Max(1, dotRadius / 2));

            graphics.FillRectangle(background, bounds);
            DrawFiber(LeftFiber, LeftRadius);
            DrawFiber(RightFiber, RightRadius);
            DrawFiber(LowerFiber, LowerRadius);
            DrawElement(leftSector, fiberElement);
            DrawElement(rightSector, fiberElement);
            DrawElement(matrixQuad, quad);
            DrawElement(matrixTriangle, triangle);

            foreach (Point2D node in nodes)
            {
                PointF point = Screen(node);
                graphics.FillEllipse(Brushes.Black, point.X - dotRadius, point.Y - dotRadius, 2 * dotRadius, 2 * dotRadius);
            }

            void DrawFiber(Point2D center, double radius)
            {
                PointF point = Screen(center);
                float r = (float)radius * bounds.Width;
                graphics.FillEllipse(fiber, point.X - r, point.Y - r, 2 * r, 2 * r);
            }

            void DrawElement(Point2D[] perimeter, Brush fill)
            {
                PointF[] points = Array.ConvertAll(perimeter, Screen);
                graphics.FillPolygon(fill, points);
                graphics.DrawPolygon(outline, points);
            }
        }
        finally
        {
            graphics.Restore(state);
        }

        graphics.DrawRectangle(SystemPens.ControlDark, bounds.X, bounds.Y, bounds.Width, bounds.Height);

        PointF Screen(Point2D point) => new(bounds.Left + (float)point.X * bounds.Width,
            bounds.Bottom - (float)point.Y * bounds.Height);
    }

    private static Point2D[] SampleArc(Func<double, Point2D> surface)
    {
        const int segments = 20;
        return Enumerable.Range(0, segments + 1).Select(index => surface(index / (double)segments)).ToArray();
    }

    private static Point2D LeftSurface(double position) =>
        ElementBuilderBase.FiberSurfaceArcPoint(LeftFiber, LeftMatrixCorner, LeftQuadTop, LeftRadius, position);

    private static Point2D RightSurface(double position) =>
        ElementBuilderBase.FiberSurfaceArcPoint(RightFiber, RightMatrixCorner, RightQuadTop, RightRadius, position);

    private static Point2D OnCircle(Point2D center, double radius, double degrees)
    {
        double radians = degrees * Math.PI / 180;
        return new Point2D(center.X + radius * Math.Cos(radians), center.Y + radius * Math.Sin(radians));
    }
}
