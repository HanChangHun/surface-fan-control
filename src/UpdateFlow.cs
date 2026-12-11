using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// UI only. The signed update client downloads and verifies the payload; the
// handoff restores fan control before the installer can replace the app.
internal sealed partial class ControlForm {
    readonly Panel updatePanel = new Panel();
    readonly Label updateLabel = new Label();
    readonly UiButton updateInstall = new UiButton();
    readonly UiButton updateDismiss = new UiButton { Glyph = UiGlyph.Close };
    readonly ToolTip updateHints = new ToolTip();
    readonly System.Windows.Forms.Timer updateCheckTimer = new System.Windows.Forms.Timer();
    readonly CancellationTokenSource updateLifetime = new CancellationTokenSource();
    AvailableUpdate availableUpdate;
    bool updateChecking, updateUiDisposed, updateDownloading;
    string dismissedUpdateVersion = "", updateFailure = "";

    void BuildUpdateUi() {
        updatePanel.SetBounds(160,358,440,38);
        updatePanel.BackColor=UiPalette.Window;
        updatePanel.Visible=false;
        updateLabel.SetBounds(0,2,220,34);
        updateLabel.Font=new Font("Segoe UI",9.5f);
        updateLabel.ForeColor=UiPalette.Muted;
        updateLabel.BackColor=UiPalette.Window;
        updateLabel.TextAlign=ContentAlignment.MiddleLeft;
        updateLabel.AutoEllipsis=true;
        updateInstall.SetBounds(228,2,176,34);
        updateInstall.Text="업데이트 및 재시작";
        updateInstall.AccessibleName="업데이트 및 재시작";
        updateInstall.BackColor=UiPalette.Window;
        updateInstall.Filled=true;
        updateInstall.Tint=UiPalette.Accent;
        updateDismiss.SetBounds(408,3,32,32);
        updateDismiss.BackColor=UiPalette.Window;
        updateDismiss.Tint=UiPalette.Muted;
        updateDismiss.AccessibleName="업데이트 알림 닫기";
        updateHints.SetToolTip(updateDismiss,"나중에");
        updatePanel.Controls.AddRange(new Control[]{updateLabel,updateInstall,updateDismiss});
        Controls.Add(updatePanel);
        updateInstall.Click+=async delegate{await InstallAvailableUpdate();};
        updateDismiss.Click+=delegate{
            if(updating)return;
            dismissedUpdateVersion=availableUpdate==null?"":availableUpdate.Version.ToString(3);
            ShowUpdatePanel(false);
        };
        updateLabel.Click+=delegate{
            if(updateFailure.Length!=0)MessageBox.Show(this,updateFailure,"업데이트 실패",MessageBoxButtons.OK,MessageBoxIcon.Error);
        };
        updateCheckTimer.Interval=5000;
        updateCheckTimer.Tick+=async delegate{
            updateCheckTimer.Stop();
            try{await CheckUpdates(false);}
            finally{
                if(UpdateUiAlive){updateCheckTimer.Interval=24*60*60*1000;updateCheckTimer.Start();}
            }
        };
        FormClosed+=delegate{
            updateUiDisposed=true;
            updateCheckTimer.Stop();updateCheckTimer.Dispose();
            updateLifetime.Cancel();updateLifetime.Dispose();
            updateHints.Dispose();
        };
    }

    bool UpdateUiAlive {get{return !updateUiDisposed&&!IsDisposed&&!Disposing&&!closing;}}

    void StartUpdateChecks() {
        if(!previewMode&&UpdateUiAlive)updateCheckTimer.Start();
    }

    internal void PreviewUpdateUi(){if(previewMode)UpdateBanner("v0.12.0 업데이트",false);}

    void ShowUpdatePanel(bool visible) {
        if(!UpdateUiAlive)return;
        updatePanel.Visible=visible;
        status.Visible=!visible;
        if(visible)updatePanel.BringToFront();
    }

