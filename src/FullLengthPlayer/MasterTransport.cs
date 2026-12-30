using System.Globalization;

namespace FullLengthPlayer;

// Owns shared transport and the fixed B = A + offset alignment for the loaded pair.
internal sealed class MasterTransport(Func<MpvPlayer?> reaction, Func<MpvPlayer?> source, Func<MpvPlayer, bool>? buffering = null, Func<long>? seekClock = null)
{
    internal const double OffsetStep = 0.05;
    internal static double RoundOffset(double seconds)
    {
        if (!double.IsFinite(seconds) || Math.Abs(seconds) > 604800) throw new ArgumentOutOfRangeException(nameof(seconds));
        return (double)(Math.Round((decimal)seconds / 0.05m, 0, MidpointRounding.AwayFromZero) * 0.05m);
    }
    internal bool Solo { get; private set; }
    internal bool Ready => Solo ? reaction() is { } a && a.Get("idle-active") == "no" && a.Number("duration") > 0 : Snapshot() != null;
    internal void SetSolo(bool solo)
    {
        if (Solo == solo) return;
        Unlock(); // Retire any pending seek, buffered resume or suspended correction.
        Solo = solo;
    }
    internal bool Locked { get; private set; }
    internal double Offset { get; private set; }
    internal double? Drift { get; private set; }
    private string status = "Unlocked — align videos, then lock";
    private bool pausedForMismatch;
    internal string SyncStatus
    {
        get => pausedForMismatch && !seeks.Suspended
            ? "Play/pause mismatch — both paused; press play to continue" : status;
        private set => status = value;
    }
    internal string? TransportNotice => pausedForMismatch || seeks.Waiting || seeks.Suspended ? SyncStatus : null;
    internal int CorrectionCount { get; private set; }
    private readonly SeekCoordinator seeks = new(seekClock, buffering);
    private bool Buffering(MpvPlayer p) => buffering?.Invoke(p) ?? p.Get("paused-for-cache") == "yes";
    private long holdStarted;
    private object? lastCompletedBufferHold;
    internal int BufferHoldCount { get; private set; }
    internal bool SeekingTogether => seeks.Waiting;
    internal bool ResumeAfterSeek => seeks.WillResume;
    internal bool SeekSuspended => seeks.Suspended;
    internal object SeekDiagnostics => new { state = seeks.State, operation = seeks.Operation, bufferHoldCount = BufferHoldCount, lastCompletedBufferHold, waitReason = seeks.WaitReason, elapsedMilliseconds = seeks.ElapsedMilliseconds, timeoutMilliseconds = seeks.TimeoutMilliseconds, resumeWhenReady = seeks.WillResume, reactionTargetSeconds = seeks.ATarget, sourceTargetSeconds = seeks.BTarget };
    internal void CancelSeek() { seeks.StopWaiting(); SyncStatus = "Seek wait cancelled — both paused"; }
    private long nextCorrection;
    private bool sourceHeld, reactionHeld;
    internal double TimelineStart => Locked ? Math.Min(0, -Offset) : 0;
    private double End(Position p) => Locked ? Math.Max(p.ADuration, p.BDuration - Offset) : p.ADuration;
    internal double TimelineEnd => Solo ? reaction()?.Number("duration") ?? 0 : Snapshot() is { } p ? End(p) : 0;
    internal double TimelineTime => Solo ? reaction()?.Number("time-pos") ?? 0 : Snapshot() is { } p ? Clock(p) : 0;
    private double Clock(Position p) => Locked && reactionHeld ? p.BTime - Offset : p.ATime;
    // One sample per UI refresh. Transport decisions still read live properties.
    internal readonly record struct TimelineView(bool Ready, double Start, double End, double Time, Position? Pair);
    internal TimelineView ReadUiTimeline()
    {
        if (Solo)
        {
            var a = reaction();
            if (a == null || a.Get("idle-active") != "no") return default;
            double duration = a.Number("duration");
            return duration > 0 ? new(true, 0, duration, a.Number("time-pos"), null) : default;
        }
        return Snapshot() is { } p ? new(true, TimelineStart, End(p), Clock(p), p) : default;
    }

