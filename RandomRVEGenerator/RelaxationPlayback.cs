#nullable enable

using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using FDEMCore;
using FDEMPackingViewer;

namespace RandomRVEGenerator;

internal sealed class RelaxationPlayback(RandomPack packing, bool captureFrames)
{
    private static readonly long PreviewInterval = Stopwatch.Frequency / 12;
    private long nextUpdate;
    private Update? latest;

    public volatile bool CaptureFrames = captureFrames;

    // The UI reads this only after awaiting the solver task.
    public (int Pass, int Step) LastStep { get; private set; } = (1, 0);

    public void ObserveStep(int pass, int step, IReadOnlyList<Fiber> fibers)
    {
        bool passChanged = pass != LastStep.Pass;
        LastStep = (pass, step);
        long now = Stopwatch.GetTimestamp();
        bool frameDue = now >= nextUpdate;
        if (!frameDue && !passChanged)
            return;

        if (frameDue)
            nextUpdate = now + PreviewInterval;

        IReadOnlyList<PackingCircle>? frame = frameDue && CaptureFrames
            ? PackingPreview.CaptureLiveFrame(packing, fibers)
            : null;
        // Replace stale work instead of posting a message for every solver step.
        Volatile.Write(ref latest, new Update(pass, step, frame));
    }

    public Update? TakeLatest() => Interlocked.Exchange(ref latest, null);

    internal sealed record Update(int Pass, int Step, IReadOnlyList<PackingCircle>? Frame);
}
