#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using FDEMCore;
using Fiber2DRVEMetrics;

namespace RandomRVEGenerator;

internal sealed class PackingRun(RandomRVEGenerationOptions options) : IDisposable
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
    public RelaxationHistory? History { get; private set; }
    public string? HistoryError { get; private set; }
    public long? RelaxationSteps { get; private set; }
    public bool StoppedEarly { get; private set; }
    public string Status => GenerationError != null ? "generation_failed" :
        StoppedEarly ? "stopped_early" : MetricsError != null ? "metrics_unavailable" : "complete";

    public void Relax(RandomPack packing, TimeSpan seedDuration, CancellationToken stopToken,
        PackingRelaxationObserver observeStep, bool recordHistory = false)
    {
        Stopwatch timer = Stopwatch.StartNew();
        try
        {
            if (recordHistory)
                StartHistory(packing);

            PackingRelaxationFrameObserver? recordFrame = History == null ? null : RecordFrame;
            PackingRelaxationResult result = packing.RelaxSeededPacking(stopToken, observeStep, recordFrame,
                out PackingRelaxationStress? finalStress);
            if (!double.IsFinite(packing.Width) || !double.IsFinite(packing.Height) ||
                packing.Width <= 0 || packing.Height <= 0 || !double.IsFinite(packing.FVolFraction))
                throw new InvalidOperationException("The generator returned invalid cell dimensions or fiber fraction.");

            Packing = packing;
            RelaxationSteps = result.CompletedSteps;
            StoppedEarly = result.StoppedEarly;
            try
            {
                History?.Complete(packing, result, finalStress);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                HistoryFailed(ex);
            }
        }
        catch (Exception ex)
        {
            GenerationError = ex.Message;
            Dispose();
        }
        finally
        {
            Duration = seedDuration + timer.Elapsed;
        }

        void RecordFrame(int pass, int step, IReadOnlyList<Fiber> fibers, Func<PackingRelaxationStress> readStress)
        {
            try
            {
                History?.ObserveStep(packing, pass, step, fibers, readStress);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                HistoryFailed(ex);
            }
        }
    }

    private void StartHistory(RandomPack packing)
    {
        try
        {
            History = new RelaxationHistory(Options.NMaxSteps);
            History.RecordSeed(packing);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HistoryFailed(ex);
        }
    }

    private void HistoryFailed(Exception error)
    {
        HistoryError = error.Message;
        Dispose();
    }

    public void Dispose()
    {
        History?.Dispose();
        History = null;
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
        SaveAtomically(path, temporaryPath =>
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
        });
    }

    public void SaveStatistics(string path) => SaveAtomically(path, file => RunJournal.WriteStatistics(file, this));

    public void SaveRelaxationHistory(string path)
    {
        RelaxationHistory history = History ?? throw new InvalidOperationException("This run has no recorded relaxation history.");
        SaveAtomically(path, history.CopyTo);
    }

    private static void SaveAtomically(string path, Action<string> write)
    {
        string destination = Path.GetFullPath(path);
        string temporaryPath = Path.Combine(Path.GetDirectoryName(destination)!, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            write(temporaryPath);
            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
