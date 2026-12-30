using System.Runtime.InteropServices;

namespace FullLengthPlayer;

// Keep WS_CAPTION, WS_THICKFRAME and WS_SYSMENU. Windows still owns movement,
// snapping, sizing, the system menu, keyboard commands and the taskbar entry.
internal sealed partial class MainForm
{
    private const int NcCalcSize = 0x83, NcHitTest = 0x84, SysCommand = 0x112;
    private const int MinimizeCommand = 0xF020, MaximizeCommand = 0xF030, RestoreCommand = 0xF120, CloseCommand = 0xF060;
    private readonly bool integratedFrame = !SystemInformation.HighContrast;
    private readonly HeaderPanel appHeader = new() { Dock = DockStyle.Top, Height = 52 };
    private readonly HeaderStrip sessionBar = new() { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden };
    private readonly Button minimizeWindow = new(), maximizeWindow = new(), closeWindow = new();

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr FrameMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr window);

    private static Point ScreenPoint(IntPtr value) =>
        new(unchecked((short)value.ToInt64()), unchecked((short)(value.ToInt64() >> 16)));

    // Empty child windows must pass hit tests through to the form. Toolbar
    // actions, including the small-window overflow menu, remain client input.
    private sealed class HeaderPanel : Panel
    {
        internal HeaderPanel() { DoubleBuffered = true; ResizeRedraw = true; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NcHitTest)
            {
                Point point = PointToClient(ScreenPoint(m.LParam));
                var child = GetChildAtPoint(point);
                if (child == null || (child is HeaderStrip strip && !strip.ActionAt(strip.PointToClient(ScreenPoint(m.LParam)))))
                { m.Result = (IntPtr)(-1); return; }
            }
            base.WndProc(ref m);
        }
    }
    private sealed class HeaderStrip : ToolStrip
    {
        internal bool ActionAt(Point p) => ClientRectangle.Contains(p)
            && (GetItemAt(p) is ToolStripItem and not ToolStripSeparator || (OverflowButton.Visible && OverflowButton.Bounds.Contains(p)));
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NcHitTest && !ActionAt(PointToClient(ScreenPoint(m.LParam))))
            { m.Result = (IntPtr)(-1); return; }
            base.WndProc(ref m);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (integratedFrame && FormBorderStyle == FormBorderStyle.Sizable)
        {
            if (m.Msg == NcCalcSize && m.LParam != IntPtr.Zero)
            {
                // RECT is first for both forms of WM_NCCALCSIZE. Keep Windows'
                // native side and bottom borders, including maximized overscan.
                int top = Marshal.ReadInt32(m.LParam, 4);
                int bottom = Marshal.ReadInt32(m.LParam, 12);
                base.WndProc(ref m);
                int inset = IsZoomed(m.HWnd) ? Math.Max(0, bottom - Marshal.ReadInt32(m.LParam, 12)) : 0;
                Marshal.WriteInt32(m.LParam, 4, top + inset);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == NcHitTest && appHeader.IsHandleCreated && sessionBar.IsHandleCreated && appHeader.Visible)
            {
                var screen = ScreenPoint(m.LParam);
                var p = PointToClient(screen);
                if (appHeader.Bounds.Contains(p))
                {
                    int edge = appHeader.Padding.Top;
                    if (p.Y < edge)
                        m.Result = (IntPtr)(p.X < edge * 2 ? 13 : p.X >= ClientSize.Width - edge * 2 ? 14 : 12);
                    else if (p.X >= minimizeWindow.Left || sessionBar.ActionAt(sessionBar.PointToClient(screen)))
                        m.Result = (IntPtr)1; // HTCLIENT
                    else
                        m.Result = (IntPtr)(p.X < LogicalToDeviceUnits(48) ? 3 : 2); // HTSYSMENU / HTCAPTION
                    return;
                }
            }
        }
        base.WndProc(ref m);
    }

    private void BuildHeader()
    {
        appHeader.Controls.Add(sessionBar);
        appHeader.Font = new Font("Segoe UI Semibold", 11f);
        sessionBar.Font = Font;
        appHeader.Paint += (_, e) =>
        {
            int iconSize = LogicalToDeviceUnits(32);
            if (Icon != null) e.Graphics.DrawIcon(Icon, new Rectangle(LogicalToDeviceUnits(12),
                (appHeader.Height - iconSize) / 2, iconSize, iconSize));
            int start = LogicalToDeviceUnits(54);
            if (appHeader.Padding.Left > start)
            {
                TextRenderer.DrawText(e.Graphics, "Full Length Player", appHeader.Font,
                    new Rectangle(start, 0, appHeader.Padding.Left - start, appHeader.Height), PlayerTheme.Ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                using var divider = new Pen(PlayerTheme.Raised);
                int x = appHeader.Padding.Left - LogicalToDeviceUnits(8);
                e.Graphics.DrawLine(divider, x, appHeader.Height / 4, x, appHeader.Height * 3 / 4);
            }
        };
        if (integratedFrame)
        {
            void Add(Button button, string name, string glyph, Func<int> command)
            {
                button.Text = glyph;
                button.Font = new Font("Segoe MDL2 Assets", 10f);
                button.Dock = DockStyle.Right;
                button.AccessibleName = name;
                button.TabStop = false;
                button.Click += (_, _) =>
                {
                    ActiveControl = null;
                    FrameMessage(Handle, SysCommand, (IntPtr)command(), IntPtr.Zero);
                };
                appHeader.Controls.Add(button);
            }
            Add(minimizeWindow, "Minimize", "\uE921", () => MinimizeCommand);
            Add(maximizeWindow, "Maximize", "\uE922", () => WindowState == FormWindowState.Maximized ? RestoreCommand : MaximizeCommand);
            Add(closeWindow, "Close", "\uE8BB", () => CloseCommand);
        }
        Resize += (_, _) =>
        {
            // On pre-22000 Windows, WinForms 8 caches the normal client height
            // and adds a standard caption on restore. Supply the outer height
            // while Windows owns the size, so Form defers it as window pixels.
            if (integratedFrame && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
                && FormBorderStyle == FormBorderStyle.Sizable && WindowState != FormWindowState.Normal
                && RestoreBounds.Height > 0)
                base.SetBoundsCore(Left, Top, Width, RestoreBounds.Height, BoundsSpecified.Height);
            LayoutHeader();
        };
        DpiChanged += (_, _) => LayoutHeader();
        LayoutHeader();
    }

    private void LayoutHeader()
    {
        bool maximized = WindowState == FormWindowState.Maximized;
        int brand = appHeader.Width < LogicalToDeviceUnits(810) ? 52 : 226;
        appHeader.Padding = new Padding(LogicalToDeviceUnits(brand),
            integratedFrame && !maximized ? LogicalToDeviceUnits(5) : 0, 0, 0);
        if (!integratedFrame) return;
        int width = LogicalToDeviceUnits(appHeader.Width < LogicalToDeviceUnits(640) ? 36 : 48);
        minimizeWindow.Width = maximizeWindow.Width = closeWindow.Width = width;
        maximizeWindow.Text = maximized ? "\uE923" : "\uE922";
        maximizeWindow.AccessibleName = maximized ? "Restore" : "Maximize";
        appHeader.Invalidate();
    }
}
