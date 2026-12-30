using System.Drawing.Drawing2D;

namespace FullLengthPlayer;

internal sealed partial class MainForm
{
    private readonly Button backFive = new() { Text = "↶  5s", AccessibleName = "Back five seconds" };
    private readonly Button forwardFive = new() { Text = "5s  ↷", AccessibleName = "Forward five seconds" };
    private readonly Button playButton = new() { AccessibleName = "Play" };
    private readonly Label lockState = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label overlapKey = new() { Text = "━━   Overlap", TextAlign = ContentAlignment.MiddleRight };
    private readonly MediaSlider mixA = new(), mixB = new();
    private readonly Label levelA = new(), levelB = new();
    private readonly ToolTip transportTips = new();
    private bool showingPause, syncingMix, hasNotice, waiting, mediaReady;

    private void BuildDesktopTransport()
    {
        masterTimeline.Dock = masterStatus.Dock = masterBar.Dock = DockStyle.None;
        masterTimeline.Primary = true;
        masterBar.AutoSize = false;
        replayButton.Alignment = speedMenu.Alignment = ToolStripItemAlignment.Right;
        speedMenu.AccessibleName = "Playback speed";
        transportPanel.Controls.AddRange(new Control[] { masterStatus, lockState, overlapKey, masterTimeline,
            backFive, playButton, forwardFive, masterBar, cancelSeekButton, mixA, levelA, mixB, levelB });
        transportPanel.Disposed += (_, _) => transportTips.Dispose();
        backFive.Click += (_, _) => RunMaster(() => Master.Jump(-5));
        playButton.Click += (_, _) => RunMaster(Master.TogglePause);
        forwardFive.Click += (_, _) => RunMaster(() => Master.Jump(5));
        transportTips.SetToolTip(backFive, "Back five seconds · J");
        transportTips.SetToolTip(forwardFive, "Forward five seconds · L");
        transportTips.SetToolTip(cancelSeekButton, "Stop waiting and remain paused");
        playButton.Paint += (_, e) => PaintPlayButton(playButton, e);
        Hud.Play.Paint += (_, e) => PaintPlayButton(Hud.Play, e);
        void BindVolume(PlayerPane pane, MediaSlider slider, Label label, string letter, Color accent)
        {
            slider.WheelAdjust = true;
            slider.Accent = accent;
            slider.AccessibleName = pane.Role + " quick volume";
            slider.HoverText = f => $"{pane.Role} · {Math.Round(f * 100)}%";
            label.TextAlign = ContentAlignment.MiddleLeft;
            slider.ValueChanged += (_, _) =>
            {
                if (!syncingMix) pane.EditVolume(slider.Value);
            };
            pane.VolumeDisplayed += value =>
            {
                syncingMix = true;
                try { slider.Value = value; label.Text = $"{letter}   {value}%"; }
                finally { syncingMix = false; }
            };
        }
        BindVolume(Reaction, mixA, levelA, "A", PlayerTheme.Accent);
        BindVolume(Source, mixB, levelB, "B", PlayerTheme.Orange);
        BindVolume(Reaction, Hud.MixA, Hud.LevelA, "A", PlayerTheme.Accent);
        BindVolume(Source, Hud.MixB, Hud.LevelB, "B", PlayerTheme.Orange);
        transportPanel.Resize += (_, _) => ArrangeDesktopTransport();
    }

    private void PaintPlayButton(Button button, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float size = Math.Min(button.Width, button.Height);
        using var circle = new SolidBrush(!button.Enabled ? PlayerTheme.Raised :
            button.ClientRectangle.Contains(button.PointToClient(Cursor.Position)) ? Color.FromArgb(98, 232, 214) : PlayerTheme.Accent);
        using var ink = new SolidBrush(button.Enabled ? PlayerTheme.Background : PlayerTheme.Muted);
        g.FillEllipse(circle, 2, 2, size - 4, size - 4);
        if (showingPause)
        {
            foreach (float x in new[] { .36f, .55f }) g.FillRectangle(ink, x * size, .33f * size, .09f * size, .34f * size);
        }
        else g.FillPolygon(ink, new PointF[] { new(.40f * size, .31f * size), new(.70f * size, .5f * size), new(.40f * size, .69f * size) });
    }

    private void StyleDesktopTransport()
    {
        foreach (var button in new[] { backFive, playButton, forwardFive })
        {
            button.BackColor = PlayerTheme.Surface;
            button.Font = new Font("Segoe UI Semibold", 11f);
        }
        playButton.FlatAppearance.MouseOverBackColor = playButton.FlatAppearance.MouseDownBackColor = PlayerTheme.Surface;
        masterStatus.Font = new Font("Segoe UI Semibold", 10f);
        levelA.ForeColor = PlayerTheme.Accent;
        levelB.ForeColor = overlapKey.ForeColor = cancelSeekButton.ForeColor = PlayerTheme.Orange;
        speedMenu.Padding = replayButton.Padding = new Padding(9, 6, 9, 6);
        masterBar.Padding = Padding.Empty;
        transportTips.SetToolTip(playButton, "Play · K or Space");
    }

