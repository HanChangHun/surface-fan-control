using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class UiPalette {
    internal static readonly Color Window = Color.FromArgb(16, 20, 25);
    internal static readonly Color Card = Color.FromArgb(25, 31, 38);
    internal static readonly Color Border = Color.FromArgb(42, 51, 61);
    internal static readonly Color Text = Color.FromArgb(237, 242, 247);
    internal static readonly Color Muted = Color.FromArgb(140, 153, 167);
    internal static readonly Color Accent = Color.FromArgb(99, 214, 180);
    internal static readonly Color Hover = Color.FromArgb(35, 44, 53);
    internal static readonly Color AccentSurface = Color.FromArgb(31, 57, 52);
    internal static readonly Color Inactive = Color.FromArgb(70, 81, 93);

    internal static GraphicsPath Rounded(RectangleF bounds, float radius) {
        float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (diameter <= 0) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure(); return path;
    }

    internal static void FillRounded(Graphics graphics, Color color, RectangleF bounds, float radius) {
        using (var path = Rounded(bounds, radius))
        using (var brush = new SolidBrush(color)) graphics.FillPath(brush, path);
    }

    internal static void Outline(Graphics graphics, Color color, RectangleF bounds, float radius) {
        using (var path = Rounded(bounds, radius))
        using (var pen = new Pen(color, 1)) graphics.DrawPath(pen, path);
    }
}

internal enum UiGlyph { None, Stop, Settings, Restore, Close }

internal sealed class UiButton : Button {
    bool hovered, pressed;
    Color tint = Color.Empty;
    bool filled;
    UiGlyph glyph;
    internal Color Tint { get { return tint; } set { tint = value; Invalidate(); } }
    internal bool Filled { get { return filled; } set { filled = value; Invalidate(); } }
    internal UiGlyph Glyph { get { return glyph; } set { glyph = value; Invalidate(); } }

    internal UiButton() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
        BackColor = UiPalette.Card; ForeColor = UiPalette.Text;
        Font = new Font("Segoe UI", 9.5f); Cursor = Cursors.Hand; Size = new Size(36, 36);
    }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float s = g.DpiX / 96f;
        Color foreground = !Enabled ? UiPalette.Inactive : tint.IsEmpty ? ForeColor : tint;
        Color background = filled ? UiPalette.AccentSurface : pressed ? UiPalette.Window : hovered ? UiPalette.Hover : BackColor;
        UiPalette.FillRounded(g, background, new RectangleF(0, 0, Width, Height), 8 * s);
        if (Focused && ShowFocusCues) UiPalette.Outline(g, UiPalette.Accent, new RectangleF(.5f, .5f, Width - 1, Height - 1), 8 * s);
        if (glyph == UiGlyph.None) {
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, foreground, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            return;
        }
        float x = Width / 2f, y = Height / 2f;
        using (var pen = new Pen(foreground, 1.5f * s)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            if (glyph == UiGlyph.Stop) UiPalette.FillRounded(g, foreground, new RectangleF(x - 4 * s, y - 4 * s, 8 * s, 8 * s), 1.5f * s);
            else if (glyph == UiGlyph.Close) { g.DrawLine(pen, x - 4 * s, y - 4 * s, x + 4 * s, y + 4 * s); g.DrawLine(pen, x + 4 * s, y - 4 * s, x - 4 * s, y + 4 * s); }
            else if (glyph == UiGlyph.Settings) {
                for (int row = -1; row <= 1; row++) {
                    float lineY = y + row * 5 * s;
                    g.DrawLine(pen, x - 7 * s, lineY, x + 7 * s, lineY);
                    float dotX = x + (row == 0 ? 3 : -3) * s;
                    using (var brush = new SolidBrush(background)) g.FillEllipse(brush, dotX - 2 * s, lineY - 2 * s, 4 * s, 4 * s);
                    g.DrawEllipse(pen, dotX - 2 * s, lineY - 2 * s, 4 * s, 4 * s);
                }
            } else if (glyph == UiGlyph.Restore) {
                g.DrawArc(pen, x - 6 * s, y - 6 * s, 12 * s, 12 * s, 215, 285);
                g.DrawLine(pen, x - 6 * s, y - 6 * s, x - 6 * s, y - 1 * s);
                g.DrawLine(pen, x - 6 * s, y - 1 * s, x - 1 * s, y - 1 * s);
            }
        }
    }
}

