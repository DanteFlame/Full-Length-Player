using System.Diagnostics;

namespace FullLengthPlayer;

internal sealed partial class MainForm
{
    // Sample the ordinary UI timer, never a faster polling loop. Counters are
    // local to the two verification players and read only on the UI thread.
    private RefreshSample? refreshSample;
    private sealed class RefreshSample
    {
        internal const int Count = 16;
        internal readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly double[] Times = new double[Count];
        internal int Frames, Invalidations;
        internal long Reads, Allocated;
        internal void Measure(MainForm form)
        {
            if (Frames == Count) { form.RefreshPlaybackUi(); return; }
            var a = form.Reaction.Player!;
            var b = form.Source.Player!;
            long before = a.VerificationReads + b.VerificationReads;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            form.RefreshPlaybackUi();
            Times[Frames++] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
            Reads += a.VerificationReads + b.VerificationReads - before;
            if (Frames == Count) Done.TrySetResult();
        }
    }

    internal async Task<object> MeasureRefresh(bool playing)
    {
        var a = Reaction.Player!;
        var b = Source.Player!;
        void CheckState()
        {
            string pause = playing ? "no" : "yes";
            if (!Master.Locked || Master.SeekingTogether || a.Get("pause") != pause || b.Get("pause") != pause)
                throw new InvalidOperationException("Expected a settled local pair for UI measurement.");
        }
        CheckState();
        var sample = new RefreshSample();
        Control[] watched = { Composition, Reaction.Surface, Source.Surface, masterBar, masterTimeline };
        void OnInvalidated(object? sender, InvalidateEventArgs e) => sample.Invalidations++;
        foreach (var c in watched) c.Invalidated += OnInvalidated;
        using var process = Process.GetCurrentProcess();
        long working = process.WorkingSet64;
        TimeSpan cpu = process.TotalProcessorTime;
        long start = Stopwatch.GetTimestamp();
        refreshSample = sample;
        try { await sample.Done.Task.WaitAsync(TimeSpan.FromSeconds(15)); }
        finally
        {
            refreshSample = null;
            foreach (var c in watched) c.Invalidated -= OnInvalidated;
        }
        var wall = Stopwatch.GetElapsedTime(start);
        process.Refresh();
        CheckState();
        // A second complete pair snapshot would add six reads. Allow a few
        // incidental queries without depending on noisy runner timing.
        if (sample.Reads > 29L * sample.Frames)
            throw new InvalidOperationException($"Unexpected native reads during locked UI refresh: {sample.Reads} over {sample.Frames} samples.");
        Array.Sort(sample.Times);
        return new
        {
            refreshes = sample.Frames,
            nativeReadsPerRefresh = sample.Reads / (double)sample.Frames,
            allocatedBytesPerRefresh = sample.Allocated / sample.Frames,
            medianRefreshMs = Math.Round((sample.Times[7] + sample.Times[8]) / 2, 3),
            invalidations = sample.Invalidations,
            wallMs = (long)wall.TotalMilliseconds,
            processCpuMs = (long)(process.TotalProcessorTime - cpu).TotalMilliseconds,
            workingSetDeltaBytes = process.WorkingSet64 - working
        };
    }
}
