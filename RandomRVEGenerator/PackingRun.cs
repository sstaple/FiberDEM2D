#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using FDEMCore;
using Fiber2DRVEMetrics;

namespace RandomRVEGenerator;

internal sealed class PackingRun(RandomRVEGenerationOptions options)
{
    public Guid Id { get; } = Guid.NewGuid();
    public DateTimeOffset StartedUtc { get; } = DateTimeOffset.UtcNow;
    public RandomRVEGenerationOptions Options { get; } = options;
    public TimeSpan Duration { get; private set; }
    public RandomPack? Packing { get; private set; }
    public RVEMetricsResult? Metrics { get; private set; }
    public string? GenerationError { get; private set; }
    public string? MetricsError { get; private set; }
    public Exception? JournalError { get; set; }

    public void Relax(RandomPack packing, TimeSpan seedDuration)
    {
        Stopwatch timer = Stopwatch.StartNew();
        try
        {
            packing.RelaxSeededPacking();
            if (!double.IsFinite(packing.Width) || !double.IsFinite(packing.Height) ||
                packing.Width <= 0 || packing.Height <= 0 || !double.IsFinite(packing.FVolFraction))
                throw new InvalidOperationException("The generator returned invalid cell dimensions or fiber fraction.");

            Packing = packing;
        }
        catch (Exception ex)
        {
            GenerationError = ex.Message;
            return;
        }
        finally
        {
            Duration = seedDuration + timer.Elapsed;
        }

        try
        {
            int count = Packing.LFibers.Count;
            if (count < 3)
                throw new InvalidOperationException("Local statistics need at least three fiber centers.");

            var centers = new double[count, 2];
            var radii = new double[count];
            for (int i = 0; i < count; i++)
            {
                Fiber fiber = Packing.LFibers[i];
                centers[i, 0] = fiber.CurrentPosition[1];
                centers[i, 1] = fiber.CurrentPosition[2];
                radii[i] = fiber.Radius;
            }

            Metrics = RVEMetricsService.Analyze(centers, radii, [Packing.Width, Packing.Height]);
            if (!double.IsFinite(Metrics.VfMedian) || !double.IsFinite(Metrics.VfIqr) ||
                !double.IsFinite(Metrics.FCAreaDensity) || !double.IsFinite(Metrics.MRCAreaDensity) ||
                !double.IsFinite(Metrics.FCNumberDensity) || !double.IsFinite(Metrics.MRCNumberDensity))
            {
                Metrics = null;
                MetricsError = "The metrics calculation returned undefined values.";
            }
        }
        catch (Exception ex)
        {
            MetricsError = ex.Message;
        }
    }

    public void SavePacking(string path)
    {
        RandomPack packing = Packing ?? throw new InvalidOperationException("Relax a packing first.");
        string destination = Path.GetFullPath(path);
        string temporaryPath = Path.Combine(Path.GetDirectoryName(destination)!, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            RandomPack.WriteFinalFiberPositions(temporaryPath, packing.LFibers, packing.Boundary,
                includeProjections: true, includeVfStatistics: false, saveConnectionPlot: false, Duration);
            using (var metadata = File.AppendText(temporaryPath))
            {
                metadata.WriteLine();
                metadata.WriteLine("*Primary Fiber Count");
                metadata.WriteLine(packing.LFibers.Count);
            }
            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
