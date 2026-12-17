#nullable enable

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FDEMCore.FxTMesh.Geometry;
using FDEMCore.FxTMesh.Meshing;
using FDEMCore.FxTMesh.Meshing.Elements;

namespace RandomRVEGenerator;

internal sealed class FxTElementFamilyDiagram : Control
{
    private Point2D[] triangle = [];
    private Point2D[] quadrilateral = [];
    private int intervalsPerEdge;
    private FxTFiberMatrixDetail? fiberMatrixDetail;

    public FxTElementFamilyDiagram()
    {
        Size = new Size(328, 256);
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Margin = new Padding(3, 6, 3, 8);
        BackColor = SystemColors.Window;
        AccessibleName = "FxT element family diagrams";
        AccessibleRole = AccessibleRole.Graphic;
        TabStop = false;
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    public void ShowFamily(FxTElementFamily? family)
    {
        if (family is { } selected && Enum.IsDefined(selected))
        {
            IElementBuilder builder = ElementBuilderProvider.Create(selected);
            intervalsPerEdge = builder.GetNNodesPerSideOfElement() - 1;
            triangle = builder.BuildInteriorMatrixTriangle(new(0, 0), new(1, 0), new(0.5, 0.866)).Nodes;

            // Two straight reference edges use the same node order as the selected family.
            Point2D[] bottom = builder.BuildInteriorMatrixTriangle(new(0.5, -1), new(1, 0), new(0, 0)).Nodes;
            Point2D[] top = builder.BuildInteriorMatrixTriangle(new(0.5, 2), new(0, 1), new(1, 1)).Nodes;
            quadrilateral = builder.BuildMatrixQuad(bottom, top, isEdgeCCW: true).Nodes;
            fiberMatrixDetail = new FxTFiberMatrixDetail(builder, quadrilateral);
            AccessibleDescription = $"Triangle with {triangle.Length} nodes. Quadrilateral with {quadrilateral.Length} nodes. " +
                "The fiber and matrix example shows two curved fiber triangles, a matrix quadrilateral, and a matrix triangle.";
        }
        else
        {
            triangle = [];
            quadrilateral = [];
            fiberMatrixDetail = null;
            AccessibleDescription = "No diagram is available for this element family.";
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2)
            return;

        Graphics graphics = e.Graphics;
        graphics.DrawRectangle(SystemPens.ControlDark, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        if (fiberMatrixDetail == null)
        {
            graphics.DrawString(AccessibleDescription, Font, SystemBrushes.WindowText, ClientRectangle, centered);
            return;
        }

        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        float padding = 10 * scale;
        float labelHeight = Font.Height + 4 * scale;
        float familyWidth = ClientSize.Width * 0.42f;
        float detailWidth = ClientSize.Width - familyWidth;
        float rowHeight = ClientSize.Height / 2f;
        float radius = 3.6f * scale;
        DrawElement(triangle, 3, "Triangle", 0);
        DrawElement(quadrilateral, 4, "Quadrilateral", rowHeight);

        graphics.DrawLine(SystemPens.ControlDark, familyWidth, padding, familyWidth, ClientSize.Height - padding);
        graphics.DrawString("Fiber–matrix detail", Font, SystemBrushes.WindowText,
            new RectangleF(familyWidth, padding, detailWidth, labelHeight), centered);

        float detailTop = labelHeight + 2 * padding;
        float detailSize = Math.Min(detailWidth - 2 * padding, ClientSize.Height - detailTop - padding);
        if (detailSize > 0)
        {
            var detailBounds = new RectangleF(familyWidth + (detailWidth - detailSize) / 2, detailTop, detailSize, detailSize);
            fiberMatrixDetail.Draw(graphics, detailBounds, 2.7f * scale);
        }

        void DrawElement(Point2D[] nodes, int cornerCount, string name, float rowTop)
        {
            graphics.DrawString($"{name} · {nodes.Length} nodes", Font, SystemBrushes.WindowText,
                new RectangleF(0, rowTop + padding, familyWidth, labelHeight), centered);

            float shapeSize = Math.Min(familyWidth - 2 * padding, rowHeight - labelHeight - 2.5f * padding);
            if (shapeSize <= 0)
                return;

            float left = (familyWidth - shapeSize) / 2;
            float top = rowTop + labelHeight + 1.5f * padding;
            PointF Screen(Point2D point) => new(left + (float)point.X * shapeSize, top + (1 - (float)point.Y) * shapeSize);
            var corners = new PointF[cornerCount];
            for (int i = 0; i < corners.Length; i++)
                corners[i] = Screen(nodes[i * intervalsPerEdge]);

            graphics.DrawPolygon(SystemPens.WindowText, corners);

            foreach (Point2D node in nodes)
            {
                PointF center = Screen(node);
                graphics.FillEllipse(SystemBrushes.WindowText, center.X - radius, center.Y - radius, 2 * radius, 2 * radius);
            }
        }
    }
}
