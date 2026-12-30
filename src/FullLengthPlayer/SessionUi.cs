using System.Globalization;

namespace FullLengthPlayer;
internal sealed partial class MainForm
{
    private readonly Dictionary<string, Control> layoutInputs = new();
    private bool verificationMode, restoringSession, failedRestore;
    internal string RestoreStatus { get; private set; } = "Not started";
    private void BuildSessionControls()
    {
        var fresh = new ToolStripButton("New session");
        var appearance = new ToolStripButton("Appearance…");
        fresh.Click += (_, _) => { try { NewSession(); } catch { MessageBox.Show(this, "Could not preserve the current session. Save it to a writable location before starting a new session.", "New session"); } };
        appearance.Click += (_, _) => ChooseIcon();
        var save = new ToolStripButton("Save session…");
        var open = new ToolStripButton("Open session…");
        var resume = new ToolStripButton("Resume last session");
        var repair = new ToolStripButton("Repair session…");
        repair.Click += (_, _) => ShowRepair();
        sessionBar.Items.AddRange(new ToolStripItem[] { fresh, save, open, resume, repair, appearance });
        var diagnostics = new ToolStripButton("Playback diagnostics…");
        diagnostics.Click += (_, _) => { using var dialog = new PlaybackDiagnostics(Reaction, Source, () => RestoreStatus, Master); dialog.ShowDialog(this); };
        sessionBar.Items.Add(diagnostics);
        Controls.Add(sessionBar);
        Reaction.MediaReplaced += () => { if (!restoringSession) { ForgetRepair(); failedRestore = false; RestoreStatus = "Not restoring (media replaced)"; } };
        Source.MediaReplaced += () => { if (!restoringSession) { ForgetRepair(); failedRestore = false; RestoreStatus = "Not restoring (media replaced)"; } };
        save.Click += (_, _) =>
        {
            try
            {
                var session = repairOriginal ?? CaptureSession();
                using var dialog = new SaveFileDialog { Filter = "Full-Length Player session|*.flpsession", DefaultExt = "flpsession", AddExtension = true, FileName = "Viewing session.flpsession" };
                if (dialog.ShowDialog(this) == DialogResult.OK) SessionStore.Save(dialog.FileName, session);
            }
            catch { MessageBox.Show(this, "Load the active media and let any seek finish before saving. Check that the destination is writable.", "Save session"); }
        };
        open.Click += async (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "Full-Length Player session|*.flpsession" };
            if (dialog.ShowDialog(this) == DialogResult.OK) await OpenSessionFile(dialog.FileName);
        };
        resume.Click += async (_, _) => await OpenSessionFile(SessionStore.LastPath);
    }
    private async Task OpenSessionFile(string path)
    {
        try
        {
            if (!File.Exists(path)) { MessageBox.Show(this, "No saved session was found. Load a pair of videos first; the last session is saved when you close the app.", "Open session"); return; }
            await RestoreSession(SessionStore.Read(path));
        }
        catch (TimeoutException)
        {
            if (!IsDisposed) MessageBox.Show(this, "Session restore timed out while " + RestoreStatus + ". Both players remain paused. The saved session is unchanged; use Session → Repair session for an expired Reaction A link. Help → Playback diagnostics has more detail.", "Open session");
        }
        catch
        {
            if (!IsDisposed) MessageBox.Show(this, "Could not restore this session. It must have been saved by this Windows account on this PC. Check that both local files still exist. For an expired Reaction A link, choose Session → Repair session.", "Open session");
        }
    }
    internal SavedSettings CaptureSettings() => new(new()
    {
        ["Source %"] = (decimal)(Composition.SourceFraction * 100),
        ["Crop top %"] = (decimal)(Composition.CropTop * 100),
        ["Crop bottom %"] = (decimal)(Composition.CropBottom * 100),
        ["Reaction zoom %"] = (decimal)(Composition.Zoom * 100),
        ["Pan X %"] = (decimal)(Composition.PanX * 100),
        ["Pan Y %"] = (decimal)(Composition.PanY * 100)
    }, (int)Composition.AnchorPosition, canvasChoice!.SelectedIndex,
        Reaction.Volume, Source.Volume, Reaction.Player!.Get("mute") ?? "no", Master.Solo ? sourceMute : Source.Player!.Get("mute") ?? "no", Reaction.Player!.Number("speed"), Composition.ReactionBottom);
    internal void ApplySettings(SavedSettings saved, bool restoreCanvas)
    {
        SessionStore.Validate(saved);
        foreach (var (key, value) in saved.Numbers)
            if (layoutInputs.TryGetValue(key, out var control) && control is NumericUpDown number)
                number.Value = Math.Clamp(value, number.Minimum, number.Maximum);
        ((AnchorPicker)layoutInputs["Source edge"]).Selected = (SourceAnchor)saved.Anchor;
        Composition.AnchorPosition = (SourceAnchor)saved.Anchor;
        // Reaction placement is derived from the source in both axes. The old
        // ReactionBottom field remains readable for backwards-compatible files.
        if (restoreCanvas) canvasChoice!.SelectedIndex = saved.Canvas;
        Reaction.SetVolume(saved.VolumeA); Source.SetVolume(saved.VolumeB);
        Reaction.Player!.Set("mute", saved.MuteA); Source.Player!.Set("mute", Master.Solo ? "yes" : saved.MuteB);
        string speed = saved.Speed.ToString(CultureInfo.InvariantCulture);
        Reaction.Player.Set("speed", speed); Source.Player.Set("speed", speed); SharedSpeed.Reset();
        Composition.Arrange();
    }
    private bool CanCaptureSession => !restoringSession && !Master.SeekingTogether && Master.Ready
        && (!Master.Solo || Reaction.Player?.Get("seeking") == "no");
    internal SavedSession CaptureSession()
    {
        Replay.Cancel();
        if (!CanCaptureSession) throw new InvalidOperationException("Load the active media and wait for seeking to finish.");
        var source = deferredSource ?? (Source.HasMedia ? Source.CaptureMedia() : null);
        return new SavedSession(Master.Solo ? 2 : 1, Reaction.CaptureMedia(), source, CaptureSettings(),
            Master.Solo ? restoreLock && source != null : Master.Locked, Master.Offset, Master.TimelineTime) { Solo = Master.Solo };
    }
    private void SaveOnExit()
    {
        if (verificationMode || restoringSession || Reaction.Player == null || Source.Player == null) return;
        try
        {
            if (repairOriginal != null) return;
            Replay.Cancel(); SessionStore.SaveSettings(CaptureSettings());
            if (!failedRestore && CanCaptureSession)
                SessionStore.Save(SessionStore.LastPath, CaptureSession());
        }
        catch { MessageBox.Show("The viewing settings or last session could not be saved. Check that your Windows profile is writable.", "Full-Length Player"); }
    }
    internal async Task RestoreSession(SavedSession session, bool sourceOnly = false, bool keepSource = false, bool preserveLiveTracks = false, CancellationToken cancellation = default)
    {
        if (restoringSession) throw new InvalidOperationException("A session is already loading.");
        SessionStore.Validate(session);
        static void CheckLocal(SavedMedia media)
        {
            if (media.Kind == "local" && !File.Exists(media.Location)) throw new FileNotFoundException("A saved media file is missing.");
        }
        if (!sourceOnly) CheckLocal(session.A);
        if (!session.Solo && !keepSource) CheckLocal(session.B!);
        CancelSpeedHold(false);
        if (!keepSource) SetSourceVisible(true, realign: false);
        restoringSession = true; Enabled = false; UseWaitCursor = true;
        bool oldStartA = Reaction.StartPaused, oldStartB = Source.StartPaused;
        Replay.Cancel(); Master.Reset(session.Offset); Reaction.StartPaused = Source.StartPaused = true;
        var a = Reaction.Player!; var b = Source.Player!;
        int restoreTimeout = (sourceOnly || session.A.Kind == "local") && (session.Solo || session.B!.Kind == "local") ? 45000 : 120000;
        a.Set("pause", "yes"); b.Set("pause", "yes");
        async Task Until(Func<bool> ready)
        {
            long end = Environment.TickCount64 + restoreTimeout;
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                if (IsDisposed || Disposing) throw new OperationCanceledException();
                Reaction.UpdatePlayback(); Source.UpdatePlayback();
                if (Reaction.PlaybackError != null || (!session.Solo && Source.PlaybackError != null)) throw new InvalidOperationException("A saved stream could not be loaded.");
                if (ready()) return;
                if (Environment.TickCount64 > end) throw new TimeoutException("Session loading timed out.");
                await Task.Delay(50);
            }
        }
        async Task Load(PlayerPane pane, SavedMedia media)
        {
            if (media.Kind == "youtube") await pane.LoadYouTube(media.Location, maximumHeight: media.YouTubeHeight);
            else if (media.Kind == "local") pane.LoadVideo(media.Location);
            else pane.LoadNetwork(NetworkSource.Parse(media.Location, media.Referer, string.Join("\n", media.Headers ?? Array.Empty<string>())));
        }
        static void Track(MpvPlayer player, string property, string type, string value)
        {
            bool available = value is "auto" or "no";
            for (int i = 0; i < player.Number("track-list/count"); i++)
                available |= player.Get($"track-list/{i}/type") == type && player.Get($"track-list/{i}/id") == value;
            if (available) player.Set(property, value);
        }
        int? sourceGeneration = null;
        ForgetRepair();
        try
        {
            // Drain earlier file-loaded events before recording a generation for this replacement.
            Reaction.UpdatePlayback(); Source.UpdatePlayback();
            int generationA = a.FilesLoaded, generationB = b.FilesLoaded;
            if (!keepSource) deferredSource = null;
            if (!sourceOnly)
            {
                RestoreStatus = "opening reaction";
                await Load(Reaction, session.A);
            }
            if (keepSource)
            {
                sourceGeneration = generationB;
            }
            else if (session.Solo)
            {
                Source.ClearMedia();
                SetSourceVisible(false);
            }
            else
            {
                RestoreStatus = "opening source";
                await Load(Source, session.B!);
                sourceGeneration = generationB + 1;
            }
            RestoreStatus = "waiting for media to load";
            await Until(() => (sourceOnly || a.FilesLoaded > generationA) && (keepSource || session.Solo || b.FilesLoaded > generationB)
                && Master.Ready && a.Get("seeking") != "yes" && (session.Solo || b.Get("seeking") != "yes"));
            a.Set("pause", "yes"); b.Set("pause", "yes");
            ApplySettings(session.Settings, true);
            if (!sourceOnly)
            {
                Track(a, "aid", "audio", session.A.Audio);
                Track(a, "sid", "sub", session.A.Subtitles);
            }
            if (!session.Solo && (!keepSource || !preserveLiveTracks))
            {
                Track(b, "aid", "audio", session.B!.Audio);
                Track(b, "sid", "sub", session.B!.Subtitles);
            }
            if (session.Solo)
            {
                sourceMute = session.Settings.MuteB;
                b.Set("mute", "yes");
                if (!keepSource) deferredSource = session.B;
                restoreLock = session.Locked;
                RestoreStatus = "seeking reaction";
                double target = Math.Clamp(session.A.Position, 0, a.Number("duration"));
                Master.SeekReaction(target);
                await Task.Delay(100);
                await Until(() => a.Get("seeking") == "no" && Math.Abs(a.Number("time-pos") - target) <= .2);
            }
            else if (session.Locked)
            {
                RestoreStatus = "seeking to saved alignment";
                Master.SetOffset(session.Offset, session.Clock, restoreTimeout);
                await Until(() => !Master.SeekingTogether && a.Get("seeking") != "yes" && b.Get("seeking") != "yes"
                    && Math.Abs(a.Number("time-pos") - Math.Clamp(session.Clock, 0, a.Number("duration"))) <= .2
                    && Math.Abs(b.Number("time-pos") - Math.Clamp(session.Clock + session.Offset, 0, b.Number("duration"))) <= .2);
                if (!Master.Locked || Math.Abs(Master.TimelineTime - Math.Clamp(session.Clock, Master.TimelineStart, Master.TimelineEnd)) > .2)
                    throw new InvalidOperationException("Saved alignment could not be restored.");
            }
            else
            {
                RestoreStatus = "seeking to saved independent positions";
                if (!sourceOnly) a.Command("seek", Math.Clamp(session.A.Position, 0, a.Number("duration")).ToString(CultureInfo.InvariantCulture), "absolute+exact");
                b.Command("seek", Math.Clamp(session.B!.Position, 0, b.Number("duration")).ToString(CultureInfo.InvariantCulture), "absolute+exact");
                await Task.Delay(100);
                await Until(() => a.Get("seeking") != "yes" && b.Get("seeking") != "yes"
                    && Math.Abs(a.Number("time-pos") - Math.Clamp(session.A.Position, 0, a.Number("duration"))) <= .2
                    && Math.Abs(b.Number("time-pos") - Math.Clamp(session.B!.Position, 0, b.Number("duration"))) <= .2);
            }
            cancellation.ThrowIfCancellationRequested();
            a.Set("pause", "yes"); b.Set("pause", "yes"); failedRestore = false;
            RestoreStatus = "Completed (paused)";
        }
        catch
        {
            failedRestore = true;
            if (!sourceOnly && session.A.Kind == "network")
            {
                repairOriginal = session;
                repairSourceGeneration = sourceGeneration;
            }
            if (!IsDisposed)
            {
                Master.Unlock(); a.Set("pause", "yes"); b.Set("pause", "yes");
                if (sourceOnly)
                {
                    Source.ClearMedia();
                    SetSourceVisible(false);
                    deferredSource = session.B;
                    restoreLock = session.Locked;
                    sourceMute = session.Settings.MuteB;
                }
            }
            throw;
        }
        finally
        {
            Reaction.StartPaused = oldStartA; Source.StartPaused = oldStartB; restoringSession = false;
            if (!IsDisposed) { Enabled = true; UseWaitCursor = false; }
        }
    }
}
