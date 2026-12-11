using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class CompactStatus : Label {
    readonly ToolTip detail = new ToolTip();
    string message = "";
    internal CompactStatus() {
        Font=new Font("Segoe UI",9.5f);
        AutoEllipsis = true; TextAlign = ContentAlignment.MiddleRight;
        ForeColor = UiPalette.Muted; BackColor = UiPalette.Window;
        Click += delegate { if(message.Length > 24) MessageBox.Show(FindForm(),message,"Surface Fan",MessageBoxButtons.OK,MessageBoxIcon.Information); };
    }
    public override string Text {
        get { return base.Text; }
        set {
            message=value??"";string brief=message;
            if(message.Contains("연결됨"))brief="연결됨";
            else if(message.Contains("요청 전송됨"))brief="요청 전송됨";
            else if(message.Contains("요청 적용"))brief="요청 중";
            else if(message.Contains("정상 팬 상태"))brief="종료 중";
            else if(message.Contains("트레이 숨김"))brief="연결됨";
            else if(message.Contains("로그인 시 트레이"))brief="자동 시작 켜짐";
            else if(message.Contains("자동 시작을 해제"))brief="자동 시작 꺼짐";
            else if(message.Contains("정보를 저장"))brief="진단 저장됨";
            else if(message.Contains("최신입니다"))brief="최신 버전";
            else if(message.Contains("릴리스 확인"))brief="업데이트 확인 중";
            else if(message.Contains("실패")||message.Contains("오류")||message.Contains("지원하지"))brief="확인 필요";
            if(brief.Length>25)brief=brief.Substring(0,24)+"…";
            base.Text=brief;AccessibleName=message;detail.SetToolTip(this,message);
            Cursor=message.Length>24?Cursors.Hand:Cursors.Default;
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
