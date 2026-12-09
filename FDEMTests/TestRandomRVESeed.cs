using System;
using System.Linq;
using FDEMCore;
using NUnit.Framework;

namespace FDEMTests
{
    public class TestRandomRVESeed
    {
        [TestCase(false)]
        [TestCase(true)]
        public void RelaxationUsesThePreparedFiberInstances(bool solidWalls)
        {
            var options = new RandomRVEGenerationOptions
            {
                FiberVolumeFraction = 0.45,
                NRows = 36,
                IsNRowsActuallyNFibers = true,
                SolidBoundaryY = solidWalls,
                SolidBoundaryZ = solidWalls,
                NFibersPerSquare = 2,
                SquareMargin = 0.4,
                NMaxSteps = 1000,
                NUndampedSteps = 250
            };
            RandomPack packing = RandomRVEGenerationService.SeedPacking(options);
            var fibers = packing.LFibers;
            Fiber[] seededFibers = fibers.ToArray();
            CellBoundary seededBoundary = packing.Boundary;
            FiberPlacementGrid grid = packing.PlacementGrid;
            Assert.That(grid.Subdivisions, Is.EqualTo(3));
            Assert.That(grid.Inset, Is.EqualTo(0.4).Within(1e-9));
            double cellWidth = grid.Width / grid.Subdivisions;
            double cellHeight = grid.Height / grid.Subdivisions;
            foreach (Fiber fiber in seededFibers)
            {
                double localY = fiber.CurrentPosition[1] % cellWidth;
                double localZ = fiber.CurrentPosition[2] % cellHeight;
                Assert.That(localY, Is.InRange(grid.Inset - 1e-9, cellWidth - grid.Inset + 1e-9));
                Assert.That(localZ, Is.InRange(grid.Inset - 1e-9, cellHeight - grid.Inset + 1e-9));
            }

            Assert.That(packing.TheGrid, Is.Null, "The packing should still be awaiting relaxation.");
            Assert.That(seededFibers, Has.Length.EqualTo(36));

            packing.RelaxSeededPacking();

            Assert.That(packing.Boundary, Is.SameAs(seededBoundary));
            Assert.That(packing.PlacementGrid, Is.SameAs(grid));
            Assert.That(packing.LFibers, Is.SameAs(fibers));
            for (int i = 0; i < seededFibers.Length; i++)
                Assert.That(packing.LFibers[i], Is.SameAs(seededFibers[i]));

            Assert.That(packing.TheGrid, Is.Not.Null);
            Assert.That(packing.FVolFraction, Is.EqualTo(options.FiberVolumeFraction).Within(1e-9));
            Assert.Throws<InvalidOperationException>(() => packing.RelaxSeededPacking());
        }
    }
}
