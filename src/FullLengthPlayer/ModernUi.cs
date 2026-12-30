namespace FullLengthPlayer;

internal sealed partial class MainForm
{
    private readonly Panel transportPanel = new() { Dock = DockStyle.Bottom, Height = 116 };
    private readonly Panel inspector = new() { Dock = DockStyle.Right, Width = 352, Padding = new Padding(12) };
    private readonly Panel inspectorPages = new() { Dock = DockStyle.Fill };
    private readonly ToolStripButton setupButton = new("Setup") { CheckOnClick = true, Checked = true };
    private readonly List<Button> setupTabs = new();
    private readonly List<Control> setupPages = new();
    private bool setupWanted = true;
    private int setupPage;
    private void BuildModernUi()
    {
        SuspendLayout();
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(1280, 800);
        BackColor = PlayerTheme.Background;
        // Reparent the controls only. Native MPV windows stay in the composition.
        foreach (Control c in new Control[] { playerControls, compositionBar, info, masterTimeline, masterStatus, syncBar, masterBar, sessionBar }) Controls.Remove(c);
        playerControls.Controls.Clear();
        var sessionMenu = new ToolStripDropDownButton("Session");
        var helpMenu = new ToolStripDropDownButton("Help");
        foreach (ToolStripItem item in sessionBar.Items.Cast<ToolStripItem>().ToArray())
            (item.Text is "Appearance…" or "Playback diagnostics…" ? helpMenu : sessionMenu).DropDownItems.Add(item);
        sessionBar.Items.Add(sessionMenu);
        sessionBar.Items.Add(helpMenu);
        setupButton.CheckedChanged += (_, _) => { setupWanted = setupButton.Checked; LayoutModernChrome(); };

        showSource.Click += async (_, _) =>
        {
            if (Master.Solo && deferredSource != null && !CanCaptureSession)
            {
                MessageBox.Show(this, "Wait for Reaction A to finish loading or seeking.", "Show Source B");
                return;
            }
            try { await ToggleSource(); }
            catch (Exception) when (IsDisposed) { }
            catch (Exception) when (!verificationMode)
            {
                if (Master.Solo && deferredSource != null)
                {
                    if (MessageBox.Show(this, "The saved source could not be opened. Show an empty B instead? This removes the retained source from the current session.",
                        "Show Source B", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    {
                        deferredSource = null;
                        SetSourceVisible(true, realign: false);
                    }
                }
                else MessageBox.Show(this, "Could not switch playback mode. Check both videos before continuing.", "Show Source B");
            }
        };
        Reaction.MediaReplaced += () => restoreLock = false;
        Source.MediaReplaced += () => restoreLock = false;
        var fullscreenButton = new ToolStripButton("Fullscreen  ↗");
        fullscreenButton.Click += (_, _) => ToggleFullscreen();
        fullscreenButton.Alignment = showSource.Alignment = setupButton.Alignment = ToolStripItemAlignment.Right;
        sessionBar.Items.Add(fullscreenButton);
        sessionBar.Items.Add(showSource);
        sessionBar.Items.Add(setupButton);
        sessionBar.Dock = DockStyle.Fill; sessionBar.AutoSize = false;
        sessionBar.LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow;
        BuildHeader();

        BuildDesktopTransport();

        var tabs = new TableLayoutPanel { Dock = DockStyle.Top, Height = 42, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        string[] names = { "Media", "Layout", "Sync" };
        for (int i = 0; i < names.Length; i++)
        {
            int index = i; tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            var tab = new Button { Text = names[i], Dock = DockStyle.Fill, Margin = new Padding(0, 0, 3, 6), AccessibleName = names[i] + " setup" };
            tab.Paint += (_, e) =>
            {
                if (index != setupPage) return;
                using var accent = new SolidBrush(PlayerTheme.Accent);
                e.Graphics.FillRectangle(accent, 0, tab.Height - 3, tab.Width, 3);
            };
            tab.Click += (_, _) => ShowSetupPage(index); tabs.Controls.Add(tab, i, 0); setupTabs.Add(tab);
        }
        var media = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        Reaction.Dock = Source.Dock = DockStyle.Top;
        Reaction.Height = Source.Height = 246; Reaction.Padding = Source.Padding = new Padding(4);
        media.Controls.Add(Source); media.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12 }); media.Controls.Add(Reaction);
        setupPages.Add(media);
        compositionBar.Dock = DockStyle.Fill; compositionBar.WrapContents = false;
        compositionBar.FlowDirection = FlowDirection.TopDown;
        var oldLayout = compositionBar.Controls.Cast<Control>().ToArray();
        compositionBar.Controls.Clear();
        var settings = new TableLayoutPanel { Width = 304, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 0, Margin = Padding.Empty, Padding = Padding.Empty };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
        int settingRow = 0;
        void AddRow(int height) { settings.RowCount++; settings.RowStyles.Add(new RowStyle(SizeType.Absolute, height)); }
        var headings = new List<(Label Label, Color Accent)>();
        MediaSlider PercentSlider(string key, Color accent)
        {
            var number = (NumericUpDown)layoutInputs[key];
            var slider = new MediaSlider { Minimum = (int)number.Minimum, Maximum = (int)number.Maximum,
                Value = (int)number.Value, Dock = DockStyle.Fill, Margin = Padding.Empty, AccessibleName = key + " slider", Accent = accent };
            slider.HoverText = f => $"{Math.Round(slider.Minimum + f * (slider.Maximum - slider.Minimum))}%";
            slider.ValueChanged += (_, _) => { if ((int)number.Value != slider.Value) number.Value = slider.Value; };
            number.ValueChanged += (_, _) => slider.Value = (int)number.Value;
            return slider;
        }
        void Group(string title, string[] keys, Color accent)
        {
            AddRow(32);
            var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var reset = new Button { Text = "Reset", Dock = DockStyle.Right, Width = 58, AccessibleName = "Reset " + title };
            var label = new Label { Text = title, UseMnemonic = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            headings.Add((label, accent));
            label.Font = new Font("Segoe UI Semibold", 10f);
            header.Controls.Add(label); header.Controls.Add(reset);
            reset.Click += (_, _) => ResetLayoutGroup(keys);
            settings.Controls.Add(header, 0, settingRow++); settings.SetColumnSpan(header, 2);
            if (keys.Contains("Source edge"))
            {
                AddRow(22); AddRow(32); AddRow(22); AddRow(28); AddRow(28);
                void Cell(Control control, int col, int row)
                {
                    control.Dock = DockStyle.Fill;
                    control.Margin = new Padding(0, 0, 8, 3);
                    settings.Controls.Add(control, col, settingRow + row);
                }
                Cell(new Label { Text = "Canvas" }, 0, 0);
                Cell(layoutInputs["Canvas"], 0, 1);
                Cell(new Label { Text = "Source size %" }, 0, 2);
                Cell(layoutInputs["Source %"], 0, 3);
                Cell(PercentSlider("Source %", accent), 0, 4);
                Cell(new Label { Text = "Source position" }, 1, 0);
                Cell(layoutInputs["Source edge"], 1, 1);
                settings.SetRowSpan(layoutInputs["Source edge"], 4);
                settingRow += 5;
            }
            else for (int i = 0; i < keys.Length; i += 2)
            {
                AddRow(20); AddRow(30);
                for (int column = 0; column < 2 && i + column < keys.Length; column++)
                {
                    string key = keys[i + column]; var input = layoutInputs[key];
                    var caption = new Label { Text = key, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 6, 0) };
                    input.Dock = DockStyle.Top; input.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                    input.Margin = new Padding(0, 0, 6, 0);
                    settings.Controls.Add(caption, column, settingRow);
                    settings.Controls.Add(input, column, settingRow + 1);
                    if (key == "Reaction zoom %") settings.Controls.Add(PercentSlider(key, accent), 1, settingRow + 1);
                }
                settingRow += 2;
            }
            AddRow(8); settingRow++;
        }
        Group("Canvas & source", new[] { "Canvas", "Source edge", "Source %" }, PlayerTheme.Orange);
        Group("Reaction crop", new[] { "Crop top %", "Crop bottom %" }, PlayerTheme.Accent);
        Group("Reaction framing", new[] { "Pan X %", "Pan Y %", "Reaction zoom %" }, PlayerTheme.Accent);
        compositionBar.Controls.Add(settings);
        foreach (var unused in oldLayout.Where(c => c.Parent == null)) unused.Dispose();
        compositionBar.Controls.Add(new Label { Text = "Drag an orange corner to resize B.\nA anchors opposite B.", Width = 300, Height = 60, Margin = new Padding(0, 8, 0, 0) });
        setupPages.Add(compositionBar);
        syncBar.Dock = DockStyle.Fill; syncBar.FlowDirection = FlowDirection.TopDown; syncBar.WrapContents = false;
        foreach (Control c in syncBar.Controls)
        {
            c.Margin = new Padding(0, 0, 0, 10);
            if (c is Button) { c.AutoSize = false; c.Size = new Size(300, 34); }
        }
        void PairSync(string left, string right, int firstWidth)
        {
            var a = syncBar.Controls.OfType<Button>().Single(c => c.Text == left);
            var b = syncBar.Controls.OfType<Button>().Single(c => c.Text == right);
            int index = syncBar.Controls.GetChildIndex(a);
            var row = new FlowLayoutPanel { Width = 300, Height = 36, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            a.Size = new Size(firstWidth, 34); b.Size = new Size(294 - firstWidth, 34);
            a.Margin = new Padding(0, 0, 6, 0); b.Margin = Padding.Empty;
            row.Controls.Add(a); row.Controls.Add(b); syncBar.Controls.Add(row); syncBar.Controls.SetChildIndex(row, index);
        }
        PairSync("Lock current alignment", "Unlock", 216);
        PairSync("−0.05 s", "+0.05 s", 147);
        syncStatus.AutoSize = false; syncStatus.Size = new Size(300, 130);
        setupPages.Add(syncBar);
        foreach (Control page in setupPages) { inspectorPages.Controls.Add(page); page.Visible = false; }
        inspector.Controls.Add(inspectorPages); inspector.Controls.Add(tabs);
        Controls.Add(inspector); Controls.Add(transportPanel); Controls.Add(appHeader);
        PlayerTheme.Apply(appHeader); PlayerTheme.Apply(transportPanel); PlayerTheme.Apply(inspector);
        if (integratedFrame)
        {
            foreach (var button in new[] { minimizeWindow, maximizeWindow, closeWindow })
            {
                button.BackColor = PlayerTheme.Surface;
                button.Cursor = Cursors.Default;
                button.FlatAppearance.MouseOverBackColor = button == closeWindow ? Color.FromArgb(196, 43, 28) : PlayerTheme.Raised;
            }
        }
        setupButton.ForeColor = PlayerTheme.Accent;
        showSource.ForeColor = PlayerTheme.Orange;
        foreach (var heading in headings) heading.Label.ForeColor = heading.Accent;
        syncStatus.ForeColor = PlayerTheme.Accent;
        offsetInput.Width = 300;
        foreach (var tab in setupTabs) tab.Font = new Font("Segoe UI Semibold", 10f);
        StyleDesktopTransport();
        Reaction.ApplyModernStyle(); Source.ApplyModernStyle();
        speedMenu.ToolTipText = "Shared speed · A / S / D / G";
        replayButton.ToolTipText = "Commentary replay · H";
        masterTimeline.AccessibleName = "Shared timeline";
        masterTimeline.HoverText = SharedTimelineHint;
        Hud.Timeline.HoverText = SharedTimelineHint;
        ShowSetupPage(0);
        Resize += (_, _) => LayoutModernChrome();
        ResumeLayout(true); LayoutModernChrome();
    }
    internal void ResetLayoutGroup(IEnumerable<string> keys)
    {
        foreach (string key in keys)
        {
            if (layoutInputs[key] is NumericUpDown number) number.Value = key switch { "Source %" => 70, "Reaction zoom %" => 100, _ => 0 };
            else if (layoutInputs[key] is ComboBox choice) choice.SelectedIndex = key == "Canvas" ? ClosestCanvas(Screen.FromControl(this).Bounds.Size) : 0;
            else if (layoutInputs[key] is AnchorPicker anchors) { anchors.Selected = SourceAnchor.Bottom; Composition.AnchorPosition = SourceAnchor.Bottom; }
        }
        Composition.Arrange();
    }
    internal string SharedTimelineHint(double fraction)
    {
        double time = Math.Clamp(fraction, 0, 1) * Math.Max(0, Master.TimelineEnd - Master.TimelineStart);
        string label = TimeSpan.FromSeconds(time).ToString(@"hh\:mm\:ss");
        if (Master.Locked && Master.Snapshot() is { } p)
        {
            double aTime = time + Master.TimelineStart, bTime = aTime + Master.Offset;
            bool a = aTime >= 0 && aTime <= p.ADuration, b = bTime >= 0 && bTime <= p.BDuration;
            label += a && b ? " · Both videos (orange band)" : a ? " · Reaction only" : " · Source only";
        }
        return label;
    }
    internal void ShowSetupPage(int index)
    {
        setupPage = index;
        for (int i = 0; i < setupPages.Count; i++)
        {
            setupPages[i].Visible = i == index;
            setupTabs[i].BackColor = i == index ? PlayerTheme.Raised : PlayerTheme.Surface;
            setupTabs[i].ForeColor = i == index ? PlayerTheme.Accent : PlayerTheme.Muted;
        }
    }
    private void LayoutModernChrome()
    {
        if (setupPages.Count == 0) return;
        appHeader.Visible = transportPanel.Visible = !Fullscreen;
        transportPanel.Height = LogicalToDeviceUnits(!setupWanted && ClientSize.Width >= LogicalToDeviceUnits(680) ? 92 : 116);
        ArrangeDesktopTransport();
        // Keep a usable preview in narrow windows. Setup remains explicitly available.
        inspector.Visible = !Fullscreen && setupWanted;
        inspector.Width = Math.Min((int)(352 * DeviceDpi / 96f), Math.Max(260, ClientSize.Width - 180));
        Composition.Arrange();
    }
}