    void UpdateBanner(string text,bool failed) {
        if(!UpdateUiAlive)return;
        updateLabel.Text=text;
        updateLabel.ForeColor=failed?UiPalette.Attention:UiPalette.Muted;
        updateLabel.Cursor=failed?Cursors.Hand:Cursors.Default;
        updateHints.SetToolTip(updateLabel,failed?updateFailure:"");
        ShowUpdatePanel(true);
    }

    async Task CheckUpdates(bool manual=true) {
        if(previewMode||!UpdateUiAlive||updating||updateChecking)return;
        updateChecking=true;updates.Enabled=false;trayUpdate.Enabled=false;
        if(manual){ShowUpdatePanel(false);status.Text="업데이트 확인 중…";}
        try{
            AvailableUpdate result=await AppUpdate.CheckAsync(updateLifetime.Token);
            if(!UpdateUiAlive)return;
            Version assemblyVersion=typeof(ControlForm).Assembly.GetName().Version;
            Version current=new Version(assemblyVersion.Major,assemblyVersion.Minor,Math.Max(0,assemblyVersion.Build));
            if(result!=null&&result.Version>current){
                availableUpdate=result;
                updateFailure="";
                updateInstall.Text="업데이트 및 재시작";updateInstall.Enabled=true;updateDismiss.Enabled=true;
                if(manual||dismissedUpdateVersion!=result.Version.ToString(3))UpdateBanner("v"+result.Version.ToString(3)+" 업데이트",false);
                if(manual)status.Text="";
            }else{
                availableUpdate=null;
                ShowUpdatePanel(false);
                if(manual)status.Text="최신 버전입니다.";
            }
        }catch(OperationCanceledException){
            // Closing the app cancels a background check without a dialog.
        }catch(Exception e){
            FanController.Log("업데이트 확인 실패: "+e.Message);
            if(UpdateUiAlive&&manual){status.Text="업데이트 확인 실패: "+e.Message;}
        }finally{
            updateChecking=false;
            if(UpdateUiAlive){updates.Enabled=true;trayUpdate.Enabled=true;}
        }
    }

    async Task InstallAvailableUpdate() {
        if(previewMode||!UpdateUiAlive||updating||availableUpdate==null)return;
        AvailableUpdate selected=availableUpdate;
        updating=true;updateDownloading=true;updateFailure="";
        updateInstall.Enabled=false;updateDismiss.Enabled=false;updates.Enabled=false;trayUpdate.Enabled=false;
        updateInstall.Text="설치 준비 중…";
        UpdateBanner("다운로드 0%",false);
        bool handedOff=false;
        try{
            var progress=new Progress<int>(delegate(int percent){
                if(UpdateUiAlive&&updateDownloading)UpdateBanner("다운로드 "+Math.Max(0,Math.Min(100,percent))+"%",false);
            });
            string staged=await AppUpdate.DownloadAsync(selected,progress,updateLifetime.Token);
            updateDownloading=false;
            if(!UpdateUiAlive)return;
            updateInstall.Text="재시작 준비 중…";
            UpdateBanner("설치 준비 완료",false);
            handedOff=await BeginUpdateInstallAsync(staged,selected.Version);
            if(!handedOff&&UpdateUiAlive)throw new InvalidOperationException("설치를 시작하지 못했습니다. 다시 시도해 주세요.");
        }catch(OperationCanceledException){
            if(UpdateUiAlive){updateFailure="업데이트가 취소됐습니다.";UpdateBanner("업데이트 취소됨",false);}
        }catch(Exception e){
            FanController.Log("업데이트 설치 실패: "+e.Message);
            if(UpdateUiAlive){updateFailure=e.Message;UpdateBanner("업데이트 실패",true);}
        }finally{
            updateDownloading=false;
            if(!handedOff){
                updating=false;
                if(UpdateUiAlive){
                    updateInstall.Text="다시 시도";updateInstall.Enabled=true;updateDismiss.Enabled=true;
                    updates.Enabled=true;trayUpdate.Enabled=true;
                }
            }
        }
    }
}
