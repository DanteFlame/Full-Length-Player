namespace FullLengthPlayer;
internal static class SessionVerification
{
    internal static async Task Run(MainForm form, string media)
    {
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException("Session: " + message); }
        async Task Until(Func<bool> ready)
        {
            long end = Environment.TickCount64 + 15000;
            while (!ready() || form.Master.SeekingTogether)
            { if (Environment.TickCount64 > end) throw new InvalidOperationException("Session test timed out."); await Task.Delay(50); }
        }
        var a = form.Reaction.Player!; var b = form.Source.Player!;
        form.Replay.Cancel(); form.Master.Unlock();
        form.Reaction.LoadVideo(media); form.Source.LoadVideo(Path.Combine(Path.GetDirectoryName(media)!, "source video.mkv"));
        await Until(() => a.Number("time-pos") > .1 && a.Number("time-pos") < 3 && b.Number("time-pos") > .1 && b.Number("time-pos") < 3);
        a.Set("pause", "yes"); b.Set("pause", "yes");
        form.SharedSpeed.Set(1.75); form.Reaction.SetVolume(45); form.Source.SetVolume(85);
        form.Master.SetOffset(-3.25); form.Master.SeekReaction(15);
        await Until(() => Math.Abs(a.Number("time-pos") - 15) < .1);
        var settings = form.CaptureSettings() with { Anchor = 1, Canvas = 2 };
        settings.Numbers["Crop top %"] = 12; settings.Numbers["Pan X %"] = -8;
        form.ApplySettings(settings, true);
        var saved = form.CaptureSession();
        var second = saved.B ?? throw new Exception("Expected paired source.");
        string directory = Path.Combine(Path.GetTempPath(), "Full Length Session Test " + Guid.NewGuid());
        string path = Path.Combine(directory, "pair.flpsession");
        try
        {
            SessionStore.Save(path, saved);
            var read = SessionStore.Read(path);
            Check(read.A.Location == saved.A.Location && read.Offset == -3.25, "Protected round trip lost media or offset.");
            var sensitive = saved with { A = saved.A with { Kind = "network", Location = "https://example.com/video?token=PRIVATE_SESSION_TEST", Headers = new[] { "Authorization: PRIVATE_HEADER_TEST" } } };
            SessionStore.Save(path, sensitive);
            var bytes = File.ReadAllBytes(path);
            Check(!System.Text.Encoding.UTF8.GetString(bytes).Contains("PRIVATE_"), "Session contains plaintext credentials.");
            Check(SessionStore.Read(path).A.Headers[0] == sensitive.A.Headers[0], "Protected headers were lost.");
            bytes[^1] ^= 1; File.WriteAllBytes(path, bytes);
            try { SessionStore.Read(path); throw new Exception("Tampered session was accepted."); } catch (InvalidOperationException) { }
            SessionStore.Save(path, saved);
            form.Master.SeekReaction(25); await Until(() => Math.Abs(a.Number("time-pos") - 25) < .1);
            form.SharedSpeed.Set(1); form.Reaction.SetVolume(10);
            await form.RestoreSession(SessionStore.Read(path));
            Check(a.Get("pause") == "yes" && b.Get("pause") == "yes", "Restore started playback.");
            Check(Math.Abs(a.Number("time-pos") - 15) < .1 && Math.Abs(b.Number("time-pos") - 11.75) < .1, "Restored positions are wrong.");
            Check(form.Master.Locked && form.Master.Offset == -3.25, "Lock was lost.");
            Check(a.Number("speed") == 1.75 && b.Number("speed") == 1.75 && form.Reaction.Volume == 45 && form.Source.Volume == 85, "Speed/volumes not restored.");
            Check(form.Composition.TopAnchor && Math.Abs(form.Composition.CropTop - .12) < .001 && Math.Abs(form.Composition.CanvasAspect - 1.6) < .001, "Layout not restored.");
            Check(a.Get("aid") == saved.A.Audio && b.Get("sid") == second.Subtitles, "Selected tracks not restored.");
            Check(!read.Solo && read.Version == 1, "Legacy paired file changed mode.");
            await form.ToggleSource();
            form.Master.SeekReaction(18);
            await Until(() => a.Get("seeking") == "no" && Math.Abs(a.Number("time-pos") - 18) < .1);
            SessionStore.Save(path, form.CaptureSession());
            var solo = SessionStore.Read(path);
            Check(solo.Solo && solo.Locked && solo.Offset == -3.25 && solo.B?.Location == second.Location
                && solo.B!.Audio == second.Audio && solo.B!.Subtitles == second.Subtitles
                && solo.Settings.MuteB == saved.Settings.MuteB, "Solo save lost retained source or mix.");
            var absent = solo with { B = second with { Location = Path.Combine(directory, "offline.mkv") } };
            await form.RestoreSession(absent);
            Check(form.Master.Solo && !form.Source.HasMedia && form.CaptureSession().B?.Location == absent.B!.Location,
                "Offline optional source blocked solo restore or vanished.");
            try { await form.ToggleSource(); throw new Exception("Offline source unexpectedly opened."); }
            catch (FileNotFoundException) { }
            Check(form.Master.Solo && a.Get("pause") == "yes" && Math.Abs(form.Master.TimelineTime - 18) < .2,
                "Failed source activation disrupted A.");
            await form.RestoreSession(solo);
            Check(form.Master.Solo && !form.Master.Locked && form.Master.Offset == -3.25
                && a.Get("pause") == "yes" && b.Get("pause") == "yes" && b.Get("mute") == "yes"
                && Math.Abs(form.Master.TimelineTime - 18) < .2 && form.CaptureSession().B?.Location == second.Location,
                "Solo restore changed playback intent or retained configuration.");
            var generation = a.FilesLoaded;
            await form.ToggleSource();
            Check(a.FilesLoaded == generation && form.Master.Locked && form.Master.Offset == -3.25
                && Math.Abs(b.Number("time-pos") - 14.75) < .2 && a.Get("pause") == "yes" && b.Get("pause") == "yes"
                && a.Number("speed") == 1.75 && b.Number("speed") == 1.75 && form.Reaction.Volume == 45
                && form.Source.Volume == 85 && b.Get("mute") == saved.Settings.MuteB && b.Get("aid") == second.Audio
                && form.Composition.TopAnchor && Math.Abs(form.Composition.CropTop - .12) < .001, "Deferred B rejoin failed.");
            await form.RestoreSession(saved);
            var missing = saved with { A = saved.A with { Location = Path.Combine(directory, "missing.mkv") } };
            try { await form.RestoreSession(missing); throw new Exception("Missing file was accepted."); } catch (FileNotFoundException) { }
            Check(form.Master.Locked && Math.Abs(a.Number("time-pos") - 15) < .1, "Missing file changed current playback.");
            // Both ends of the combined timeline need to survive a saved session.
            await form.RestoreSession(saved with { Clock = 41 });
            Check(Math.Abs(form.Master.TimelineTime - 41) < .15 && b.Get("pause") == "yes", "Source-only tail not restored.");
            await form.RestoreSession(saved with { Offset = 3, Clock = -2 });
            Check(Math.Abs(form.Master.TimelineTime + 2) < .15 && a.Get("pause") == "yes", "Source-only preamble not restored.");
            await form.RestoreSession(saved with { Locked = false });
            Check(!form.Master.Locked && Math.Abs(a.Number("time-pos") - saved.A.Position) < .1 && Math.Abs(b.Number("time-pos") - second.Position) < .1, "Independent positions not restored.");
            await form.RestoreSession(saved);
            using (var streams = new NetworkVerification(Path.GetDirectoryName(media)!))
            {
                var remote = saved with {
                    A = saved.A with { Kind = "network", Location = streams.BaseUrl + "/plain/video.mkv", Referer = "", Headers = Array.Empty<string>() },
                    B = second with { Kind = "network", Location = streams.BaseUrl + "/plain/video.mkv", Referer = "", Headers = Array.Empty<string>() }
                };
                await form.RestoreSession(remote);
                Check(form.Master.Locked && Math.Abs(a.Number("time-pos") - 15) < .2 && Math.Abs(b.Number("time-pos") - 11.75) < .2, "Dual remote locked restore lost alignment");
                Check(a.Get("pause") == "yes" && b.Get("pause") == "yes" && form.RestoreStatus == "Completed (paused)", "Dual remote restore did not finish paused");
                await form.RestoreSession(remote with { Locked = false });
                Check(Math.Abs(a.Number("time-pos") - remote.A.Position) < .2 && Math.Abs(b.Number("time-pos") - remote.B!.Position) < .2, "Dual remote independent positions incorrect");
            }
            await VerifyRepair(form, media, saved, directory);
            await form.RestoreSession(saved);
            form.Replay.Trigger(); await Until(() => form.Replay.Active);
            var duringReplay = form.CaptureSession();
            Check(!form.Replay.Active && duringReplay.Settings.Speed == 1.75 && duringReplay.Settings.VolumeA == 45 && duringReplay.Settings.VolumeB == 85, "Temporary replay settings leaked into save.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private static async Task VerifyRepair(MainForm form, string media, SavedSession saved, string directory)
    {
        void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException("Repair: " + why); }
        using var server = new NetworkVerification(Path.GetDirectoryName(media)!);
        NetworkSource Link(string name) => NetworkSource.Parse(server.BaseUrl + "/guard/" + name + ".m3u8?token=REPAIR_PRIVATE",
            NetworkSource.PatreonReferer, "X-Test: a,b\\c");
        var old = Link("original");
        var input = saved with
        {
            A = saved.A with { Kind = "network", Location = old.Url, Referer = old.Referer, Headers = old.Headers, Audio = "1", Subtitles = "no" },
            Settings = saved.Settings with { MuteB = "yes", Numbers = new(saved.Settings.Numbers) { ["Reaction zoom %"] = 115 } }
        };
        var a = form.Reaction.Player!; var b = form.Source.Player!;
        bool Paused() => a.Get("pause") == "yes" && b.Get("pause") == "yes";
        string path = Path.Combine(directory, "expired.flpsession");
        await form.RestoreSession(input);
        SessionStore.Save(path, input);
        var bytes = File.ReadAllBytes(path);
        server.Expired = true;
        int ga = a.FilesLoaded, gb = b.FilesLoaded;
        using (var cancel = new CancellationTokenSource())
        {
            var pending = form.RepairSession(Link("check"), cancel.Token);
            await server.Checking.Task.WaitAsync(TimeSpan.FromSeconds(10));
            cancel.Cancel();
            server.ContinueCheck.TrySetResult();
            try { await pending; throw new Exception("Cancelled repair committed."); }
            catch (OperationCanceledException) { }
        }
        try { await form.RepairSession(old, CancellationToken.None); throw new Exception("Expired URL accepted."); }
        catch (InvalidOperationException) { }
        Check(server.Rejected > 0 && Paused() && a.FilesLoaded == ga && b.FilesLoaded == gb && form.Master.Locked
            && Math.Abs(form.Master.TimelineTime - input.Clock) <= .2, "Validation disturbed the original players");

        // An expired saved file fails before its settings or seek are applied.
        try { await form.RestoreSession(SessionStore.Read(path)); throw new Exception("Expired session opened."); }
        catch (InvalidOperationException) { }
        long deadline = Environment.TickCount64 + 10000;
        while (b.FilesLoaded <= gb || b.Number("duration") <= 0)
        {
            Check(Environment.TickCount64 < deadline, "Local B did not load");
            await Task.Delay(50);
        }
        gb = b.FilesLoaded;
        Check(Paused() && form.Reaction.PlaybackError != null, "Failed open did not pause");
        try { await form.RepairSession(Link("once"), CancellationToken.None); throw new Exception("Single-use stream did not expire."); }
        catch (InvalidOperationException) { }
        Check(Paused() && b.FilesLoaded == gb && File.ReadAllBytes(path).SequenceEqual(bytes), "Late expiry changed the saved pair");
        var fresh = Link("redirect");
        await form.RepairSession(fresh, CancellationToken.None);
        var repaired = form.CaptureSession();
        Check(Paused() && b.FilesLoaded == gb && form.Master.Locked && repaired.Offset == input.Offset
            && Math.Abs(repaired.Clock - input.Clock) <= .2 && Math.Abs(b.Number("time-pos") - input.Clock - input.Offset) <= .2,
            "Retry lost source, offset or clock");
        Check((repaired.Settings with { Numbers = input.Settings.Numbers }) == input.Settings
            && input.Settings.Numbers.All(kv => repaired.Settings.Numbers[kv.Key] == kv.Value)
            && repaired.A.Audio == input.A.Audio && repaired.A.Subtitles == input.A.Subtitles
            && repaired.B!.Audio == saved.B!.Audio && repaired.A.Location == fresh.Url, "Tracks, framing or mix changed");
        Check(File.ReadAllBytes(path).SequenceEqual(bytes) && !form.RestoreStatus.Contains("REPAIR_PRIVATE"), "Repair rewrote original or exposed token");
        string copy = Path.Combine(directory, "repaired.flpsession");
        SessionStore.Save(copy, repaired);
        Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(copy)).Contains("REPAIR_PRIVATE"), "Plaintext repair token");
        await form.RestoreSession(SessionStore.Read(copy));
        Check(Paused() && form.Master.Locked && Math.Abs(form.Master.TimelineTime - input.Clock) <= .2, "Repaired file did not reopen");
        await form.RestoreSession(repaired with { Offset = 3, Clock = -2 });
        gb = b.FilesLoaded;
        await form.RepairSession(fresh, CancellationToken.None);
        Check(Paused() && form.Master.Offset == 3 && Math.Abs(form.Master.TimelineTime + 2) < .2
            && b.FilesLoaded == gb, "Repair lost the source-only preamble");
        await form.RestoreSession(repaired);
        form.SetSourceVisible(false);
        gb = b.FilesLoaded;
        await form.RepairSession(fresh, CancellationToken.None);
        Check(form.Master.Solo && Paused() && !form.Source.Surface.Visible && b.FilesLoaded == gb
            && form.CaptureSession().Locked && form.CaptureSession().B?.Location == saved.B!.Location, "Solo repair lost retained B");
        await form.ToggleSource();
        deadline = Environment.TickCount64 + 15000;
        while (form.Master.SeekingTogether)
        {
            Check(Environment.TickCount64 < deadline, "Rejoin timed out");
            await Task.Delay(50);
        }
        Check(Paused() && form.Master.Locked && form.Master.Offset == input.Offset && b.FilesLoaded == gb, "Solo rejoin after repair");
    }
}
