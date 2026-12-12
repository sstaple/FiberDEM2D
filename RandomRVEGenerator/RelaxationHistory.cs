#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FDEMCore;
using FDEMPackingViewer;

namespace RandomRVEGenerator;

internal sealed class RelaxationHistory : IDisposable
{
    private readonly FileStream stream;
    private readonly StreamWriter writer;
    private readonly int sampleInterval;
    private int frameIndex;
    private int lastPass = 1;
    private int lastStep;
    private long totalSteps;
    private Sample? pendingSample;

    public RelaxationHistory(int maxSteps)
    {
        sampleInterval = Math.Max(1, (int)((maxSteps + 99L) / 100));
        string path = Path.Combine(Path.GetTempPath(), $"random-rve-history-{Guid.NewGuid():N}.tmp");
        stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            bufferSize: 65536, FileOptions.DeleteOnClose);
        writer = new StreamWriter(stream, new UTF8Encoding(false), bufferSize: 65536, leaveOpen: true);
    }

    public void RecordSeed(RandomPack packing)
    {
        writer.WriteLine("frame,stage,pass,step,total_steps,fiber_index,is_projection,y,z,radius,width_y,height_z,S11,S22,S33,S23,S13,S12");
        pendingSample = new Sample(0, 0, 0, PackingPreview.CapturePacking(packing, isSeed: true), null);
    }

    public void ObserveStep(RandomPack packing, int pass, int step, IReadOnlyList<Fiber> fibers,
        Func<PackingRelaxationStress> readStress)
    {
        if (step == 0)
        {
            if (pendingSample is { } seed)
                pendingSample = seed with { Stress = readStress() };
            return;
        }

        lastPass = pass;
        lastStep = step;
        totalSteps++;
        if (step != 1 && step % sampleInterval != 0)
            return;

        if (pendingSample is { } previous)
            WriteFrame(packing, previous.Pass == 0 ? "seed" : "relaxing", previous);

        pendingSample = new Sample(pass, step, totalSteps, PackingPreview.CaptureLiveFrame(packing, fibers), readStress());
    }

    public void Complete(RandomPack packing, PackingRelaxationResult result, PackingRelaxationStress? stress)
    {
        if (pendingSample is { } previous && (previous.Pass == 0 || previous.TotalSteps < result.CompletedSteps))
            WriteFrame(packing, previous.Pass == 0 ? "seed" : "relaxing", previous);

        // Use the finalized geometry, including the rebuilt periodic projections shown in the preview.
        WriteFrame(packing, result.StoppedEarly ? "stopped_early" : "complete",
            new Sample(lastPass, lastStep, result.CompletedSteps, PackingPreview.CapturePacking(packing), stress));
        pendingSample = null;
        writer.Flush();
    }

    public void CopyTo(string path)
    {
        stream.Position = 0;
        using FileStream destination = File.Create(path);
        stream.CopyTo(destination);
    }

    public void Dispose()
    {
        try
        {
            writer.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A recording failure has already been reported. Close the temporary file even if flushing fails.
        }
        finally
        {
            stream.Dispose();
        }
    }

    private void WriteFrame(RandomPack packing, string stage, Sample sample)
    {
        int fiberIndex = 0;
        string prefix = string.Create(CultureInfo.InvariantCulture,
            $"{frameIndex++},{stage},{sample.Pass},{sample.Step},{sample.TotalSteps},");
        string bounds = string.Create(CultureInfo.InvariantCulture, $",{packing.Width:R},{packing.Height:R}");
        string stress = sample.Stress is { } s
            ? string.Create(CultureInfo.InvariantCulture, $",{s.S11:R},{s.S22:R},{s.S33:R},{s.S23:R},{s.S13:R},{s.S12:R}")
            : ",,,,,,";
        string suffix = bounds + stress;
        foreach (PackingCircle circle in sample.Circles)
        {
            if (!circle.IsProjected)
                fiberIndex++;

            writer.Write(prefix);
            writer.Write(string.Create(CultureInfo.InvariantCulture,
                $"{fiberIndex},{(circle.IsProjected ? "true" : "false")},{circle.Y:R},{circle.Z:R},{circle.Radius:R}"));
            writer.WriteLine(suffix);
        }
    }

    private sealed record Sample(int Pass, int Step, long TotalSteps, IReadOnlyList<PackingCircle> Circles,
        PackingRelaxationStress? Stress);
}
