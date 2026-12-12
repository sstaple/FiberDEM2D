using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FDEMCore;
using NUnit.Framework;

namespace FDEMTests
{
    public class TestRandomRVESeed
    {
        [TestCase(false, 3)]
        [TestCase(true, 1)]
        public void StopBeforeFirstStepFinalizesTheSeed(bool solidZ, int projectedCopies)
        {
            var options = new RandomRVEGenerationOptions
            {
                NRows = 36,
                IsNRowsActuallyNFibers = true,
                SolidBoundaryZ = solidZ,
                DoNotAllowOverlaps = true,
                MinSpacingBetweenFibers = 0.1
            };
            RandomPack packing = RandomRVEGenerationService.SeedPacking(options);
            Fiber cornerFiber = packing.LFibers[0];
            cornerFiber.CurrentPosition = [cornerFiber.CurrentPosition[0], cornerFiber.Radius / 2, cornerFiber.Radius / 2];
            double[][] seedPositions = packing.LFibers.Select(fiber => (double[])fiber.CurrentPosition.Clone()).ToArray();

            using var stop = new CancellationTokenSource();
            stop.Cancel();
            PackingRelaxationResult result = packing.RelaxSeededPacking(stop.Token);

            Assert.That(result, Is.EqualTo(new PackingRelaxationResult(0, StoppedEarly: true)));
            Assert.That(packing.TheGrid, Is.Not.Null);
            Assert.That(packing.FVolFraction, Is.EqualTo(options.FiberVolumeFraction).Within(1e-9));
            Assert.That(packing.LFibers.Select(fiber => fiber.CurrentPosition), Is.EqualTo(seedPositions));
            Assert.That(cornerFiber.HasProjectedFibers, Is.True);
            Assert.That(cornerFiber.ProjectedFibers, Has.Count.EqualTo(projectedCopies));
            foreach (ProjectedFiber image in cornerFiber.ProjectedFibers)
            {
                Assert.That(image.CurrentPosition[1], Is.EqualTo(cornerFiber.CurrentPosition[1] + image.OPeriodicProjection[1]).Within(1e-9));
                Assert.That(image.CurrentPosition[2], Is.EqualTo(cornerFiber.CurrentPosition[2] + image.OPeriodicProjection[2]).Within(1e-9));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StopFromStepObserverKeepsThatStep(bool duringOverlapRetry)
        {
            var options = new RandomRVEGenerationOptions
            {
                NRows = 4,
                IsNRowsActuallyNFibers = true,
                SolidBoundaryY = true,
                SolidBoundaryZ = true,
                DoNotAllowOverlaps = duringOverlapRetry,
                MinSpacingBetweenFibers = 0.2,
                NMaxSteps = duringOverlapRetry ? 2 : 100,
                NUndampedSteps = 10,
                PerKETol = 0
            };
            RandomPack packing = RandomRVEGenerationService.SeedPacking(options);
            // Start with overlapping fibers so the natural loop and overlap retry have work to do.
            double[][] centers = [[1.3, 2.1], [2.5, 2.1], [1.3, 3.3], [2.5, 3.3]];
            for (int i = 0; i < centers.Length; i++)
            {
                Fiber fiber = packing.LFibers[i];
                fiber.CurrentPosition = [fiber.CurrentPosition[0], centers[i][0], centers[i][1]];
            }

            using var stop = new CancellationTokenSource();
            var observedSteps = new List<(int Pass, int Step)>();
            double[][] positionsAtStop = null;
            PackingRelaxationResult result = packing.RelaxSeededPacking(stop.Token, (pass, step, fibers) =>
            {
                observedSteps.Add((pass, step));
                if (duringOverlapRetry ? pass == 2 : step == 4)
                {
                    positionsAtStop = fibers.Select(fiber => (double[])fiber.CurrentPosition.Clone()).ToArray();
                    stop.Cancel();
                }
            });

            (int Pass, int Step)[] expected = duringOverlapRetry
                ? [(1, 1), (1, 2), (2, 1)]
                : [(1, 1), (1, 2), (1, 3), (1, 4)];
            Assert.That(observedSteps, Is.EqualTo(expected));
            Assert.That(result, Is.EqualTo(new PackingRelaxationResult(expected.Length, StoppedEarly: true)));
            Assert.That(packing.LFibers.Select(fiber => fiber.CurrentPosition), Is.EqualTo(positionsAtStop));
            Assert.That(packing.LFibers.Select(fiber => fiber.Radius), Is.All.EqualTo(options.FiberRadius));
        }


        [TestCase(2)]
        [TestCase(3)]
        public void FinalStressMatchesTheStoppedStepWithOrWithoutABatchSample(int stopStep)
        {
            var options = new RandomRVEGenerationOptions
            {
                NRows = 4,
                IsNRowsActuallyNFibers = true,
                SolidBoundaryY = true,
                SolidBoundaryZ = true,
                MinSpacingBetweenFibers = 0.4,
                NMaxSteps = 200,
                NUndampedSteps = 10,
                PerKETol = 0
            };
            RandomPack packing = RandomRVEGenerationService.SeedPacking(options);
            double[][] centers = [[1.3, 2.1], [2.5, 2.1], [1.3, 3.3], [2.5, 3.3]];
            for (int i = 0; i < centers.Length; i++)
            {
                Fiber fiber = packing.LFibers[i];
                fiber.CurrentPosition = [fiber.CurrentPosition[0], centers[i][0], centers[i][1]];
            }

            using var stop = new CancellationTokenSource();
            var recorded = new Dictionary<int, PackingRelaxationStress>();
            PackingRelaxationResult result = packing.RelaxSeededPacking(stop.Token, null,
                (_, step, _, readStress) =>
                {
                    recorded.Add(step, readStress());
                    if (step == stopStep)
                        stop.Cancel();
                }, out PackingRelaxationStress? finalStress);

            Assert.That(result, Is.EqualTo(new PackingRelaxationResult(stopStep, StoppedEarly: true)));
            Assert.That(recorded[0], Is.EqualTo(default(PackingRelaxationStress)), "The seed uses the solver's initial stress state.");
            Assert.That(finalStress, Is.EqualTo(recorded[stopStep]));
            Assert.That(finalStress!.Value.S22, Is.LessThan(0), "The retained step still has compressive contact stress.");
        }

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
