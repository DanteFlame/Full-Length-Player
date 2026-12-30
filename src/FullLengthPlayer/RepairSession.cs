using System.Globalization;

namespace FullLengthPlayer;

internal sealed partial class MainForm
{
    // Keep the original protected-file data in memory for retries. Never write a
    // partially loaded replacement over the last working session.
    private SavedSession? repairOriginal;
    private int? repairSourceGeneration;
    private double? lastDirectClock;
    private void ForgetRepair()
    {
        repairOriginal = null;
        repairSourceGeneration = null;
        lastDirectClock = null;
    }

    private SavedSession PauseForRepair()
    {
        if (restoringSession || (repairOriginal == null && !Reaction.DirectStream))
            throw new InvalidOperationException();
        CancelSpeedHold(false);
        Replay.Cancel();
        Reaction.CancelResolution();
        Source.CancelResolution();
        if (Master.SeekingTogether) Master.CancelSeek();
        Reaction.Player!.Set("pause", "yes");
        Source.Player!.Set("pause", "yes");
        if (repairOriginal != null) return repairOriginal;
        if (CanCaptureSession) return CaptureSession();

        // MPV drops time-pos when a live link expires. Recover the last displayed
        // union clock, including negative time while only B was playing.
        if (lastDirectClock is not double clock || (!Master.Solo && !Source.HasMedia))
            throw new InvalidOperationException();
        var a = Reaction.CaptureMedia() with { Position = Math.Clamp(clock, 0, Reaction.LastDuration) };
        var b = deferredSource ?? (Source.HasMedia ? Source.CaptureMedia() : null);
        return new SavedSession(Master.Solo ? 2 : 1, a, b, CaptureSettings(),
            Master.Solo ? restoreLock && b != null : Master.Locked, Master.Offset, clock) { Solo = Master.Solo };
    }

    private void ShowRepair()
    {
        SavedSession original;
        try { original = PauseForRepair(); }
        catch
        {
            MessageBox.Show(this, "Open a session with a direct Reaction A stream first. If the link expired, you can repair it after opening the saved session.", "Repair session");
            return;
        }
        using var dialog = new NetworkSourceDialog(original.A.Referer == NetworkSource.PatreonReferer, repair: true);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Source == null) return;
        using var cancel = new CancellationTokenSource();
        using var progress = new Form { Text = "Repair session", ClientSize = new Size(380, 112),
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            ControlBox = false, ShowInTaskbar = false };
        var label = new Label { Text = "Checking the new stream at your saved position…", Dock = DockStyle.Top, Height = 50, TextAlign = ContentAlignment.MiddleCenter };
        var stop = new Button { Text = "Cancel", Width = 120, Height = 36, Left = 130, Top = 60 };
        progress.Controls.AddRange(new Control[] { label, stop });
        PlayerTheme.Dialog(progress);
        stop.Click += (_, _) => { cancel.Cancel(); stop.Enabled = false; label.Text = "Cancelling…"; };
        string? result = null;
        bool finished = false;
        progress.FormClosing += (_, e) =>
        {
            if (!finished && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (stop.Enabled) stop.PerformClick();
            }
        };
        progress.Shown += async (_, _) =>
        {
            try
            {
                await RepairSession(original, dialog.Source, cancel.Token, () =>
                {
                    label.Text = "Restoring playback settings and position…";
                });
                result = "Repaired and paused. Choose Save session to update your saved file.";
            }
            catch (OperationCanceledException) { }
            catch { result = "Repair failed. Check the direct link and HTTP settings, then retry Repair session. The saved file is unchanged."; }
            finally { finished = true; if (!progress.IsDisposed) progress.Close(); }
        };
        progress.ShowDialog(this);
        if (!IsDisposed && result != null) MessageBox.Show(this, result, "Repair session");
    }

    internal Task RepairSession(NetworkSource fresh, CancellationToken token) =>
        RepairSession(PauseForRepair(), fresh, token, null);

    private async Task RepairSession(SavedSession original, NetworkSource fresh, CancellationToken token, Action? applying)
    {
        if (YouTubeResolver.IsYouTube(fresh.Url)) throw new InvalidOperationException();
        var candidate = original with { A = original.A with
            { Location = fresh.Url, Referer = fresh.Referer, Headers = fresh.Headers.ToArray() } };
        SessionStore.Validate(candidate);
        double target = candidate.A.Position;
        // Own this silent probe entirely on a worker, including native teardown.
        // Invalid links and cancellation never load into either visible player.
        await Task.Run(() => CheckReplacement(fresh, target, token), token);
        token.ThrowIfCancellationRequested();
        if (IsDisposed || Disposing) throw new OperationCanceledException();
        applying?.Invoke();
        bool live = repairOriginal == null;
        var b = Source.Player!;
        bool reuse = live || (!original.Solo && !Master.Solo && repairSourceGeneration == b.FilesLoaded &&
            Source.PlaybackError == null && b.Number("duration") > 0 && b.Get("idle-active") == "no");
        try
        {
            await RestoreSession(candidate, keepSource: reuse, preserveLiveTracks: live, cancellation: token);
        }
        catch
        {
            // A host may expire a link between the probe and the real open.
            if (!IsDisposed && !original.Solo && original.Locked && !Master.Locked)
                RestoreStatus = "Repair incomplete — retry or save the original session";
            repairOriginal = original;
            failedRestore = true;
            throw;
        }
    }

    private static void CheckReplacement(NetworkSource fresh, double target, CancellationToken token)
    {
        using var player = new MpvPlayer(IntPtr.Zero, probe: true);
        player.Set("referrer", fresh.Referer);
        player.SetStringList("http-header-fields", fresh.Headers);
        player.Command("loadfile", fresh.Url, "replace");
        long deadline = Environment.TickCount64 + 45000;
        void Until(Func<bool> ready)
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (player.PollError() != null) throw new InvalidOperationException("Stream unavailable.");
                if (ready()) return;
                if (Environment.TickCount64 >= deadline) throw new TimeoutException();
                token.WaitHandle.WaitOne(50);
            }
        }
        Until(() => player.FilesLoaded > 0 && player.Number("duration") > 0 && player.Get("seeking") == "no");
        if (target > player.Number("duration") + .2) throw new InvalidOperationException("Saved position unavailable.");
        target = Math.Min(target, player.Number("duration"));
        player.Command("seek", target.ToString(CultureInfo.InvariantCulture), "absolute+exact");
        Until(() => player.Get("seeking") == "no" && player.Number("video-params/w") > 0 &&
            Math.Abs(player.Number("time-pos") - target) <= .2);
    }
}
