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
    internal static readonly Color Attention = Color.FromArgb(225, 176, 103);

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
        g.Clear(BackColor);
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
        AutoCheck = false; Checked = true; Text = "자동 / 최대 RPM";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiPalette.Card; ForeColor = UiPalette.Text; Font = new Font("Segoe UI", 8.5f);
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
        g.Clear(UiPalette.Card);
        UiPalette.FillRounded(g, UiPalette.Window, new RectangleF(0, 0, Width, Height), 9 * s);
        float inset = 3 * s, half = Width / 2f;
        UiPalette.FillRounded(g, Enabled ? UiPalette.AccentSurface : UiPalette.Card, new RectangleF(Checked ? inset : half, inset, half - inset, Height - 2 * inset), 6 * s);
        Color selected = Enabled ? UiPalette.Accent : UiPalette.Muted;
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, "자동", Font, new Rectangle(0, 0, Width / 2, Height), Checked ? selected : UiPalette.Muted, flags);
        TextRenderer.DrawText(g, "최대 RPM", Font, new Rectangle(Width / 2, 0, Width - Width / 2, Height), !Checked ? selected : UiPalette.Muted, flags);
        if (Focused && ShowFocusCues) UiPalette.Outline(g, UiPalette.Accent, new RectangleF(.5f, .5f, Width - 1, Height - 1), 9 * s);
    }
}

