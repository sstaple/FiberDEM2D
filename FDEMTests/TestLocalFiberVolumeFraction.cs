using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FDEMCore;
using NUnit.Framework;

namespace FDEMTests
{
    public class TestLocalFiberVolumeFraction
    {
        [TestCase(1.0, 1.0, 1.0, 1.0 / 16.0)]
        [TestCase(1.0, 2.0, 3.0, 15.0 / 64.0)]
        public void PackingCsvUsesEachRadiusAtItsTriangleVertex(double r0, double r1, double r2, double fractionOfPi)
        {
            using var culture = new InvariantCultureScope();
            var boundary = new CellBoundary(new[] { 1.0, 30.0, 30.0 }, new double[3]);
            // A right triangle with 4-unit legs and its right angle at the first fiber.
            var fibers = new List<Fiber>
            {
                MakeFiber(r0, 10, 10, boundary),
                MakeFiber(r1, 14, 10, boundary),
                MakeFiber(r2, 10, 14, boundary)
            };

            string file = Path.GetTempFileName();
            try
            {
                RandomPack.WriteFinalFiberPositions(file, fibers, boundary, includeProjections: false,
                    includeVfStatistics: true, saveConnectionPlot: false, TimeSpan.Zero);
                string[] lines = File.ReadAllLines(file);
                int header = Array.FindIndex(lines, line => line.StartsWith("Local Fiber Volume Fraction:"));
                Assert.That(header, Is.GreaterThanOrEqualTo(0));
                string[] values = lines[header + 1].Split(',').Select(value => value.Trim()).ToArray();

                Assert.That(lines[header], Is.EqualTo("Local Fiber Volume Fraction:, Median, Mean, IQR"));
                Assert.That(values, Has.Length.EqualTo(4));
                Assert.That(values[0], Is.EqualTo("*VfStatistics"));
                double expected = fractionOfPi * Math.PI;
                Assert.That(double.Parse(values[1], CultureInfo.InvariantCulture), Is.EqualTo(expected).Within(1e-12));
                Assert.That(double.Parse(values[2], CultureInfo.InvariantCulture), Is.EqualTo(expected).Within(1e-12));
            }
            finally
            {
                File.Delete(file);
            }
        }

        private static Fiber MakeFiber(double radius, double y, double z, CellBoundary boundary) =>
            new(new[] { 0.5, y, z }, new FiberParameters(radius, 1, 1, 1, 1, 0.3, 0), boundary);

        private sealed class InvariantCultureScope : IDisposable
        {
            private readonly CultureInfo original = CultureInfo.CurrentCulture;

            public InvariantCultureScope() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            public void Dispose() => CultureInfo.CurrentCulture = original;
        }
    }
}
