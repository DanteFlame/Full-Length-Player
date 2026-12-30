namespace FullLengthPlayer;

// Temporary listening state. Media replacement and manual edits restore it first.
internal sealed class CommentaryReplay(PlayerPane a, PlayerPane b, MasterTransport master)
{
    private sealed record Mix(double Speed, double Volume, string Mute)
    {
        internal static Mix Capture(PlayerPane pane, MpvPlayer player) =>
            new(player.Number("speed"), pane.Volume, player.Get("mute") ?? "no");
        internal void Restore(PlayerPane pane)
        {
            pane.Player?.Set("speed", Speed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            pane.SetVolume(Volume);
            pane.Player?.Set("mute", Mute);
        }
    }
    private sealed record Saved(double ReturnTime, Mix Reaction, Mix? Source);
    private Saved? saved;
    private long soloSeekDeadline;
    private void TriggerSolo()
    {
        if (!master.Ready || a.Player is not { } player) throw new InvalidOperationException("Load Reaction A first.");
        if (player.Get("seeking") == "yes") throw new InvalidOperationException("Wait for seeking to finish before replaying commentary.");
        double time = master.TimelineTime;
        if (time <= .05) return;
        saved = new(time, Mix.Capture(a, player), null);
        try
        {
            soloSeekDeadline = Environment.TickCount64 + (player.IsNetworkMedia ? 120000 : 15000);
            master.SetSpeed(1);
            a.SetVolume(100); player.Set("mute", "no");
            master.SeekReaction(Math.Max(0, time - 10));
            player.Set("pause", "no");
        }
        catch { Cancel(); throw; }
    }
    internal bool Active => saved != null;
    internal void Trigger()
    {
        if (Active) { Cancel(); return; }
        if (master.Solo) { TriggerSolo(); return; }
        var p = master.Snapshot() ?? throw new InvalidOperationException("Load both videos first.");
        if (!master.Locked) throw new InvalidOperationException("Lock the alignment before replaying commentary.");
        if (master.SeekingTogether || p.A.Get("seeking") == "yes" || p.B.Get("seeking") == "yes")
            throw new InvalidOperationException("Wait for seeking to finish before replaying commentary.");
        if (master.TimelineTime - master.TimelineStart <= 0.05) return;
        bool paused = p.A.Get("pause") == "yes" && p.B.Get("pause") == "yes";
        saved = new(master.TimelineTime, Mix.Capture(a, p.A), Mix.Capture(b, p.B));
        try
        {
            master.SetSpeed(1);
            a.SetVolume(100); p.A.Set("mute", "no"); p.B.Set("mute", "yes");
            master.SeekReaction(Math.Max(master.TimelineStart, saved.ReturnTime - 10));
            if (paused) master.TogglePause(); // Change the coordinated seek's resume intent.
        }
        catch { Cancel(); throw; }
    }
    internal void Tick()
    {
        if (saved is not { } state) return;
        if (state.Source == null)
        {
            if (!master.Solo || a.PlaybackError != null) { Cancel(); return; }
            if (a.Player?.Get("seeking") == "yes")
            {
                if (Environment.TickCount64 >= soloSeekDeadline) { a.Player.Set("pause", "yes"); Cancel(); }
                return;
            }
        }
        else if (!master.Locked || master.SeekSuspended) { Cancel(); return; }
        if (master.SeekingTogether) return;
        if (a.Player is { } player && (master.TimelineTime >= state.ReturnTime || master.TimelineTime >= master.TimelineEnd - 0.05)) Cancel();
    }
    internal void Cancel()
    {
        if (saved is not { } state) return;
        saved = null;
        // Restore without an additional seek at the end of the replay.
        state.Reaction.Restore(a);
        state.Source?.Restore(b);
    }
}
