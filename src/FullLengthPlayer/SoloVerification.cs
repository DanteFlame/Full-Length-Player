namespace FullLengthPlayer;

internal sealed partial class MainForm
{
    // Called before the paired suite, while B has never loaded any media.
    internal async Task VerifySolo(string media, string second)
    {
        var a = Reaction.Player!; var b = Source.Player!;
        void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Solo playback: " + why);
        }
        async Task Wait(Func<bool> ready, string why)
        {
            long end = Environment.TickCount64 + 12000;
            while (!ready() || Master.SeekingTogether)
            {
                Check(Environment.TickCount64 < end, why);
                await Task.Delay(50);
            }
        }
        void Key(Keys key) => Check(HandleShortcut(key, Point.Empty), $"unhandled {key}");
        bool At(double seconds) => Math.Abs(a.Number("time-pos") - seconds) < .12 && a.Get("seeking") == "no";
        async Task WaitForReplayPosition(double seconds, string stage)
        {
            // MPV can publish time-pos before the seek flag changes. Require
            // two settled samples on separate iterations before dispatching H.
            int settled = 0;
            await Wait(() => (settled = At(seconds) && BothPaused() ? settled + 1 : 0) >= 2, stage);
        }
        bool BothPaused() => a.Get("pause") == "yes" && b.Get("pause") == "yes";
        Check(showSource.Checked && !Master.Solo && !Master.Ready, "expected paired default");
        showSource.PerformClick();
        Check(Master.Solo && !Master.Ready && !Source.Surface.Visible && !setupTabs[1].Enabled && !setupTabs[2].Enabled, "toggle did not isolate A");
        Reaction.StartPaused = true;
        Reaction.LoadVideo(media);
        await Wait(() => Master.Ready && a.Number("video-params/w") > 0 && a.Get("seeking") == "no", "A alone failed to load");
        Composition.Arrange(); UpdateMaster();
        Check(!mixB.Visible && !overlapKey.Visible && playButton.Enabled, "Solo transport exposed paired actions");
        var canvas = Composition.CanvasBounds;
        Check(BothPaused() && b.FilesLoaded == 0 && masterBar.Enabled && masterTimeline.Enabled && !syncBar.Enabled
            && Master.TimelineStart == 0 && Math.Abs(Master.TimelineEnd - 40) < .2 && Hud.Timeline.SharedRange == null,
            "wrong initial transport or duration");
        Check(Math.Abs(canvas.Width / (double)canvas.Height - 16.0/9) < .02 && Composition.ReactionBounds.Size == canvas.Size,
            "reaction did not fit the canvas");
        string soloPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".flpsession");
        try
        {
            Master.SeekReaction(4);
            await Wait(() => At(4), "A-only save setup");
            SessionStore.Save(soloPath, CaptureSession());
            var solo = SessionStore.Read(soloPath);
            Check(solo.Solo && solo.B == null && !solo.Locked, "empty B was serialized as active");
            NewSession();
            await RestoreSession(solo);
            Check(Master.Solo && !showSource.Checked && BothPaused() && At(4) && b.FilesLoaded == 0,
                "A-only session needed a source or resumed");
        }
        finally { File.Delete(soloPath); }
        Key(Keys.F2); Key(Keys.OemPeriod);
        Check(active == Reaction && !Master.Locked && Master.Offset == 0, "B shortcut escaped solo mode");
        Master.SeekReaction(7);
        await Wait(() => At(7), "absolute seek");
        Key(Keys.Right);
        await Wait(() => At(12), "five-second jump");
        Key(Keys.D);
        Reaction.SetVolume(45);
        var center = Reaction.Surface.PointToScreen(new Point(canvas.Width / 2, canvas.Height / 2));
        Check(HandleVolumeWheel(center, 120) && Reaction.Volume == 50 && a.Number("speed") == 1.25, "speed or wheel volume");
        Key(Keys.H);
        await Wait(() => Replay.Active && a.Get("pause") == "no" && a.Number("time-pos") is >= 2 and < 4, "H rewind");
        Check(a.Number("speed") == 1 && Reaction.Volume == 100, "H mix");
        Key(Keys.K);
        Check(!Replay.Active && BothPaused() && Reaction.Volume == 50 && a.Number("speed") == 1.25, "manual replay cancellation");

        Master.SeekReaction(1.25);
        await WaitForReplayPosition(1.25, "short replay setup");
        Key(Keys.H);
        await Wait(() => !Replay.Active && a.Number("time-pos") >= 1.25, "natural replay completion");
        Check(Reaction.Volume == 50 && a.Number("speed") == 1.25, "natural replay restoration");
        Key(Keys.Space);
        Key(Keys.F11);
        Check(Hud.Visible && !Hud.MixB.Visible && Hud.Play.Enabled && Hud.Timeline.SharedRange == null,
            "solo HUD exposed B or lost playback");
        Point PointAt(int tenth) => PointToScreen(new Point(ClientSize.Width * tenth / 10, ClientSize.Height / 3));
        long now = Environment.TickCount64;
        FullscreenPointer(0x0201, PointAt(1), now);
        AdvanceSpeedHold(now + 500, PointAt(1), true);
        Check(SpeedHoldActive && a.Number("speed") == 1, "fullscreen 1x hold");
        FullscreenPointer(0x0202, PointAt(1), now + 550);
        Check(!SpeedHoldActive && a.Number("speed") == 1.25, "fullscreen release");
        FullscreenPointer(0x0201, PointAt(5), now + 600);
        FullscreenPointer(0x0202, PointAt(5), now + 650);
        await Wait(() => a.Get("pause") == "no", "center tap");
        Key(Keys.Escape);
        showSource.PerformClick();
        Check(!Master.Solo && BothPaused() && !Master.Ready && b.FilesLoaded == 0, "unexpected resume or B load");

        Source.StartPaused = true;
        Source.LoadVideo(second);
        await Wait(() => Master.Ready && b.FilesLoaded > 0 && b.Get("seeking") == "no", "paired load");
        SharedSpeed.Set(1.25);
        Source.SetVolume(36);
        Master.SetOffset(2.25, 10);
        await Wait(() => At(10) && BothPaused(), "paired setup");
        var generation = b.FilesLoaded;
        Key(Keys.Space);
        Master.SeekReaction(14);
        Check(Master.ResumeAfterSeek, "queued play setup");
        showSource.PerformClick();
        await Wait(() => At(14) && b.Get("seeking") == "no", "detached seek");
        Check(BothPaused() && !Master.Locked && !Master.ResumeAfterSeek && b.Get("mute") == "yes", "queued play survived switch");
        double retained = b.Number("time-pos");
        Key(Keys.D); Key(Keys.Space);
        await Wait(() => a.Number("time-pos") > 14.5, "A did not play independently");
        Check(b.Get("pause") == "yes" && Math.Abs(b.Number("time-pos") - retained) < .08 && Source.Volume == 36, "hidden B advanced");
        showSource.PerformClick();
        await Wait(() => Master.Locked && BothPaused() && Math.Abs(b.Number("time-pos") - a.Number("time-pos") - 2.25) < .12, "paused rejoin");
        Check(Source.Surface.Visible && b.FilesLoaded == generation && Source.Volume == 36 && b.Get("mute") == "no"
            && a.Number("speed") == b.Number("speed") && Master.Offset == 2.25, "B configuration lost");
        double rate = a.Number("speed");
        Key(Keys.H);
        Check(Replay.Active && Master.ResumeAfterSeek, "paired replay setup");
        await ToggleSource();
        await Wait(() => a.Get("seeking") == "no" && b.Get("seeking") == "no", "replay seek still pending");
        Check(!Replay.Active && Master.Solo && BothPaused() && !Master.ResumeAfterSeek
            && a.Number("speed") == rate && Reaction.Volume == 50 && Source.Volume == 36 && b.Get("mute") == "yes",
            "replay intent or mix leaked into solo");
        Master.SeekReaction(16);
        await WaitForReplayPosition(16, "solo replay setup");
        Key(Keys.H);
        await Wait(() => Replay.Active && a.Get("pause") == "no" && a.Number("time-pos") < 8, "solo replay start");
        await ToggleSource();
        await Wait(() => BothPaused() && Master.Locked && Math.Abs(b.Number("time-pos") - a.Number("time-pos") - 2.25) < .12,
            "solo replay rejoin");
        Check(!Replay.Active && Master.Offset == 2.25 && a.Number("speed") == rate && b.Number("speed") == rate
            && Reaction.Volume == 50 && Source.Volume == 36 && b.Get("mute") == "no", "paired mix after solo replay");
        showSource.PerformClick();
        NewSession();
        Check(showSource.Checked && !Master.Solo && !Master.Ready, "new session must default to paired");
        Reaction.StartPaused = Source.StartPaused = false; // Restore the original verification harness.
    }
}