    internal void SetSpeed(double speed)
    {
        if (!double.IsFinite(speed) || speed < SpeedControl.Minimum || speed > SpeedControl.Maximum) throw new ArgumentOutOfRangeException(nameof(speed));
        if (Solo)
        {
            if (!Ready) throw new InvalidOperationException("Load Reaction A first.");
            reaction()!.Set("speed", speed.ToString(CultureInfo.InvariantCulture));
            return;
        }
        var p = Snapshot() ?? throw new InvalidOperationException("Load both videos first.");
        // Changing speed does not require a seek. Re-seeking here discards useful
        // network read-ahead and can restart an already pending restore/seek.
        // Briefly hold the pair while changing both rates, preserving pause/EOF
        // state and leaving any existing seek coordinator's resume intent intact.
        bool pausedA = p.A.Get("pause") == "yes", pausedB = p.B.Get("pause") == "yes";
        p.A.Set("pause", "yes"); p.B.Set("pause", "yes");
        string value = speed.ToString(CultureInfo.InvariantCulture);
        p.A.Set("speed", value); p.B.Set("speed", value);
        p.A.Set("pause", pausedA ? "yes" : "no"); p.B.Set("pause", pausedB ? "yes" : "no");
        Settle();
    }
    private const double Tolerance = 0.08;
    private void Settle() => nextCorrection = Environment.TickCount64 + 2000;
    internal void Unlock(string reason = "Unlocked — align videos, then lock")
    {
        seeks.Cancel(); pausedForMismatch = false; sourceHeld = reactionHeld = false; Locked = false; Drift = null; SyncStatus = reason;
    }
    internal void Reset(double offset = 0) { Unlock(); Offset = RoundOffset(offset); CorrectionCount = 0; BufferHoldCount = 0; lastCompletedBufferHold = null; nextCorrection = 0; }
    internal void CaptureAlignment()
    {
        var p = Snapshot() ?? throw new InvalidOperationException("Load both videos first.");
        if (seeks.Waiting || Busy(p)) throw new InvalidOperationException("Wait for both videos to finish seeking before locking.");
        if (Math.Abs(p.A.Number("speed") - p.B.Number("speed")) > 0.001)
            throw new InvalidOperationException("Set a shared speed before locking differently paced videos.");
        double captured = p.BTime - p.ATime;
        double rounded = RoundOffset(captured);
        if (Math.Abs(captured - rounded) > 0.000001) { SetOffset(rounded); return; }
        // Exact captures skip SeekLocked, so retire any cancelled/expired wait here too.
        seeks.Cancel();
        pausedForMismatch = sourceHeld = reactionHeld = false;
        Offset = rounded;
        Locked = true; Drift = 0; SyncStatus = "Locked"; Settle();
    }
    internal void SetOffset(double seconds, double? restoreClock = null, int? timeoutMilliseconds = null)
    {
        seconds = RoundOffset(seconds);
        var p = Snapshot() ?? throw new InvalidOperationException("Load both videos first.");
        if (Math.Abs(p.A.Number("speed") - p.B.Number("speed")) > 0.001)
            throw new InvalidOperationException("Set a shared speed before locking differently paced videos.");
        if (Math.Max(0, -seconds) >= Math.Min(p.ADuration, p.BDuration - seconds))
            throw new InvalidOperationException("That offset leaves no shared playable range.");
        double clock = Clock(p);
        Offset = seconds; Locked = true;
        SeekLocked(p, restoreClock ?? clock, timeoutMilliseconds);
    }
    internal void Nudge(double seconds) => SetOffset((Locked ? Offset : (Snapshot() is { } p ? p.BTime - p.ATime : 0)) + seconds);
    private bool Busy(Position p) => p.A.Get("seeking") == "yes" || p.B.Get("seeking") == "yes"
        || Buffering(p.A) || Buffering(p.B);
    internal void Tick()
    {
        if (seeks.Waiting)
        {
            SyncStatus = seeks.Tick() ?? SyncStatus;
            if (!seeks.Waiting && !seeks.Suspended && seeks.Operation is "Buffer recovery" or "Buffer realignment")
            {
                // Count the entire shared hold through any realignment, even if the user chose to stay paused.
                lastCompletedBufferHold = new {
                    durationMilliseconds = Environment.TickCount64 - holdStarted,
                    realigned = seeks.Operation == "Buffer realignment"
                };
            }
            Settle(); return;
        }
        if (seeks.Suspended || !Locked) return;
        var p = Snapshot();
        if (p == null) { SyncStatus = "Waiting for media"; return; }
        // Once A ends, B becomes the clock while its remaining content plays.
        if (!reactionHeld && p.A.Get("eof-reached") == "yes" && p.BTime < p.BDuration - 0.12 && p.BTime - Offset >= p.ADuration - 0.12)
            reactionHeld = true;
        double clock = Clock(p);
        bool outsideA = clock < 0 || clock >= p.ADuration - (p.A.Get("eof-reached") == "yes" ? 0.12 : 0);
        if (reactionHeld)
        {
            if (!outsideA) { reactionHeld = false; SeekLocked(p, clock); return; }
            p.A.Set("pause", "yes"); Drift = null;
            SyncStatus = clock < 0 ? "Locked — reaction waiting at start" : "Locked — reaction ended; source continues";
            return;
        }
        double target = clock + Offset;
        bool before = target < 0;
        bool after = target >= p.BDuration || (p.B.Get("eof-reached") == "yes" && target >= p.BDuration - 0.12);
        if (before || after)
        {
            sourceHeld = true; Drift = null;
            p.B.Set("pause", "yes");
            double edge = before ? 0 : p.BDuration;
            if (p.B.Get("seeking") != "yes" && Math.Abs(p.BTime - edge) > 0.12)
                p.B.Command("seek", edge.ToString(CultureInfo.InvariantCulture), "absolute+exact");
            SyncStatus = before ? "Locked — source waiting at start" : "Locked — source ended; reaction continues";
            return;
        }
        if (sourceHeld)
        {
            sourceHeld = false;
            SeekLocked(p, p.ATime); // Rejoin at the stored offset and A's playback state.
            return;
        }
        Drift = p.BTime - target;
        if ((Buffering(p.A) || Buffering(p.B)) && (p.A.Get("pause") != "yes" || p.B.Get("pause") != "yes"))
        {
            seeks.HoldForBuffer(p, Offset, Buffering(p.A));
            holdStarted = Environment.TickCount64;
            BufferHoldCount++;
            SyncStatus = "Buffering — holding both videos"; Settle(); return;
        }
        if (Busy(p)) { SyncStatus = "Waiting for playback to settle"; Settle(); return; }
        if (p.A.Get("eof-reached") == "yes")
        {
            p.A.Set("pause", "yes"); p.B.Set("pause", "yes");
            SyncStatus = "Reaction ended — seek back to continue"; return;
        }
        if (Environment.TickCount64 < nextCorrection) return;
        if (p.A.Get("pause") != p.B.Get("pause"))
        {
            // Manual controls unlock first. A mismatch while locked is a native
            // restart/EOF condition; stop both instead of silently skipping correction forever.
            p.A.Set("pause", "yes"); p.B.Set("pause", "yes");
            // Keep the reason visible through any paused drift correction.
            pausedForMismatch = true;
        }
        SyncStatus = "Locked";
        if (Math.Abs(Drift.Value) > Tolerance)
        {
            try
            {
                seeks.Begin(p, p.ATime, target, seekA: false, followReaction: true);
                CorrectionCount++; SyncStatus = "Corrected source drift";
            }
            catch (Exception e) { Unlock("Correction stopped: " + e.Message); }
        }
        Settle();
    }
    private void SeekLocked(Position p, double reactionTime, int? timeoutMilliseconds = null)
    {
        pausedForMismatch = false;
        double target = Math.Clamp(reactionTime, TimelineStart, Math.Max(p.ADuration, p.BDuration - Offset));
        double sourceTarget = target + Offset;
        sourceHeld = sourceTarget < 0 || sourceTarget >= p.BDuration;
        reactionHeld = target < 0 || target >= p.ADuration;
        seeks.Begin(p, Math.Clamp(target, 0, p.ADuration), Math.Clamp(sourceTarget, 0, p.BDuration), followReaction: true, holdSource: sourceHeld, holdReaction: reactionHeld, timeoutMilliseconds: timeoutMilliseconds);
        SyncStatus = "Locked — settling after seek"; Settle();
    }
    internal sealed record Position(MpvPlayer A, MpvPlayer B, double ATime, double BTime, double ADuration, double BDuration);
    internal Position? Snapshot()
    {
        if (Solo) return null; // Pair-only callers must never see an inactive B.
        var a = reaction(); var b = source();
        if (a == null || b == null) return null;
        static double? Read(MpvPlayer p, string name) => double.TryParse(p.Get(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        var at = Read(a, "time-pos"); var bt = Read(b, "time-pos");
        var ad = Read(a, "duration"); var bd = Read(b, "duration");
        if (at == null || bt == null || ad is not > 0 || bd is not > 0 || a.Get("idle-active") == "yes" || b.Get("idle-active") == "yes") return null;
        return new Position(a, b, at.Value, bt.Value, ad.Value, bd.Value);
    }
    internal void TogglePause()
    {
        if (Solo) { if (Ready) reaction()!.Command("cycle", "pause"); return; }
        pausedForMismatch = false;
        if (seeks.Waiting) { seeks.TogglePause(); return; }
        if (seeks.Suspended) { seeks.Cancel(); SyncStatus = Locked ? "Locked" : "Unlocked"; }
        var p = Snapshot(); if (p == null) return;
        // Mixed states converge to paused; pressing again starts both.
        string state = (p.A.Get("pause") != "yes" || p.B.Get("pause") != "yes") ? "yes" : "no";
        double clock = Clock(p);
        p.A.Set("pause", Locked && (clock < 0 || clock >= p.ADuration) ? "yes" : state);
        bool hold = Locked && (clock + Offset < 0 || clock + Offset >= p.BDuration);
        p.B.Set("pause", hold ? "yes" : state);
        Settle();
    }
    internal void Jump(double seconds)
    {
        if (Solo)
        {
            if (Ready && double.IsFinite(seconds)) reaction()!.Command("seek", seconds.ToString(CultureInfo.InvariantCulture), "relative+exact");
            return;
        }
        var p = Snapshot(); if (p != null) Move(p, seconds);
    }
    internal void SeekReaction(double seconds)
    {
        if (Solo)
        {
            if (Ready && double.IsFinite(seconds))
                reaction()!.Command("seek", Math.Clamp(seconds, 0, TimelineEnd).ToString(CultureInfo.InvariantCulture), "absolute+exact");
            return;
        }
        var p = Snapshot(); if (p != null) Move(p, seconds - PendingClock(p));
    }
    private double PendingClock(Position p) => seeks.ATarget is { } at ? (reactionHeld ? seeks.BTarget!.Value - Offset : at) : Clock(p);
    private void Move(Position p, double delta)
    {
        if (!double.IsFinite(delta)) return;
        if (Locked) { SeekLocked(p, PendingClock(p) + delta); return; }
        if (seeks.ATarget is { } pendingA && seeks.BTarget is { } pendingB)
            p = p with { ATime = pendingA, BTime = pendingB };
        // Move by the same amount, limiting the pair at either file's start/end.
        // This preserves manual alignment at the instant of this command.
        double lower = Math.Max(-p.ATime, -p.BTime);
        double upper = Math.Min(p.ADuration - p.ATime, p.BDuration - p.BTime);
        if (lower > upper) return;
        delta = Math.Clamp(delta, lower, upper);
        seeks.Begin(p, p.ATime + delta, p.BTime + delta);
    }
}
