#nullable enable

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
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
    public long? RelaxationSteps { get; private set; }
    public bool StoppedEarly { get; private set; }
    public string Status => GenerationError != null ? "generation_failed" :
        StoppedEarly ? "stopped_early" : MetricsError != null ? "metrics_unavailable" : "complete";

    public void Relax(RandomPack packing, TimeSpan seedDuration, CancellationToken stopToken,
        PackingRelaxationObserver observeStep)
    {
        Stopwatch timer = Stopwatch.StartNew();
        try
        {
            PackingRelaxationResult result = packing.RelaxSeededPacking(stopToken, observeStep);
            if (!double.IsFinite(packing.Width) || !double.IsFinite(packing.Height) ||
                packing.Width <= 0 || packing.Height <= 0 || !double.IsFinite(packing.FVolFraction))
                throw new InvalidOperationException("The generator returned invalid cell dimensions or fiber fraction.");

            Packing = packing;
            RelaxationSteps = result.CompletedSteps;
            StoppedEarly = result.StoppedEarly;
        }
        catch (Exception ex)
        {
            GenerationError = ex.Message;
        }
        finally
        {
            Duration = seedDuration + timer.Elapsed;
        }
    }

    public void Measure()
    {
        if (Packing is not { } packing)
            return;

        try
        {
            int count = packing.LFibers.Count;
            if (count < 3)
                throw new InvalidOperationException("Local statistics need at least three fiber centers.");

            var centers = new double[count, 2];
            var radii = new double[count];
            for (int i = 0; i < count; i++)
            {
                Fiber fiber = packing.LFibers[i];
                centers[i, 0] = fiber.CurrentPosition[1];
                centers[i, 1] = fiber.CurrentPosition[2];
                radii[i] = fiber.Radius;
            }

            Metrics = RVEMetricsService.Analyze(centers, radii, [packing.Width, packing.Height]);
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
                if (StoppedEarly)
                {
                    metadata.WriteLine();
                    metadata.WriteLine("*Relaxation Status");
                    metadata.WriteLine(Status);
                    metadata.WriteLine("*Relaxation Steps");
                    metadata.WriteLine(RelaxationSteps?.ToString(CultureInfo.InvariantCulture));
                }
            }
            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
