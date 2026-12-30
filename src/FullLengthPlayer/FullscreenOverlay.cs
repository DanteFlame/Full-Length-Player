using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace FullLengthPlayer;

// A shaped sibling HWND keeps the video uncovered between controls. No video copies,
// transparent WinForms backgrounds, or changes of parent for the native players.
internal sealed class FullscreenOverlay : Panel
{
    internal MediaSlider Timeline { get; } = new() { Primary = true, Maximum = 10000, AccessibleName = "Fullscreen timeline" };
    internal MediaSlider MixA { get; } = new();
    internal MediaSlider MixB { get; } = new();
    internal Label LevelA { get; } = Caption();
    internal Label LevelB { get; } = Caption();
    internal Button Play { get; } = new() { AccessibleName = "Play" };
    internal Button BackFive { get; } = new() { Text = "↶ 5", AccessibleName = "Back five seconds" };
    internal Button ForwardFive { get; } = new() { Text = "5 ↷", AccessibleName = "Forward five seconds" };
    internal Button Replay { get; } = new() { Text = "What Did They Say?" };
    internal Button Rate { get; } = new() { AccessibleName = "Toggle normal speed" };
    internal Button CancelWaitButton { get; } = new() { Text = "Cancel wait", Visible = false };
    internal Button ExitButton { get; } = new() { Text = "Exit fullscreen" };
    private static Label Caption() => new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Label position = Caption(), duration = Caption(), state = Caption(), title = Caption();
    private readonly Panel badge = new();
    private bool solo, waiting, compact, replaying;
    internal bool Dragging { get; private set; }
    internal event Action<double>? Seek;
    internal event Action? Activity;
    internal event Action? ExitRequested;
    internal event Action? CancelWaitRequested;
    [DllImport("user32.dll")] private static extern IntPtr GetCapture();
    internal bool Busy => Dragging || (Visible && IsChild(Handle, GetCapture()));

    internal FullscreenOverlay()
    {
        Visible = false;
        DoubleBuffered = true;
        Font = new Font("Segoe UI Semibold", 10);
        Controls.AddRange(new Control[] { badge, title, ExitButton, CancelWaitButton, BackFive, Play, ForwardFive,
            state, Rate, LevelA, MixA, LevelB, MixB, Replay, position, Timeline, duration });
        PlayerTheme.Apply(this);
        BackColor = PlayerTheme.Background;
        foreach (Control c in Controls)
        {
            if (c is not Button) c.BackColor = BackColor;
            c.MouseDown += (_, _) => Activity?.Invoke();
            c.MouseUp += (_, _) => Activity?.Invoke();
        }
        badge.Paint += (_, e) => { if (FindForm()?.Icon is { } icon) e.Graphics.DrawIcon(icon, badge.ClientRectangle); };
        title.Text = "Full Length Player";
        state.ForeColor = LevelA.ForeColor = PlayerTheme.Accent;
        CancelWaitButton.ForeColor = LevelB.ForeColor = PlayerTheme.Orange;
        ExitButton.ForeColor = Color.White;
        Play.BackColor = Play.FlatAppearance.MouseOverBackColor = Play.FlatAppearance.MouseDownBackColor = BackColor;
        BackFive.BackColor = ForwardFive.BackColor = Rate.BackColor = BackColor;
        BackFive.Font = ForwardFive.Font = new Font("Segoe UI Semibold", 13);
        CancelWaitButton.Click += (_, _) => CancelWaitRequested?.Invoke();
        ExitButton.Click += (_, _) => ExitRequested?.Invoke();
        Timeline.MouseDown += (_, e) => Dragging = e.Button == MouseButtons.Left;
        Timeline.MouseUp += (_, e) => { Dragging = false; if (e.Button == MouseButtons.Left) Seek?.Invoke(Timeline.Value / 10000.0); };
        Timeline.MouseCaptureChanged += (_, _) => { if (!Timeline.Capture) Dragging = false; };
        Timeline.KeyUp += (_, e) => { if (e.KeyCode is Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Left or Keys.Right) { Activity?.Invoke(); Seek?.Invoke(Timeline.Value / 10000.0); } };
    }

    internal bool Covers(Point screen) => Visible && Region?.IsVisible(PointToClient(screen)) == true;

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
    internal bool Obstructed(Control video)
    {
        foreach (Control target in new Control[] { Play, ExitButton, Timeline, BackFive, ForwardFive, Replay })
        {
            if (!target.Visible) continue;
            var hit = WindowFromPoint(target.PointToScreen(new Point(target.Width / 2, target.Height / 2)));
            if (hit == video.Handle || IsChild(video.Handle, hit)) return true;
        }
        return false;
    }

