#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using FDEMCore.FxTMesh.Geometry;
using FDEMCore.FxTMesh.Meshing;
using FDEMCore.FxTMesh.Meshing.Elements;
using FDEMPackingViewer;

namespace RandomRVEGenerator;

internal sealed class FxTMeshView : PackingView
{
    internal static readonly Color MeshMatrixFill = Color.FromArgb(247, 219, 153);
    internal static readonly Color MeshFiberFill = Color.FromArgb(172, 181, 194);
    internal static readonly Color MeshCrossPlyFill = Color.FromArgb(140, 188, 180);

    private Drawing? drawing;
    private bool showNodes;

    public FxTMeshView()
    {
        AccessibleName = "FxT mesh preview";
        EmptyMessage = "Choose Build Preview to mesh the displayed packing.";
    }

    protected override bool DragToPan => true;

    [DefaultValue(false)]
    public bool ShowNodes
    {
        get => showNodes;
        set
        {
            showNodes = value;
            Invalidate();
        }
    }

    public void SetDrawing(Drawing? preview)
    {
        drawing = preview;
        SetViewBounds(preview?.Bounds);
    }

    protected override void DrawContent(Graphics graphics, ViewTransform transform)
    {
        if (drawing == null)
            return;

        RectangleF viewport = graphics.ClipBounds;
        using var matrix = new SolidBrush(MeshMatrixFill);
        using var fiber = new SolidBrush(MeshFiberFill);
        using var crossPly = new SolidBrush(MeshCrossPlyFill);
        using var outline = new Pen(Color.FromArgb(53, 58, 64), 1);
        using var path = new GraphicsPath();

        // One reusable array per perimeter size. Each edge is a cubic Bézier segment.
        var triangle = new PointF[10];
        var quadrilateral = new PointF[13];
        foreach (Face face in drawing.Faces)
        {
            RectangleF area = transform.ToScreen(face.Bounds);
            area.Inflate(1, 1);
            if (!viewport.IntersectsWith(area))
                continue;

            PointF[] points = face.BezierPoints.Length == triangle.Length ? triangle : quadrilateral;
            for (int i = 0; i < points.Length; i++)
                points[i] = transform.ToScreen(face.BezierPoints[i].X, face.BezierPoints[i].Y);

            Brush fill = face.Phase switch
            {
                ElementPhase.Fiber => fiber,
                ElementPhase.Composite => crossPly,
                _ => matrix
            };
            path.Reset();
            path.AddBeziers(points);
            path.CloseFigure();
            graphics.FillPath(fill, path);
            graphics.DrawPath(outline, path);
        }

        if (ShowNodes)
        {
            int radius = LogicalToDeviceUnits(2);
            foreach (Point2D node in drawing.Mesh.GlobalNodes)
            {
                PointF point = transform.ToScreen(node.X, node.Y);
                if (viewport.Contains(point))
                    graphics.FillEllipse(Brushes.Black, point.X - radius, point.Y - radius, 2 * radius, 2 * radius);
            }
        }
    }

    internal sealed class Drawing
    {
        internal Drawing(FEMesh mesh, FxTElementFamily family)
        {
            if (mesh.GlobalNodes.Count == 0 || mesh.Elements.Count == 0)
                throw new InvalidOperationException("The mesher returned no elements.");

            Mesh = mesh;
            PackingBounds meshBounds = BoundsOf(mesh.GlobalNodes);
            int intervals = ElementBuilderProvider.Create(family).GetNNodesPerSideOfElement() - 1;
            var faces = new Face[mesh.Elements.Count];
            for (int i = 0; i < faces.Length; i++)
            {
                Element element = mesh.Elements[i];
                Point2D[] points = BuildOutline(element, intervals);
                PackingBounds faceBounds = BoundsOf(points);
                meshBounds = Union(meshBounds, faceBounds);
                faces[i] = new Face(element.Phase, points, faceBounds);
            }

            Faces = faces;
            Bounds = meshBounds;
        }

        internal FEMesh Mesh { get; }
        internal PackingBounds Bounds { get; }
        internal IReadOnlyList<Face> Faces { get; }

        private static Point2D[] BuildOutline(Element element, int intervals)
        {
            // FxT stores perimeter nodes in edge order, followed by any interior nodes.
            int edges = element.ElementName.Contains('T') ? 3 : 4;
            int perimeterCount = edges * intervals;
            Point2D[] nodes = element.Nodes;
            var outline = new Point2D[3 * edges + 1];
            outline[0] = nodes[0];
            for (int edge = 0; edge < edges; edge++)
            {
                int startIndex = edge * intervals;
                Point2D start = nodes[startIndex];
                Point2D end = nodes[(startIndex + intervals) % perimeterCount];
                (Point2D first, Point2D second) = intervals == 2
                    ? QuadraticControls(start, nodes[startIndex + 1], end)
                    : CubicControls(start, nodes[startIndex + 1], nodes[startIndex + 2], end);
                int outputIndex = 3 * edge + 1;
                outline[outputIndex] = first;
                outline[outputIndex + 1] = second;
                outline[outputIndex + 2] = end;
            }

            return outline;
        }

        private static (Point2D, Point2D) QuadraticControls(Point2D start, Point2D midpoint, Point2D end)
        {
            // Recover the quadratic control from the actual midpoint, then elevate to cubic.
            Point2D control = 2 * midpoint - 0.5 * (start + end);
            return (ElementBuilderBase.PointAlong(start, control, 2.0 / 3),
                ElementBuilderBase.PointAlong(end, control, 2.0 / 3));
        }

        private static (Point2D, Point2D) CubicControls(Point2D start, Point2D first, Point2D second, Point2D end)
        {
            // Solve the cubic Bézier equations at the two exported edge nodes (t = 1/3 and t = 2/3).
            Point2D u = (1.0 / 6) * (27 * first - 8 * start - end);
            Point2D v = (1.0 / 6) * (27 * second - start - 8 * end);
            return ((1.0 / 3) * (2 * u - v), (1.0 / 3) * (2 * v - u));
        }

        private static PackingBounds BoundsOf(IReadOnlyList<Point2D> points)
        {
            double left = points[0].X, right = left;
            double bottom = points[0].Y, top = bottom;
            for (int i = 1; i < points.Count; i++)
            {
                Point2D point = points[i];
                left = Math.Min(left, point.X);
                right = Math.Max(right, point.X);
                bottom = Math.Min(bottom, point.Y);
                top = Math.Max(top, point.Y);
            }

            return new PackingBounds(left, bottom, right - left, top - bottom);
        }

        private static PackingBounds Union(PackingBounds a, PackingBounds b)
        {
            double left = Math.Min(a.Y, b.Y);
            double bottom = Math.Min(a.Z, b.Z);
            return new PackingBounds(left, bottom, Math.Max(a.Right, b.Right) - left, Math.Max(a.Top, b.Top) - bottom);
        }
    }

    internal readonly record struct Face(ElementPhase Phase, Point2D[] BezierPoints, PackingBounds Bounds);
}