    private void UpdateDesktopTransport(bool playing, bool ready)
    {
        string? notice = Master.TransportNotice;
        if (showingPause != playing || waiting != Master.SeekingTogether)
        {
            showingPause = playing;
            playButton.AccessibleName = Master.SeekingTogether
                ? (playing ? "Pause after seek" : "Play when ready") : (playing ? "Pause" : "Play");
            transportTips.SetToolTip(playButton, playButton.AccessibleName + " · K or Space");
            playButton.Invalidate();
            Hud.Play.Invalidate();
        }
        backFive.Enabled = playButton.Enabled = forwardFive.Enabled = masterBar.Enabled;
        lockState.ForeColor = Master.Locked || Master.Solo ? PlayerTheme.Accent : PlayerTheme.Muted;
        lockState.Text = Master.Solo ? "Reaction A only" : Master.Locked ? $"Locked    B {Master.Offset:+0.00;-0.00;0.00} s" : "Unlocked";
        if (notice != null) masterStatus.Text = notice;
        else if (!ready) masterStatus.Text = Master.Solo ? "Load Reaction A" : "Load both videos to use shared controls";
        if (hasNotice != (notice != null) || waiting != Master.SeekingTogether || ready != mediaReady)
        {
            hasNotice = notice != null;
            waiting = Master.SeekingTogether;
            mediaReady = ready;
            ArrangeDesktopTransport();
        }
        overlapKey.Visible = setupWanted && !hasNotice && transportPanel.Width >= LogicalToDeviceUnits(680) && masterTimeline.SharedRange.HasValue;
    }

    private void ArrangeDesktopTransport()
    {
        int Px(int n) => LogicalToDeviceUnits(n);
        int w = transportPanel.ClientSize.Width;
        bool compact = w < Px(680);
        bool watch = !setupWanted && !compact;
        bool mix = setupWanted && w >= Px(900);
        int mid = compact ? Px(86) : w / 2;
        int y = watch ? Px(57) : Px(85);
        transportPanel.SuspendLayout();
        masterTimeline.SetBounds(Px(8), Px(watch ? 1 : 29), Math.Max(1, w - Px(16)), Px(30));
        playButton.SetBounds(mid - Px(25), y - Px(25), Px(50), Px(50));
        backFive.SetBounds(mid - Px(85), y - Px(20), Px(56), Px(40));
        forwardFive.SetBounds(mid + Px(29), y - Px(20), Px(56), Px(40));
        int right = mid + Px(90);
        masterBar.SetBounds(right, y - Px(20), Math.Max(1, w - right - Px(10)), Px(40));

        bool detail = mediaReady && !hasNotice;
        lockState.Visible = detail && !compact;
        overlapKey.Visible = !watch && !compact && detail && masterTimeline.SharedRange.HasValue;
        cancelSeekButton.Visible = waiting;
        masterStatus.TextAlign = watch ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter;
        int side = Math.Max(1, mid - Px(112));
        if (watch)
        {
            masterStatus.SetBounds(Px(18), Px(detail || waiting ? 28 : 30), side, Px(detail || waiting ? 28 : 56));
            lockState.SetBounds(Px(18), Px(55), side, Px(26));
            cancelSeekButton.SetBounds(Px(16), Px(57), Px(110), Px(30));
        }
        else
        {
            int margin = !compact && detail ? Px(190) : Px(10);
            masterStatus.SetBounds(margin, Px(3), Math.Max(1, w - 2 * margin - (waiting ? Px(116) : 0)), Px(30));
            lockState.SetBounds(Px(18), Px(3), Px(168), Px(30));
            overlapKey.SetBounds(w - Px(160), Px(3), Px(140), Px(30));
            cancelSeekButton.SetBounds(w - Px(120), Px(3), Px(110), Px(30));
        }
        levelA.Visible = mixA.Visible = mix;
        levelB.Visible = mixB.Visible = mix && !Master.Solo;
        int slot = Math.Min(Px(208), side / 2);
        void PlaceMix(Label label, MediaSlider slider, int x)
        {
            label.SetBounds(x, y - Px(15), Px(60), Px(30));
            slider.SetBounds(x + Px(58), y - Px(15), Math.Max(1, slot - Px(68)), Px(30));
        }
        PlaceMix(levelA, mixA, Px(18));
        PlaceMix(levelB, mixB, Px(18) + slot);
        transportPanel.ResumeLayout(false);
    }
}
