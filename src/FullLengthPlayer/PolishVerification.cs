using System.Runtime.InteropServices;
namespace FullLengthPlayer;
internal sealed partial class MainForm
{
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    internal async Task VerifyPolish(string report)
    {
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException("UI polish: " + message); }
        async Task Click(Control control, double fraction)
        {
            Cursor.Position = control.PointToScreen(new Point(10 + (int)((control.Width - 20) * fraction), control.Height / 2));
            mouse_event(2, 0, 0, 0, UIntPtr.Zero); await Task.Delay(40);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero); await Task.Delay(100);
        }
        ClientSize = new Size(1000, 700); ShowSetupPage(0); Activate();
        await Click(masterTimeline, .45);
        long deadline = Environment.TickCount64 + 10000;
        while (Master.SeekingTogether && Environment.TickCount64 < deadline) await Task.Delay(50);
        Check(!Master.SeekingTogether && Math.Abs(Master.TimelineTime - (Master.TimelineStart + .45 * (Master.TimelineEnd - Master.TimelineStart))) < .25, "Custom timeline mouse seeking failed");
        Check(Master.Locked && masterTimeline.SharedRange is { } overlap && overlap.Start >= 0 && overlap.End <= 1 && overlap.Start < overlap.End, "Overlap band missing");
        Check(SharedTimelineHint(.5).Contains("Both videos"), "Hover hint lost overlap meaning");
        Check(Math.Abs(playButton.Left + playButton.Width / 2 - transportPanel.Width / 2) <= 1
            && backFive.Right <= playButton.Left && forwardFive.Left >= playButton.Right && forwardFive.Right <= masterBar.Left,
            "Playback controls off centre or overlapping");
        Check(!speedMenu.IsOnOverflow && !replayButton.IsOnOverflow && mixA.Visible && mixB.Visible, "Desktop controls missing");
        var a = Reaction.Player!; var b = Source.Player!;
        Check(a.Get("pause") == "yes" && b.Get("pause") == "yes", "Timeline seek unexpectedly resumed");
        await Click(playButton, .5);
        Check(a.Get("pause") == "no" && b.Get("pause") == "no", "Play button did not start the pair");
        await Click(playButton, .5);
        Check(a.Get("pause") == "yes" && b.Get("pause") == "yes", "Pause button did not hold the pair");
        double beforeJump = Master.TimelineTime;
        await Click(forwardFive, .5);
        deadline = Environment.TickCount64 + 10000;
        while (Master.SeekingTogether && Environment.TickCount64 < deadline) await Task.Delay(50);
        Check(Math.Abs(Master.TimelineTime - beforeJump - 5) < .2 && Master.Locked, "Forward button seek failed");
        var volume = Reaction.Controls.OfType<FlowLayoutPanel>().SelectMany(p => p.Controls.OfType<MediaSlider>()).Single();
        Reaction.SetVolume(100); Reaction.UpdatePlayback(); int volumeLeft = volume.Left;
        Reaction.SetVolume(9); Reaction.UpdatePlayback();
        Check(volume.Left == volumeLeft, "Volume percentage shifted slider hit target");
        double sourceVolume = Source.Volume;
        await Click(volume, .35);
        Check(Math.Abs(Reaction.Volume - 35) <= 1 && Source.Volume == sourceVolume, "Volume slider did not isolate players");
        Check(mixA.Value == volume.Value, "Quick mix missed an inspector edit");
        await Click(mixB, .4);
        Check(Math.Abs(Source.Volume - 40) <= 1 && Reaction.Volume == volume.Value, "Quick mix changed the other player");
        Source.SetVolume(sourceVolume);
        ShowSetupPage(1);
        var sliders = layoutInputs["Source %"].Parent!.Controls.OfType<MediaSlider>().ToArray();
        var sizeSlider = sliders.Single(s => s.Accent == PlayerTheme.Orange);
        var zoomSlider = sliders.Single(s => s.Accent == PlayerTheme.Accent);
        sizeSlider.Value = 61; zoomSlider.Value = 125;
        Check(Composition.SourceFraction == .61 && Composition.Zoom == 1.25, "Inspector sliders lost numeric bindings");
        ((NumericUpDown)layoutInputs["Source %"]).Value = 70;
        Check(sizeSlider.Value == 70, "Numeric source size did not update slider");
        ((NumericUpDown)layoutInputs["Crop top %"]).Value = 20;
        ((NumericUpDown)layoutInputs["Pan X %"]).Value = 30;
        double oldOffset = Master.Offset;
        ResetLayoutGroup(new[] { "Crop top %", "Crop bottom %" });
        Check(Composition.CropTop == 0 && Composition.PanX == .3 && Master.Offset == oldOffset, "Crop reset changed unrelated settings");
        ResetLayoutGroup(new[] { "Pan X %", "Pan Y %", "Reaction zoom %" });
        Check(Composition.PanX == 0 && Composition.Zoom == 1, "Framing reset failed");
        using var url = new NetworkSourceDialog(true);
        url.Show(this); await Task.Delay(100);
        Check(url.BackColor == PlayerTheme.Surface && url.Controls.OfType<TextBox>().All(t => t.ForeColor == PlayerTheme.Ink), "URL dialog theme missing");
        void CaptureDialog(Form dialog, string name)
        {
            using var shot = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(dialog.PointToScreen(Point.Empty), Point.Empty, shot.Size);
            shot.Save(report + ".ui-" + name + ".png");
        }
        CaptureDialog(url, "url"); url.Close();
        using var audio = new AudioSyncDialog(Reaction.CaptureAudio(), Source.CaptureAudio(), 10, 12, 40, 40);
        audio.Show(this); await Task.Delay(100); CaptureDialog(audio, "audio"); audio.Close();
        using var diagnostics = new PlaybackDiagnostics(Reaction, Source);
        diagnostics.Show(this); await Task.Delay(100); CaptureDialog(diagnostics, "diagnostics"); diagnostics.Close();
        ActiveControl = null;
    }
}