internal sealed class FanModeSwitch : CheckBox {
    bool? mouseSelection;
    internal FanModeSwitch() {
        AutoCheck = false; Checked = true; Text = "자동 / 수동";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiPalette.Card; ForeColor = UiPalette.Text; Font = new Font("Segoe UI", 9.5f);
        Cursor = Cursors.Hand; TabStop = true; Size = new Size(238, 36);
    }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) mouseSelection = e.X < Width / 2; base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); mouseSelection = null; }
    protected override void OnClick(EventArgs e) { Checked = mouseSelection.HasValue ? mouseSelection.Value : !Checked; mouseSelection = null; base.OnClick(e); }
    protected override bool IsInputKey(Keys keyData) { return (keyData & Keys.KeyCode) == Keys.Left || (keyData & Keys.KeyCode) == Keys.Right || base.IsInputKey(keyData); }
    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) { Checked = e.KeyCode == Keys.Left; e.Handled = true; e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float s = g.DpiX / 96f;
        UiPalette.FillRounded(g, UiPalette.Window, new RectangleF(0, 0, Width, Height), 9 * s);
        float inset = 3 * s, half = Width / 2f;
        UiPalette.FillRounded(g, Enabled ? UiPalette.AccentSurface : UiPalette.Card, new RectangleF(Checked ? inset : half, inset, half - inset, Height - 2 * inset), 6 * s);
        Color selected = Enabled ? UiPalette.Accent : UiPalette.Muted;
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, "자동", Font, new Rectangle(0, 0, Width / 2, Height), Checked ? selected : UiPalette.Muted, flags);
        TextRenderer.DrawText(g, "수동", Font, new Rectangle(Width / 2, 0, Width - Width / 2, Height), !Checked ? selected : UiPalette.Muted, flags);
        if (Focused && ShowFocusCues) UiPalette.Outline(g, UiPalette.Accent, new RectangleF(.5f, .5f, Width - 1, Height - 1), 9 * s);
    }
}

