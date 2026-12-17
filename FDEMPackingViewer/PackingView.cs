using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace FDEMPackingViewer;

public readonly record struct PackingCircle(double Y, double Z, double Radius, bool IsProjected = false);

public readonly record struct PackingBounds(double Y, double Z, double Width, double Height)
{
    public double Right => Y + Width;
    public double Top => Z + Height;

    public bool ContainsCenter(PackingCircle circle) =>
        circle.Y >= Y && circle.Y <= Right && circle.Z >= Z && circle.Z <= Top;
}

public readonly record struct PackingGrid(PackingBounds Bounds, int Subdivisions, double Inset);

public class PackingView : Control
{
    private readonly ContextMenuStrip menu = new();
    private IReadOnlyList<PackingCircle> circles = Array.Empty<PackingCircle>();
    private PackingBounds? cell;
    private PackingGrid? grid;
    private PackingBounds? extent;
    private bool showPlacementGrid;
    private bool hasProjections;
    private double zoom = 1;
    private PointF offset;
    private Point? dragPoint;

    public PackingView()
    {
        AccessibleName = "Packing viewer, Y–Z cross-section";
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;
        menu.Items.Add("Fit to View", null, (_, _) => FitToView());
        menu.Items.Add("Copy Image", null, (_, _) => CopyImage());
        ContextMenuStrip = menu;
    }

    protected virtual Color FiberColor => Color.FromArgb(178, 36, 103, 155);
    protected virtual Color ProjectionColor => Color.FromArgb(145, 180, 91, 29);
    protected virtual bool DragToPan => false;

    [DefaultValue("Open a packing to view it.")]
    public string EmptyMessage { get; set; } = "Open a packing to view it.";

    [DefaultValue(false)]
    public bool ShowPlacementGrid
    {
        get => showPlacementGrid;
        set
        {
            showPlacementGrid = value;
            UpdateExtent();
            FitToView();
        }
    }

    public void SetPacking(PackingBounds? cellBounds, IReadOnlyList<PackingCircle> fibers, PackingGrid? placementGrid = null)
    {
        cell = cellBounds;
        circles = fibers;
        grid = placementGrid;
        hasProjections = fibers.Any(fiber => fiber.IsProjected);

        UpdateExtent();
        FitToView();
    }

    /// <summary>Updates a playback frame while retaining the seeded extent and the user's zoom.</summary>
    protected void UpdatePackingCircles(IReadOnlyList<PackingCircle> fibers)
    {
        circles = fibers;
        hasProjections |= fibers.Any(fiber => fiber.IsProjected);
        Invalidate();
    }

    private void UpdateExtent()
    {
        extent = cell;
        foreach (PackingCircle fiber in circles)
        {
            double diameter = 2 * fiber.Radius;
            ExtendView(new PackingBounds(fiber.Y - fiber.Radius, fiber.Z - fiber.Radius, diameter, diameter));
        }
        if (ShowPlacementGrid && grid is { } placement)
            ExtendView(placement.Bounds);
    }

    private void ExtendView(PackingBounds bounds)
    {
        if (extent is not { } current)
        {
            extent = bounds;
            return;
        }

        double left = Math.Min(current.Y, bounds.Y);
        double bottom = Math.Min(current.Z, bounds.Z);
        extent = new PackingBounds(left, bottom, Math.Max(current.Right, bounds.Right) - left,
            Math.Max(current.Top, bounds.Top) - bottom);
    }

    protected void SetViewBounds(PackingBounds? bounds)
    {
        extent = bounds;
        FitToView();
    }

