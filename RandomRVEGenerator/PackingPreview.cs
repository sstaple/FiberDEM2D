#nullable enable

using System;
using System.Collections.Generic;
using System.Drawing;
using FDEMCore;
using FDEMPackingViewer;

namespace RandomRVEGenerator;

internal sealed class PackingPreview : PackingView
{
    public PackingPreview()
    {
        EmptyMessage = "Seed a packing to preview it.";
    }

    protected override Color FiberColor => Color.FromArgb(210, 183, 183, 183);
    protected override Color ProjectionColor => Color.FromArgb(190, 120, 120, 120);

    public void ShowPacking(RandomPack? packing, bool isSeed = false)
    {
        if (packing == null)
        {
            SetPacking(null, Array.Empty<PackingCircle>());
            return;
        }

        PackingGrid? grid = packing.PlacementGrid is { } placement ?
            new PackingGrid(new PackingBounds(0, 0, placement.Width, placement.Height), placement.Subdivisions, placement.Inset) :
            null;
        SetPacking(new PackingBounds(0, 0, packing.Width, packing.Height), CapturePacking(packing, isSeed), grid);
    }

    public static IReadOnlyList<PackingCircle> CapturePacking(RandomPack packing, bool isSeed = false)
    {
        var circles = new List<PackingCircle>(packing.LFibers.Count);
        foreach (Fiber fiber in packing.LFibers)
        {
            var circle = new PackingCircle(fiber.CurrentPosition[1], fiber.CurrentPosition[2], fiber.Radius);
            circles.Add(circle);
            if (isSeed)
            {
                AddPeriodicImages(circles, circle, packing);
            }
            else if (fiber.HasProjectedFibers)
            {
                foreach (ProjectedFiber image in fiber.ProjectedFibers)
                    circles.Add(new PackingCircle(image.CurrentPosition[1], image.CurrentPosition[2], fiber.Radius, true));
            }
        }

        return circles;
    }

    public void ShowLiveFrame(IReadOnlyList<PackingCircle> frame) => UpdatePackingCircles(frame);

    public static IReadOnlyList<PackingCircle> CaptureLiveFrame(RandomPack packing, IReadOnlyList<Fiber> solverFibers)
    {
        var circles = new List<PackingCircle>(solverFibers.Count);
        bool periodicY = packing.BoundaryTypes[1] == BoundaryType.Periodic;
        bool periodicZ = packing.BoundaryTypes[2] == BoundaryType.Periodic;
        for (int i = 0; i < solverFibers.Count; i++)
        {
            double[] position = solverFibers[i].CurrentPosition;
            double y = position[1];
            double z = position[2];
            if (!double.IsFinite(y) || !double.IsFinite(z))
                continue;

            // The solver's contact copies can precede its last position correction.
            // Draw from the completed centers and the original, unexpanded radii.
            var circle = new PackingCircle(periodicY ? Wrap(y, packing.Width) : y,
                periodicZ ? Wrap(z, packing.Height) : z, packing.LFibers[i].Radius);
            circles.Add(circle);
            AddPeriodicImages(circles, circle, packing);
        }
        return circles;
    }

    private static double Wrap(double center, double length)
    {
        if (center >= 0 && center <= length)
            return center;

        double wrapped = center % length;
        return wrapped < 0 ? wrapped + length : wrapped;
    }

    private static void AddPeriodicImages(List<PackingCircle> circles, PackingCircle fiber, RandomPack packing)
    {
        var (yMin, yMax) = ImageRange(fiber.Y, fiber.Radius, packing.Width,
            packing.BoundaryTypes[1] == BoundaryType.Periodic);
        var (zMin, zMax) = ImageRange(fiber.Z, fiber.Radius, packing.Height,
            packing.BoundaryTypes[2] == BoundaryType.Periodic);

        for (int y = yMin; y <= yMax; y++)
        {
            for (int z = zMin; z <= zMax; z++)
            {
                if (y != 0 || z != 0)
                    circles.Add(new PackingCircle(fiber.Y + y * packing.Width, fiber.Z + z * packing.Height, fiber.Radius, true));
            }
        }
    }

    private static (int Min, int Max) ImageRange(double center, double radius, double length, bool periodic) =>
        periodic
            ? ((int)Math.Ceiling((-center - radius) / length), (int)Math.Floor((length - center + radius) / length))
            : (0, 0);
}