internal sealed class FanSlider : Control {
    int minimum, maximum = 7500, value = 4000;
    bool dragging, hovered;
    internal event EventHandler ValueChanged;
    internal event EventHandler DragCompleted;
    internal bool IsDragging { get { return dragging; } }
    internal int Minimum { get { return minimum; } set { minimum = value; if (maximum < minimum) maximum = minimum; Value = this.value; Invalidate(); } }
    internal int Maximum { get { return maximum; } set { maximum = Math.Max(value, minimum); Value = this.value; Invalidate(); } }
    internal int TickFrequency { get; set; }
    internal int Value {
        get { return value; }
        set {
            int next = Math.Max(minimum, Math.Min(maximum, value));
            if (this.value == next) return;
            this.value = next; AccessibleDescription = next.ToString("N0") + " RPM"; Invalidate();
            var handler = ValueChanged; if (handler != null) handler(this, EventArgs.Empty);
        }
    }
    internal FanSlider() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = UiPalette.Card; TabStop = true; AccessibleRole = AccessibleRole.Slider; Cursor = Cursors.Hand;
        Size = new Size(238, 36); TickFrequency = 100;
    }
    void SetFromMouse(int x) {
        float s; using (var g = CreateGraphics()) s = g.DpiX / 96f;
        float inset = 7 * s, track = Math.Max(1, Width - 2 * inset);
        int step = Math.Max(1, TickFrequency);
        double raw = (maximum - minimum) * Math.Max(0, Math.Min(1, (x - inset) / track));
        Value = minimum + step * (int)Math.Round(raw / step, MidpointRounding.AwayFromZero);
    }
    protected override bool IsInputKey(Keys keyData) { return (keyData & Keys.KeyCode) == Keys.Left || (keyData & Keys.KeyCode) == Keys.Right || (keyData & Keys.KeyCode) == Keys.Up || (keyData & Keys.KeyCode) == Keys.Down || base.IsInputKey(keyData); }
    protected override void OnMouseDown(MouseEventArgs e) { if (Enabled && e.Button == MouseButtons.Left) { Focus(); dragging = true; Capture = true; SetFromMouse(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromMouse(e.X); base.OnMouseMove(e); }
    void FinishDrag() {
        if (!dragging) return;
        dragging = false; Capture = false; Invalidate();
        var handler = DragCompleted; if (handler != null) handler(this, EventArgs.Empty);
    }
    protected override void OnMouseUp(MouseEventArgs e) { if (dragging && e.Button == MouseButtons.Left) { SetFromMouse(e.X); FinishDrag(); } base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) FinishDrag(); base.OnMouseCaptureChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { dragging = false; Capture = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e) {
        bool handled = true;
        switch (e.KeyCode) {
            case Keys.Left: case Keys.Down: Value -= Math.Max(1, TickFrequency); break;
            case Keys.Right: case Keys.Up: Value += Math.Max(1, TickFrequency); break;
            case Keys.PageDown: Value -= Math.Max(1, TickFrequency) * 5; break;
            case Keys.PageUp: Value += Math.Max(1, TickFrequency) * 5; break;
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

internal sealed class FanRpmInput : NumericUpDown {
    internal bool HasPendingEdit { get { return ContainsFocus && UserEdit; } }
    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.KeyCode == Keys.Enter) {
            ValidateEditText();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }
    internal static string SelfTest() {
        using (var panel = new FanPanel(2)) {
            panel.AutoBox.Checked = false;
            FanRpmInput input = null;
            foreach (Control child in panel.Controls) if (child is FanRpmInput) input = (FanRpmInput)child;
            if (input == null) throw new Exception("Numeric RPM input was not found");
            TextBox edit = null;
            foreach (Control child in input.Controls) if (child is TextBox) edit = (TextBox)child;
            if (edit == null) throw new Exception("Numeric RPM editor was not found");
            int changes = 0, requested = panel.Slider.Value;
            panel.Slider.ValueChanged += delegate { changes++; requested = panel.Slider.Value; };
            // Change the embedded editor, as typing does. Reading Value here
            // would itself validate pending text and would invalidate this test.
            foreach (string partial in new[] { "", "5", "50", "500" }) {
                edit.Text = partial;
                if (changes != 0 || requested != 1000) throw new Exception("Partial RPM text applied before commit");
            }
            input.OnKeyDown(new KeyEventArgs(Keys.Enter));
            if (changes != 1 || requested != 500) throw new Exception("Enter did not commit exactly one 500 RPM request");
            foreach (string partial in new[] { "", "1", "10", "100", "1000" }) {
                edit.Text = partial;
                if (changes != 1 || requested != 500) throw new Exception("Second RPM edit applied partial digits");
            }
            input.OnKeyDown(new KeyEventArgs(Keys.Enter));
            if (changes != 2 || requested != 1000) throw new Exception("Enter did not commit exactly one 1000 RPM request");
        }
        return "PASS: partial numeric RPM edits do not change the slider; Enter commits exactly one 500/1000 RPM request. No device calls.";
    }
}

internal sealed class FanPanel : Panel {
    internal readonly CheckBox AutoBox = new FanModeSwitch();
    internal readonly FanSlider Slider = new FanSlider();
    readonly FanRpmInput rpmInput = new FanRpmInput();
    readonly ToolTip hints = new ToolTip();
    readonly Font titleFont = new Font("Segoe UI", 10, FontStyle.Bold);
    readonly Font numberFont = new Font("Segoe UI Semibold", 30, FontStyle.Regular);
    readonly Font unitFont = new Font("Segoe UI", 9, FontStyle.Regular);
    readonly Font requestFont = new Font("Segoe UI", 9, FontStyle.Regular);
    readonly Font inputFont = new Font("Segoe UI Semibold", 10, FontStyle.Regular);
    readonly int fan;
    int rpm = -1;
    string observation = "";
    bool attention, syncingInput;

    internal FanPanel(int fan) {
        this.fan = fan; Size = new Size(576, 144); BackColor = UiPalette.Window;
        Slider.Maximum = FanCeiling.HighestRequest;
        Slider.Minimum = fan == 2 ? 0 : FanCeiling.LowestRequest;
        Slider.Value = fan == 2 ? 1000 : 4000;
        rpmInput.Maximum = Slider.Maximum;
        rpmInput.Minimum = Slider.Minimum;
        rpmInput.Value = Slider.Value;
        rpmInput.Increment = 100;
        rpmInput.DecimalPlaces = 0;
        rpmInput.ThousandsSeparator = true;
        rpmInput.TextAlign = HorizontalAlignment.Right;
        rpmInput.BorderStyle = BorderStyle.FixedSingle;
        rpmInput.BackColor = UiPalette.Window;
        rpmInput.ForeColor = UiPalette.Accent;
        rpmInput.Font = inputFont;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoBox.AccessibleName = "팬 " + fan + " 자동 또는 최대 RPM";
        Slider.AccessibleName = "팬 " + fan + " 최대 RPM 요청";
        rpmInput.AccessibleName = "팬 " + fan + " 최대 RPM 입력";
        hints.SetToolTip(AutoBox, "자동: 펌웨어 자동 제어\n최대 RPM: 상한 요청 · 더 낮게 돌 수 있으며, 펌웨어 판단으로 초과할 수 있습니다.");
        hints.SetToolTip(this, "RPM은 펌웨어가 보고한 저장값입니다.\n갱신이 멈출 수 있어 0 RPM만으로 실제 정지를 확인할 수 없습니다.");
        Controls.AddRange(new Control[] { AutoBox, Slider, rpmInput });
        AutoBox.CheckedChanged += delegate { Preview(); };
        Slider.ValueChanged += delegate { Preview(); };
        rpmInput.ValueChanged += delegate {
            if (!syncingInput) Slider.Value = Decimal.ToInt32(rpmInput.Value);
        };
        Preview();
    }
    protected override void OnLayout(LayoutEventArgs e) {
        base.OnLayout(e); if (AutoBox == null) return;
        // The containing DPI-aware form scales the fixed card height; width may vary independently.
        float s = Height / 144f; int inset = (int)Math.Round(20 * s);
        AutoBox.SetBounds(Width - inset - (int)Math.Round(120 * s), (int)Math.Round(18 * s), (int)Math.Round(120 * s), (int)Math.Round(30 * s));
        int inputLeft = Width - inset - (int)Math.Round(94 * s);
        int sliderLeft = (int)Math.Round(225 * s);
        Slider.SetBounds(sliderLeft, (int)Math.Round(66 * s), Math.Max(30, inputLeft - sliderLeft - (int)Math.Round(12 * s)), (int)Math.Round(28 * s));
        rpmInput.SetBounds(inputLeft, (int)Math.Round(67 * s), (int)Math.Round(94 * s), (int)Math.Round(28 * s));
    }
    internal void Preview() {
        Slider.Enabled = !AutoBox.Checked;
        Slider.Visible = !AutoBox.Checked;
        rpmInput.Enabled = !AutoBox.Checked;
        rpmInput.Visible = !AutoBox.Checked;
        // A completed background request may refresh the card while the user
        // is typing the next limit. Do not parse or replace those partial digits.
        if (!rpmInput.HasPendingEdit) {
            syncingInput = true;
            try { if (rpmInput.Value != Slider.Value) rpmInput.Value = Slider.Value; }
            finally { syncingInput = false; }
        }
        string hint = FanCeiling.RequiresStop(Slider.Value)
            ? "이 기기에서 3,300 RPM 미만의 회전 상한을 지정하는 경로는 확인되지 않았습니다.\n선택한 낮은 상한은 팬 2 정지 요청으로 처리합니다. 실제 저속 회전을 보장하지 않습니다."
            : "최대 " + Slider.Value.ToString("N0") + " RPM 요청\n더 낮게 돌 수 있고, 펌웨어 판단에 따라 요청을 넘을 수 있습니다.";
        hints.SetToolTip(Slider, hint);
        hints.SetToolTip(rpmInput, hint);
        Invalidate();
    }
    internal void Actual(int value) { if (rpm == value) return; rpm = value; Invalidate(); }
    internal void Actual(int value, string observed, bool needsAttention) {
        observed = observed ?? "";
        if (rpm == value && observation == observed && attention == needsAttention) return;
        rpm = value; observation = observed; attention = needsAttention;
        AccessibleDescription = "팬 " + fan + " 펌웨어 응답: " + value + " RPM. " + observed;
        Invalidate();
    }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Height / 144f;
        UiPalette.FillRounded(g, UiPalette.Card, new RectangleF(0, 0, Width, Height), 12 * s);
        using (var brush = new SolidBrush(UiPalette.Card)) {
            if (fan == 1) g.FillRectangle(brush, 0, Height - 12 * s, Width, 12 * s);
            else g.FillRectangle(brush, 0, 0, Width, 12 * s);
        }
        if (fan != 1) using (var divider = new Pen(UiPalette.Border, 1)) g.DrawLine(divider, 20 * s, .5f, Width - 20 * s, .5f);
        var normal = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, "팬 " + fan, titleFont, new Point((int)(20 * s), (int)(20 * s)), UiPalette.Muted, normal);
        string value = rpm < 0 ? "—" : rpm.ToString("N0");
        var numberSize = TextRenderer.MeasureText(g, value, numberFont, new Size(Int32.MaxValue, Int32.MaxValue), normal);
        TextRenderer.DrawText(g, value, numberFont, new Point((int)(17 * s), (int)(46 * s)), Enabled ? UiPalette.Text : UiPalette.Muted, normal);
        TextRenderer.DrawText(g, "RPM", unitFont, new Point((int)(21 * s) + numberSize.Width, (int)(79 * s)), UiPalette.Muted, normal);
        if (!AutoBox.Checked) {
            string request = Slider.Value == 0 ? "정지 요청" : Slider.Value.ToString("N0") + " RPM 이하" + (FanCeiling.RequiresStop(Slider.Value) ? " · 정지 요청" : "");
            int left = (int)(232 * s), available = Width - left - (int)(20 * s);
            int observedWidth = observation.Length == 0 ? 0 : TextRenderer.MeasureText(g, observation, unitFont, new Size(Int32.MaxValue, Int32.MaxValue), normal).Width;
            int requestWidth = available - (observedWidth == 0 ? 0 : observedWidth + (int)(12 * s));
            TextRenderer.DrawText(g, request, requestFont, new Rectangle(left, (int)(106 * s), requestWidth, (int)(18 * s)), Enabled ? UiPalette.Muted : UiPalette.Inactive, normal | TextFormatFlags.EndEllipsis);
            if (observation.Length != 0) TextRenderer.DrawText(g, observation, unitFont, new Rectangle(left + available - observedWidth, (int)(106 * s), observedWidth, (int)(18 * s)), attention ? UiPalette.Attention : UiPalette.Muted, normal);
        }
    }
    protected override void Dispose(bool disposing) {
        if (disposing) { hints.Dispose(); titleFont.Dispose(); numberFont.Dispose(); unitFont.Dispose(); requestFont.Dispose(); inputFont.Dispose(); }
        base.Dispose(disposing);
    }
}