    public void FitToView()
    {
        zoom = 1;
        offset = PointF.Empty;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Focus();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && !DragToPan)
            FitToView();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!DragToPan || extent == null || e.Button != MouseButtons.Left)
            return;

        dragPoint = e.Location;
        Capture = true;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragPoint is not { } previous)
            return;

        offset.X += e.X - previous.X;
        offset.Y += e.Y - previous.Y;
        dragPoint = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && dragPoint != null)
            Capture = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture || dragPoint == null)
            return;

        dragPoint = null;
        Cursor = Cursors.Default;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (extent == null)
            return;

        double newZoom = Math.Clamp(zoom * Math.Pow(1.15, e.Delta / 120.0), 1, 80);
        if (newZoom == 1)
        {
            FitToView();
            return;
        }

        var center = ViewportCenter;
        float anchorX = e.X - center.X;
        float anchorY = e.Y - center.Y;
        float ratio = (float)(newZoom / zoom);
        offset = new PointF(anchorX + (offset.X - anchorX) * ratio, anchorY + (offset.Y - anchorY) * ratio);
        zoom = newZoom;
        Invalidate();
    }

    private PointF ViewportCenter =>
        new(ClientSize.Width / 2f, (ClientSize.Height + LegendHeight) / 2f);

    private int LegendHeight => hasProjections ? Font.Height + LogicalToDeviceUnits(8) : 0;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (extent is not { Width: > 0, Height: > 0 } bounds)
        {
            TextRenderer.DrawText(e.Graphics, EmptyMessage, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
                TextFormatFlags.NoPrefix);
            return;
        }

        int padding = LogicalToDeviceUnits(24);
        int width = ClientSize.Width - 2 * padding;
        int height = ClientSize.Height - LegendHeight - 2 * padding;
        if (width <= 0 || height <= 0)
            return;

        double scale = Math.Min(width / bounds.Width, height / bounds.Height) * zoom;
        var center = ViewportCenter;
        var transform = new ViewTransform(bounds.Y + bounds.Width / 2, bounds.Z + bounds.Height / 2,
            center.X + offset.X, center.Y + offset.Y, scale);

        Graphics graphics = e.Graphics;
        GraphicsState state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        // The viewport clips at the window edge only. Periodic circles can extend past the cell.
        graphics.SetClip(new Rectangle(0, LegendHeight, ClientSize.Width, ClientSize.Height - LegendHeight),
            CombineMode.Intersect);
        DrawContent(graphics, transform);
        graphics.Restore(state);

        if (hasProjections)
        {
            int left = DrawLegendItem(graphics, LogicalToDeviceUnits(8), FiberColor, "Fibers");
            DrawLegendItem(graphics, left + LogicalToDeviceUnits(12), ProjectionColor, "Projected fibers");
        }
    }

    protected virtual void DrawContent(Graphics graphics, ViewTransform transform)
    {
        if (ShowPlacementGrid && grid is { } placement)
            DrawGrid(graphics, transform, placement, outline: cell != placement.Bounds);

        using (var projected = new SolidBrush(ProjectionColor))
        using (var primary = new SolidBrush(FiberColor))
        {
            DrawCircles(graphics, transform, projected, projectedOnly: true);
            DrawCircles(graphics, transform, primary, projectedOnly: false);
        }

        if (cell is { } boundary)
        {
            RectangleF rectangle = transform.ToScreen(boundary);
            using var pen = new Pen(ForeColor, 1.4f) { DashStyle = DashStyle.Dot };
            graphics.DrawRectangle(pen, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
            TextRenderer.DrawText(graphics, "Y", Font,
                new Point((int)rectangle.Right - Font.Height, (int)rectangle.Bottom + 2), ForeColor);
            TextRenderer.DrawText(graphics, "Z", Font,
                new Point((int)rectangle.Left - Font.Height, (int)rectangle.Top), ForeColor);
        }
    }

    private void DrawCircles(Graphics graphics, ViewTransform transform, Brush brush, bool projectedOnly)
    {
        foreach (PackingCircle circle in circles)
        {
            if (circle.IsProjected != projectedOnly)
                continue;

            double diameter = 2 * circle.Radius;
            RectangleF area = transform.ToScreen(new PackingBounds(circle.Y - circle.Radius, circle.Z - circle.Radius,
                diameter, diameter));
            graphics.FillEllipse(brush, area);
        }
    }

    private static void DrawGrid(Graphics graphics, ViewTransform transform, PackingGrid placement, bool outline)
    {
        PackingBounds bounds = placement.Bounds;
        RectangleF gridRect = transform.ToScreen(bounds);
        double cellWidth = bounds.Width / placement.Subdivisions;
        double cellHeight = bounds.Height / placement.Subdivisions;
        using var lines = new Pen(Color.SlateGray) { DashStyle = DashStyle.Dash };

        if (outline)
            graphics.DrawRectangle(lines, gridRect.X, gridRect.Y, gridRect.Width, gridRect.Height);
        for (int i = 1; i < placement.Subdivisions; i++)
        {
            PointF division = transform.ToScreen(bounds.Y + i * cellWidth, bounds.Z + i * cellHeight);
            graphics.DrawLine(lines, division.X, gridRect.Top, division.X, gridRect.Bottom);
            graphics.DrawLine(lines, gridRect.Left, division.Y, gridRect.Right, division.Y);
        }

        if (placement.Inset <= 0 || Math.Min(cellWidth, cellHeight) * transform.Scale < 6)
            return;

        double innerWidth = cellWidth - 2 * placement.Inset;
        double innerHeight = cellHeight - 2 * placement.Inset;
        using var inset = new Pen(Color.FromArgb(130, Color.SlateGray));
        for (int y = 0; y < placement.Subdivisions; y++)
        {
            for (int z = 0; z < placement.Subdivisions; z++)
            {
                // In the existing placer, reversed sampling endpoints still define an interval.
                double startY = bounds.Y + y * cellWidth + placement.Inset + Math.Min(0, innerWidth);
                double startZ = bounds.Z + z * cellHeight + placement.Inset + Math.Min(0, innerHeight);
                RectangleF box = transform.ToScreen(new PackingBounds(startY, startZ, Math.Abs(innerWidth),
                    Math.Abs(innerHeight)));
                graphics.DrawRectangle(inset, box.X, box.Y, box.Width, box.Height);
            }
        }
    }

    private int DrawLegendItem(Graphics graphics, int left, Color color, string text)
    {
        int size = LogicalToDeviceUnits(9);
        int textX = left + size + LogicalToDeviceUnits(4);
        using var swatch = new SolidBrush(Color.FromArgb(255, color));
        graphics.FillEllipse(swatch, left, (LegendHeight - size) / 2, size, size);
        TextRenderer.DrawText(graphics, text, Font, new Point(textX, LogicalToDeviceUnits(3)), ForeColor,
            TextFormatFlags.NoPadding);
        return textX + TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
    }

    public void CopyImage()
    {
        if (extent == null || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            return;

        using var bitmap = new Bitmap(ClientSize.Width, ClientSize.Height);
        DrawToBitmap(bitmap, ClientRectangle);
        Clipboard.SetImage(bitmap);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            menu.Dispose();
        base.Dispose(disposing);
    }

    protected readonly record struct ViewTransform(double Y, double Z, float X, float ScreenY, double Scale)
    {
        public PointF ToScreen(double y, double z) =>
            new(X + (float)((y - Y) * Scale), ScreenY - (float)((z - Z) * Scale));

        public RectangleF ToScreen(PackingBounds bounds) =>
            new(ToScreen(bounds.Y, bounds.Top), new SizeF((float)(bounds.Width * Scale), (float)(bounds.Height * Scale)));
    }
}