internal sealed class FanSlider : Control {
    int minimum, maximum = 100, value = 18;
    bool dragging, hovered;
    internal event EventHandler ValueChanged;
    internal int Minimum { get { return minimum; } set { minimum = value; if (maximum < minimum) maximum = minimum; Value = this.value; Invalidate(); } }
    internal int Maximum { get { return maximum; } set { maximum = Math.Max(value, minimum); Value = this.value; Invalidate(); } }
    internal int TickFrequency { get; set; }
    internal int Value {
        get { return value; }
        set {
            int next = Math.Max(minimum, Math.Min(maximum, value));
            if (this.value == next) return;
            this.value = next; AccessibleDescription = next + "%"; Invalidate();
            var handler = ValueChanged; if (handler != null) handler(this, EventArgs.Empty);
        }
    }
    internal FanSlider() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = UiPalette.Card; TabStop = true; AccessibleRole = AccessibleRole.Slider; Cursor = Cursors.Hand;
        Size = new Size(238, 36); TickFrequency = 10;
    }
    void SetFromMouse(int x) {
        float s; using (var g = CreateGraphics()) s = g.DpiX / 96f;
        float inset = 7 * s, track = Math.Max(1, Width - 2 * inset);
        Value = minimum + (int)Math.Round((maximum - minimum) * Math.Max(0, Math.Min(1, (x - inset) / track)));
    }
    protected override bool IsInputKey(Keys keyData) { return (keyData & Keys.KeyCode) == Keys.Left || (keyData & Keys.KeyCode) == Keys.Right || (keyData & Keys.KeyCode) == Keys.Up || (keyData & Keys.KeyCode) == Keys.Down || base.IsInputKey(keyData); }
    protected override void OnMouseDown(MouseEventArgs e) { if (Enabled && e.Button == MouseButtons.Left) { Focus(); dragging = true; Capture = true; SetFromMouse(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromMouse(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (dragging) { SetFromMouse(e.X); dragging = false; Capture = false; } base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) dragging = false; base.OnMouseCaptureChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { dragging = false; Capture = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e) {
        bool handled = true;
        switch (e.KeyCode) {
            case Keys.Left: case Keys.Down: Value--; break;
            case Keys.Right: case Keys.Up: Value++; break;
            case Keys.PageDown: Value -= 10; break;
            case Keys.PageUp: Value += 10; break;
            case Keys.Home: Value = Minimum; break;
            case Keys.End: Value = Maximum; break;
            default: handled = false; break;
        }
        if (handled) { e.Handled = true; e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float s = g.DpiX / 96f;
        float left = 7 * s, right = Width - left, y = Height / 2f;
        float fraction = maximum == minimum ? 0 : (value - minimum) / (float)(maximum - minimum), x = left + (right - left) * fraction;
        using (var track = new Pen(Enabled ? UiPalette.Inactive : UiPalette.Border, 3 * s)) { track.StartCap = track.EndCap = LineCap.Round; g.DrawLine(track, left, y, right, y); }
        if (!Enabled) return;
        using (var active = new Pen(UiPalette.Accent, 3 * s)) { active.StartCap = active.EndCap = LineCap.Round; if (x > left) g.DrawLine(active, left, y, x, y); }
        if (Focused || hovered || dragging) using (var halo = new SolidBrush(UiPalette.AccentSurface)) g.FillEllipse(halo, x - 10 * s, y - 10 * s, 20 * s, 20 * s);
        using (var thumb = new SolidBrush(UiPalette.Text)) g.FillEllipse(thumb, x - 5 * s, y - 5 * s, 10 * s, 10 * s);
        if (Focused && ShowFocusCues) using (var pen = new Pen(UiPalette.Accent, 1)) g.DrawEllipse(pen, x - 7 * s, y - 7 * s, 14 * s, 14 * s);
    }
}

internal sealed class FanPanel : Panel {
    internal readonly CheckBox AutoBox = new FanModeSwitch();
    internal readonly FanSlider Slider = new FanSlider();
    internal readonly Button StopButton = new UiButton { Glyph = UiGlyph.Stop, Tint = UiPalette.Muted };
    readonly ToolTip hints = new ToolTip();
    readonly Font titleFont = new Font("Segoe UI", 10, FontStyle.Bold);
    readonly Font numberFont = new Font("Segoe UI Semibold", 32, FontStyle.Regular);
    readonly Font unitFont = new Font("Segoe UI", 9, FontStyle.Regular);
    readonly Font requestFont = new Font("Segoe UI Semibold", 11, FontStyle.Regular);
    readonly int fan;
    int rpm = -1;

    internal FanPanel(int fan) {
        this.fan = fan; Size = new Size(278, 256); BackColor = UiPalette.Window;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoBox.AccessibleName = "팬 " + fan + " 자동 제어";
        Slider.AccessibleName = "팬 " + fan + " 수동 속도";
        StopButton.AccessibleName = "팬 " + fan + " 정지 요청";
        hints.SetToolTip(StopButton, "정지 요청 · 두 팬에 잠깐 영향을 줄 수 있습니다.");
        Controls.AddRange(new Control[] { AutoBox, Slider, StopButton });
        AutoBox.CheckedChanged += delegate { Preview(); };
        Slider.ValueChanged += delegate { Preview(); };
        Preview();
    }
    protected override void OnLayout(LayoutEventArgs e) {
        base.OnLayout(e); if (AutoBox == null) return;
        // The containing DPI-aware form scales the fixed card height; width may vary independently.
        float s = Height / 256f; int inset = (int)Math.Round(20 * s);
        AutoBox.SetBounds(inset, (int)Math.Round(133 * s), Width - 2 * inset, (int)Math.Round(36 * s));
        Slider.SetBounds(inset - (int)Math.Round(7 * s), (int)Math.Round(181 * s), Width - 2 * inset + (int)Math.Round(14 * s), (int)Math.Round(32 * s));
        StopButton.SetBounds(Width - inset - (int)Math.Round(32 * s), (int)Math.Round(216 * s), (int)Math.Round(32 * s), (int)Math.Round(32 * s));
    }
    internal void Preview() {
        Slider.Enabled = !AutoBox.Checked;
        hints.SetToolTip(Slider, AutoBox.Checked ? "자동 제어" : Slider.Value == 0 ? "정지 요청" : "최소 " + (Slider.Value * 110).ToString("N0") + " RPM 요청");
        Invalidate();
    }
    internal void Actual(int value) { if (rpm == value) return; rpm = value; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Height / 256f;
        UiPalette.FillRounded(g, UiPalette.Card, new RectangleF(0, 0, Width, Height), 14 * s);
        UiPalette.Outline(g, UiPalette.Border, new RectangleF(.5f, .5f, Width - 1, Height - 1), 14 * s);
        var normal = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, "팬 " + fan, titleFont, new Point((int)(20 * s), (int)(18 * s)), UiPalette.Muted, normal);
        string value = rpm < 0 ? "—" : rpm.ToString("N0");
        var numberSize = TextRenderer.MeasureText(g, value, numberFont, new Size(Int32.MaxValue, Int32.MaxValue), normal);
        TextRenderer.DrawText(g, value, numberFont, new Point((int)(17 * s), (int)(52 * s)), Enabled ? UiPalette.Text : UiPalette.Muted, normal);
        TextRenderer.DrawText(g, "RPM", unitFont, new Point((int)(21 * s) + numberSize.Width, (int)(87 * s)), UiPalette.Muted, normal);
        TextRenderer.DrawText(g, AutoBox.Checked ? "—" : Slider.Value + "%", requestFont, new Point((int)(20 * s), (int)(223 * s)), AutoBox.Checked ? UiPalette.Inactive : UiPalette.Accent, normal);
    }
    protected override void Dispose(bool disposing) {
        if (disposing) { hints.Dispose(); titleFont.Dispose(); numberFont.Dispose(); unitFont.Dispose(); requestFont.Dispose(); }
        base.Dispose(disposing);
    }
}
