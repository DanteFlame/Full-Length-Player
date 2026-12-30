namespace FullLengthPlayer;

internal sealed partial class MainForm
{
    private readonly ToolStripButton showSource = new("Show Source B") {
        Checked = true, ToolTipText = "Turn off to play Reaction A alone. Showing B pauses both videos."
    };
    private string sourceMute = "no";
    private bool restoreLock;

    // Solo restores keep B as protected session data until the user requests it.
    private SavedMedia? deferredSource;
    internal async Task ToggleSource()
    {
        if (restoringSession) return;
        if (!Master.Solo || deferredSource == null)
        {
            SetSourceVisible(!showSource.Checked);
            return;
        }
        CancelSpeedHold(false);
        Replay.Cancel();
        Reaction.Player!.Set("pause", "yes");
        var saved = CaptureSession();
        await RestoreSession(saved with { Solo = false, Version = 1 }, sourceOnly: true);
    }

    internal void SetSourceVisible(bool visible, bool realign = true)
    {
        if (showSource.Checked == visible) return;
        var a = Reaction.Player!;
        var b = Source.Player!;
        CancelSpeedHold(false);
        gestures.Reset();
        Replay.Cancel();
        SharedSpeed.Reset();
        Source.CancelResolution();
        bool relock = visible && realign && restoreLock;
        if (!visible)
        {
            restoreLock = Master.Locked;
            sourceMute = b.Get("mute") ?? "no";
        }
        // A running normally can keep going into solo. Never carry queued
        // resume intent or start a retained source as the pair comes back.
        if (visible || Master.SeekingTogether) a.Set("pause", "yes");
        b.Set("pause", "yes");
        b.Set("mute", visible ? sourceMute : "yes");
        if (visible) b.Set("speed", a.Get("speed") ?? "1");
        Master.SetSolo(!visible);
        showSource.Checked = visible;
        Source.Visible = Source.Surface.Visible = visible;
        Composition.Solo = !visible;
        setupTabs[1].Enabled = setupTabs[2].Enabled = visible;
        compositionBar.Enabled = visible;
        if (!visible) { ShowSetupPage(0); SelectPane(Reaction); }
        masterBar.Items[0].Text = visible ? "BOTH" : "A ONLY";
        masterBar.Items[1].ToolTipText = visible ? "Play / pause both · K or Space" : "Play / pause A · K or Space";
        Composition.Arrange();
        if (relock && Master.Snapshot() is { } pair)
        {
            try { Master.SetOffset(Master.Offset, pair.ATime); }
            catch { Master.Unlock("Paused — check alignment before locking"); throw; }
        }
        UpdateMaster();
    }
}