    internal void Arrange(Size viewport, bool fallback)
    {
        int P(int value) => LogicalToDeviceUnits(value);
        compact = fallback || viewport.Height < P(510) || viewport.Width < P(560);
        int w = viewport.Width, h = compact ? P(144) : viewport.Height;
        SetBounds(0, viewport.Height - h, w, h);
        int edge = P(14), mid = w / 2, line = h - P(44);
        int stamp = P(w < P(500) ? 68 : 88);
        position.SetBounds(0, line, stamp, P(44));
        duration.SetBounds(w - stamp, line, stamp, P(44));
        Timeline.SetBounds(stamp, line, Math.Max(1, w - 2 * stamp), P(44));
        int center = compact ? P(74) : (int)(h * .46);
        int spread = compact ? P(54) : w / 3;
        void Circle(Button b, int x, int size) => b.SetBounds(x - size / 2, center - size / 2, size, size);
        Circle(Play, mid, P(compact ? 48 : 68));
        Circle(BackFive, mid - spread, P(compact ? 46 : 56));
        Circle(ForwardFive, mid + spread, P(compact ? 46 : 56));
        int top = compact ? P(2) : P(12);
        ExitButton.SetBounds(w - P(148), top, P(136), P(44));
        CancelWaitButton.SetBounds(w - P(270), top, P(114), P(44));
        badge.Visible = !compact;
        title.Visible = !compact || w >= P(520);
        badge.SetBounds(edge + P(9), top + P(7), P(30), P(30));
        title.SetBounds(compact ? P(80) : badge.Right, top, compact ? Math.Max(1, w - P(360)) : P(148), P(44));
        int card = Math.Clamp((int)(w * .30), P(236), P(330));
        int y = line - P(solo ? 144 : 184);
        state.Visible = !compact;
        state.SetBounds(edge, y, card - P(100), P(44));
        Rate.SetBounds(compact ? P(4) : card - P(82), compact ? top : y, P(68), P(44));
        Rate.Visible = !compact || !waiting || w >= P(350);
        void Mix(Label label, MediaSlider slider, int row, bool visible)
        {
            label.Visible = slider.Visible = visible;
            label.SetBounds(P(6), row, P(78), P(40));
            slider.SetBounds(label.Right, row, card - label.Right - P(10), P(40));
        }
        Mix(LevelA, MixA, y + P(44), !compact);
        Mix(LevelB, MixB, y + P(84), !compact && !solo);
        Replay.Text = compact ? "H" : replaying ? "End replay" : "What Did They Say?";
        Replay.AccessibleName = "What Did They Say?";
        Replay.SetBounds(compact ? w - P(54) : edge, line - P(50), compact ? P(44) : card - edge * 2, P(44));

        var shape = new Region(ClientRectangle);
        if (!compact)
        {
            shape.MakeEmpty();
            shape.Union(new Rectangle(0, line, w, h - line));
            shape.Union(new Rectangle(0, y, card, line - y));
            shape.Union(Rectangle.FromLTRB(edge, top, title.Right, title.Bottom));
            shape.Union(ExitButton.Bounds);
            if (waiting) shape.Union(CancelWaitButton.Bounds);
            foreach (Button b in new[] { BackFive, Play, ForwardFive })
            {
                using var disc = new GraphicsPath();
                disc.AddEllipse(b.Bounds);
                shape.Union(disc);
            }
        }
        Region = shape;
    }

    internal void UpdateState(bool ready, bool single, bool seeking, string alignment, double speed, string? playAction, bool replay)
    {
        if (solo != single || waiting != seeking)
        {
            solo = single; waiting = seeking;
            CancelWaitButton.Visible = seeking;
            if (Visible && Parent is MainForm form) form.ArrangeHud();
        }
        Play.AccessibleName = playAction;
        Play.Enabled = BackFive.Enabled = ForwardFive.Enabled = ready || seeking;
        Rate.Enabled = Replay.Enabled = Timeline.Enabled = ready;
        state.Text = alignment;
        Rate.Text = $"{speed:0.##}×";
        replaying = replay;
        if (!compact) Replay.Text = replay ? "End replay" : "What Did They Say?";
        if (!ready) UpdatePosition(0, 0);
    }

    internal void UpdatePosition(double elapsed, double length, string? status = null)
    {
        if (!Dragging) Timeline.Value = length > 0 ? (int)Math.Clamp(elapsed / length * 10000, 0, 10000) : 0;
        string Stamp(double s) => TimeSpan.FromSeconds(Math.Max(0, s)).ToString(length >= 3600 ? @"h\:mm\:ss" : @"mm\:ss");
        position.Text = Stamp(elapsed);
        duration.Text = Stamp(length);
        title.Text = status ?? "Full Length Player";
    }
}
