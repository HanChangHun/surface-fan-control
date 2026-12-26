using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class CompactStatusText {
    const int PrefixLength = 24;
    internal readonly string Message, Brief;
    // A 25-character message still fits, but already offers the details dialog.
    internal bool HasDetails { get { return Message.Length > PrefixLength; } }

    internal CompactStatusText(string value) {
        Message = value ?? "";
        Brief = Summarize(Message);
    }

    static string Summarize(string message) {
        // Use the first matching rule, even when the message contains several phrases.
        if (message.Contains("연결됨")) return "연결됨";
        if (message.Contains("요청 전송됨")) return "요청 전송됨";
        if (message.Contains("요청 적용")) return "요청 중";
        if (message.Contains("정상 팬 상태")) return "종료 중";
        if (message.Contains("트레이 숨김")) return "연결됨";
        if (message.Contains("로그인 시 트레이")) return "자동 시작 켜짐";
        if (message.Contains("자동 시작을 해제")) return "자동 시작 꺼짐";
        if (message.Contains("정보를 저장")) return "진단 저장됨";
        if (message.Contains("최신입니다")) return "최신 버전";
        if (message.Contains("릴리스 확인")) return "업데이트 확인 중";
        if (message.Contains("실패") || message.Contains("오류") || message.Contains("지원하지")) return "확인 필요";
        return message.Length > PrefixLength + 1 ? message.Substring(0, PrefixLength) + "…" : message;
    }
}

internal sealed class CompactStatus : Label {
    readonly ToolTip detail = new ToolTip();
    CompactStatusText status = new CompactStatusText("");
    internal CompactStatus() {
        Font=new Font("Segoe UI",9.5f);
        AutoEllipsis = true; TextAlign = ContentAlignment.MiddleRight;
        ForeColor = UiPalette.Muted; BackColor = UiPalette.Window;
        Click += delegate { if (status.HasDetails) MessageBox.Show(FindForm(),status.Message,"Surface Fan",MessageBoxButtons.OK,MessageBoxIcon.Information); };
    }
    public override string Text {
        get { return base.Text; }
        set {
            status = new CompactStatusText(value);
            base.Text = status.Brief;
            AccessibleName = status.Message;
            detail.SetToolTip(this,status.Message);
            Cursor = status.HasDetails ? Cursors.Hand : Cursors.Default;
        }
    }
    protected override void Dispose(bool disposing){if(disposing)detail.Dispose();base.Dispose(disposing);}
}

internal sealed class DarkMenuColors : ProfessionalColorTable {
    public override Color ToolStripDropDownBackground {get{return UiPalette.Card;}}
    public override Color MenuBorder {get{return UiPalette.Border;}}
    public override Color MenuItemBorder {get{return UiPalette.Hover;}}
    public override Color MenuItemSelected {get{return UiPalette.Hover;}}
    public override Color MenuItemSelectedGradientBegin {get{return UiPalette.Hover;}}
    public override Color MenuItemSelectedGradientEnd {get{return UiPalette.Hover;}}
    public override Color ImageMarginGradientBegin {get{return UiPalette.Card;}}
    public override Color ImageMarginGradientMiddle {get{return UiPalette.Card;}}
    public override Color ImageMarginGradientEnd {get{return UiPalette.Card;}}
    public override Color SeparatorDark {get{return UiPalette.Border;}}
    public override Color SeparatorLight {get{return UiPalette.Card;}}
    public override Color CheckBackground {get{return UiPalette.AccentSurface;}}
    public override Color CheckSelectedBackground {get{return UiPalette.AccentSurface;}}
}

internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer {
    internal DarkMenuRenderer():base(new DarkMenuColors()){RoundedEdges=false;}
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=e.Item.Enabled?UiPalette.Text:UiPalette.Muted;base.OnRenderItemText(e);}
}

internal static class WindowChrome {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    internal static void Apply(IntPtr window){try{
        int dark=1;DwmSetWindowAttribute(window,20,ref dark,4);
        int caption=16|(20<<8)|(25<<16);DwmSetWindowAttribute(window,35,ref caption,4);
        int text=237|(242<<8)|(247<<16);DwmSetWindowAttribute(window,36,ref text,4);
    }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}}
}
