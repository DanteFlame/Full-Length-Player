namespace FullLengthPlayer;

internal sealed partial class MainForm
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr window, bool revert);

    private async Task VerifyWindowFrame(string report)
    {
        static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Window frame: " + why);
        }
        static IntPtr Pack(Point p) => (IntPtr)((p.Y << 16) | (p.X & 0xffff));
        int Hit(Point screen) => FrameMessage(Handle, NcHitTest, IntPtr.Zero, Pack(screen)).ToInt32();
        Check(ShowInTaskbar && GetSystemMenu(Handle, false) != IntPtr.Zero && !HandleShortcut(Keys.Alt | Keys.F4, Point.Empty),
            "System menu, taskbar or Alt+F4 routing lost");
        if (!integratedFrame) return;
        await Task.Delay(150);
        int y = appHeader.Height / 2;
        var caption = appHeader.PointToScreen(new Point(LogicalToDeviceUnits(90), y));
        Check(ScreenPoint(Pack(new Point(-1250, -45))) == new Point(-1250, -45), "Signed screen coordinates");
        Check(Hit(caption) == 2 && Hit(appHeader.PointToScreen(new Point(22, y))) == 3, "Caption or system icon hit test");
        Check(Hit(appHeader.PointToScreen(new Point(100, 1))) == 12 &&
            Hit(appHeader.PointToScreen(new Point(1, 1))) == 13 &&
            Hit(appHeader.PointToScreen(new Point(appHeader.Width - 2, 1))) == 14, "Top resize zones");
        Check(Hit(sessionBar.PointToScreen(new Point(setupButton.Bounds.Left + 6, setupButton.Bounds.Top + 8))) == 1,
            "Setup behaves as a drag region");
        foreach (var button in new[] { minimizeWindow, maximizeWindow, closeWindow })
            Check(button.Visible && !string.IsNullOrEmpty(button.AccessibleName)
                && Hit(button.PointToScreen(new Point(button.Width / 2, button.Height / 2))) == 1, "Caption control inaccessible");
        Check(PointToScreen(Point.Empty).Y == Top, "Separate Windows title still present");
        var normal = Bounds;
        void CheckRestored(string step) =>
            Check(WindowState == FormWindowState.Normal && Bounds == normal,
                $"{step}: expected {normal}, actual {Bounds}, state {WindowState}, DPI {DeviceDpi}");
        maximizeWindow.PerformClick(); await Task.Delay(150);
        Check(WindowState == FormWindowState.Maximized, "Maximize command");
        maximizeWindow.PerformClick(); await Task.Delay(150);
        CheckRestored("Direct restore");
        FrameMessage(Handle, 0xA3, (IntPtr)2, Pack(caption)); // WM_NCLBUTTONDBLCLK, HTCAPTION
        await Task.Delay(180);
        Check(WindowState == FormWindowState.Maximized && maximizeWindow.AccessibleName == "Restore", "Double-click maximize");
        var work = Screen.FromControl(this).WorkingArea;
        var client = RectangleToScreen(ClientRectangle);
        Check(Rectangle.Inflate(work, 2, 2).Contains(client), "Maximized client crosses the work area");
        using (var shot = new Bitmap(appHeader.Width, appHeader.Height))
        {
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(appHeader.PointToScreen(Point.Empty), Point.Empty, shot.Size);
            shot.Save(report + ".ui-header-maximized.png");
        }
        ToggleFullscreen(); await Task.Delay(100);
        Check(!appHeader.Visible && Bounds == Screen.FromControl(this).Bounds, "Fullscreen bounds");
        ToggleFullscreen(); await Task.Delay(150);
        Check(WindowState == FormWindowState.Maximized && appHeader.Visible, "Lost maximized state");
        maximizeWindow.PerformClick(); await Task.Delay(150);
        CheckRestored("Restore after fullscreen");
        minimizeWindow.PerformClick(); await Task.Delay(150);
        Check(WindowState == FormWindowState.Minimized, "Minimize command");
        FrameMessage(Handle, SysCommand, (IntPtr)RestoreCommand, IntPtr.Zero);
        await Task.Delay(150);
        CheckRestored("Taskbar-style restore");
        Activate();
    }

    internal async Task VerifyModernUi(string report)
    {
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException("Modern UI: " + message); }
        if (Fullscreen) ToggleFullscreen();
        var a = Reaction.Surface.Handle; var b = Source.Surface.Handle;
        ClientSize = new Size(1000, 700); Location = new Point(0, 0);
        setupButton.Checked = true;
        await VerifyWindowFrame(report);
        var help = sessionBar.Items.OfType<ToolStripDropDownButton>().Single(i => i.Text == "Help");
        Check(help.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text).Order().SequenceEqual(new[] { "Appearance…", "Playback diagnostics…" }), "Help tools missing");
        Check(!sessionBar.Items.OfType<ToolStripDropDownButton>().Single(i => i.Text == "Session").DropDownItems.Cast<ToolStripItem>().Any(i => i.Text is "Appearance…" or "Playback diagnostics…"), "Help tools remain in Session");
        for (int page = 0; page < 3; page++)
        {
            ShowSetupPage(page); await Task.Delay(200);
            Check(setupPages[page].Visible, "Selected setup page is hidden");
            Check(setupTabs.All(t => t.Visible && t.Width > 60), "Setup tabs clipped");
            Check(!setupButton.IsOnOverflow && setupButton.Bounds.Width > 30, "Setup button hidden in overflow at normal size");
            Check(sessionBar.Items.Cast<ToolStripItem>().Where(i => i.Text.StartsWith("Fullscreen")).All(i => !i.IsOnOverflow), "Fullscreen button hidden at normal size");
            Check(Composition.Width > 400 && Composition.Height > 400, "Preview lost usable space");
            if (page == 1)
                foreach (var (key, input) in layoutInputs)
                {
                    var rect = input.RectangleToScreen(input.ClientRectangle);
                    Check(input.Visible && compositionBar.RectangleToScreen(compositionBar.ClientRectangle).Contains(rect), "Layout field clipped: " + key + " " + rect);
                    for (Control? parent = input.Parent; parent != null && parent != compositionBar; parent = parent.Parent)
                        Check(parent.RectangleToScreen(parent.ClientRectangle).Contains(rect), "Layout group clips " + key);
                }
            using var shot = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, shot.Size);
            shot.Save(report + $".ui-{page}.png");
        }
        await VerifyPolish(report);
        await VerifyAnchors(report);
        int width = Composition.Width, setupHeight = transportPanel.Height;
        setupButton.Checked = false; await Task.Delay(100);
        Check(Composition.Width > width + 200, "Setup toggle did not expand preview");
        Check(transportPanel.Height < setupHeight && !mixA.Visible && !mixB.Visible
            && masterTimeline.Visible && playButton.Visible && !replayButton.IsOnOverflow && !speedMenu.IsOnOverflow,
            "Watch transport did not compact or lost actions");
        using (var watch = new Bitmap(ClientSize.Width, ClientSize.Height))
        {
            using (var g = Graphics.FromImage(watch)) g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, watch.Size);
            watch.Save(report + ".ui-watch.png");
        }
        ToggleFullscreen(); await Task.Delay(100);
        Check(Composition.Size == ClientSize && !inspector.Visible, "Fullscreen chrome remained visible");
        var geometry = (Composition.CanvasBounds, Composition.SourceBounds, Composition.ReactionBounds);
        Check(Hud.Visible && !hudFallback && Hud.MixA.Visible && Hud.MixB.Visible && !Hud.Obstructed(Composition),
            "Fullscreen transport behind video");
        using (var shot = new Bitmap(ClientSize.Width, ClientSize.Height))
        {
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, shot.Size);
            shot.Save(report + ".ui-fullscreen.png");
        }
        foreach (var size in new[] { new Size(1024, 768), new Size(1280, 720), new Size(640, 360) })
        {
            Hud.Arrange(size, false);
            var shown = Hud.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
            foreach (var c in shown)
            {
                Check(Hud.ClientRectangle.Contains(c.Bounds), "HUD clipped at " + size + ": " + c.AccessibleName);
                Check(!shown.Any(other => other != c && other.Bounds.IntersectsWith(c.Bounds)), "HUD overlap at " + size + ": " + c.AccessibleName);
            }
        }
        ArrangeHud();
        HideHud();
        Check(!Hud.Visible && geometry == (Composition.CanvasBounds, Composition.SourceBounds, Composition.ReactionBounds),
            "Auto-hide moved native video");
        RevealFullscreen();
        Composition.BringToFront();
        checkHudAt = 0;
        UpdateFullscreen(Environment.TickCount64, Cursor.Position, true);
        Check(hudFallback && Hud.Top == Composition.Bottom && !Hud.Obstructed(Composition), "Covered HUD failed to reserve a strip");
        HideHud();
        Hud.BringToFront();
        Check(Composition.Size == ClientSize, "Fallback did not restore canvas");
        ToggleFullscreen(); await Task.Delay(100);
        Check(!inspector.Visible, "Fullscreen forgot hidden setup panel");
        setupButton.Checked = true; ShowSetupPage(1);
        ToggleFullscreen(); ToggleFullscreen();
        Check(inspector.Visible && compositionBar.Visible, "Fullscreen forgot selected layout tab");
        Check(Reaction.Surface.Handle == a && Source.Surface.Handle == b, "UI recreated native surfaces");
        Check(layoutInputs.Count == 8 && layoutInputs.Values.All(c => !c.IsDisposed), "Layout controls lost");
        ClientSize = new Size(640, 480); await Task.Delay(100);
        Check(setupButton.Available && sessionBar.Visible && masterBar.Visible, "Small window lost access to controls");
        Check(backFive.Left >= 0 && forwardFive.Right <= masterBar.Left && masterBar.Right <= transportPanel.Width,
            "Compact transport overlaps");
        ShowSetupPage(0);
    }
}
