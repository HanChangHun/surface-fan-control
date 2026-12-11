using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal sealed class Reading {
    internal int[] Rpm;internal bool[] Auto;internal int[] RequestedRpm;internal double Temperature;internal byte TemperatureSensor;internal string TemperatureDetails,TemperatureError;
}
internal sealed class FanController : IDisposable {
    internal static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    const string SessionMutex="Local\\SurfaceFanControl-Session";
    readonly object sync=new object();readonly SafeFileHandle device;
    readonly FanCeiling[] ceilings=new FanCeiling[2];
    readonly bool[] automatic={true,true};readonly int[] requestedRpm={4000,1000};
    EventWaitHandle ready,pulse,quit,recover;Process guard;
    bool heartbeatEnabled=true;
    ushort sensorMask;string lastTemperatureError;
    internal static int ToRpm(int value){return FanCeiling.RequestRpm(value);}
    internal static string RequestDescription(bool auto,int rpm){
        if(auto)return "자동";ToRpm(rpm);
        return rpm==0?"정지 요청":rpm+" RPM 이하"+(FanCeiling.RequiresStop(rpm)?" (정지 요청)":"");
    }
    internal static SafeFileHandle OpenVerified(){
        if(!DeviceGate.IsAdmin)throw new Exception("관리자 권한이 필요합니다.");string model="";
        using(var q=new ManagementObjectSearcher("SELECT Model FROM Win32_ComputerSystem"))using(var rows=q.Get())foreach(ManagementObject row in rows){model=Convert.ToString(row["Model"]);row.Dispose();}
        if(model!="Surface Laptop Studio 2"||!DeviceGate.VerifiedDriver(new StringBuilder())||!DeviceGate.VerifiedFirmware(new StringBuilder()))throw new Exception("검증한 Surface 기종·드라이버·펌웨어와 다릅니다. 팬 제어를 시작하지 않았습니다.");
        var paths=DeviceGate.Interfaces();if(paths.Count!=1)throw new Exception("Surface 제어기를 특정하지 못했습니다.");
        var h=DeviceGate.CreateFile(paths[0],0xC0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
        if(h.IsInvalid){h.Dispose();throw new Exception("Surface 제어기 연결 실패");}return h;
    }
    internal static void VerifyConfiguration(byte fan,byte[] b){
        if(fan<1||fan>2||b==null||b.Length!=38||BitConverter.ToUInt16(b,4)!=3000||BitConverter.ToUInt16(b,6)!=11000)
            throw new Exception("팬 구성 값이 검증한 값과 다릅니다.");
        float a=fan==1?5.0229f:4.4829f,beta=fan==1?-152.690002f:-132.070007f,c=fan==1?4381.5f:4221.8999f;
        if(BitConverter.ToSingle(b,34)!=a||BitConverter.ToSingle(b,26)!=beta||BitConverter.ToSingle(b,30)!=c)
            throw new Exception("팬 상한 계수가 검증한 값과 다릅니다.");
    }
    internal FanController(){device=OpenVerified();try{
        if(FanProtocol.ParseCount(FanProtocol.Query(device,3,0))!=2)throw new Exception("팬 개수가 다릅니다.");
        for(byte f=1;f<=2;f++){byte[] b=FanProtocol.Query(device,6,f);VerifyConfiguration(f,b);ceilings[f-1]=new FanCeiling(b);}
        try{sensorMask=FanProtocol.SensorMask(device);}catch(Exception e){lastTemperatureError=e.Message;Log("온도 조회 초기화 실패: "+e.Message);}
    }catch{device.Dispose();throw;}}
    internal static void Log(string value){try{File.AppendAllText(Path.Combine(Root,"SurfaceFan-actions-v06.txt"),DateTimeOffset.Now.ToString("o")+" "+value+Environment.NewLine,Encoding.UTF8);}catch{}}
    internal void StartGuard(){
        using(var current=Process.GetCurrentProcess()){
            string key=current.Id+"."+current.StartTime.ToUniversalTime().Ticks+"."+Guid.NewGuid().ToString("N"),prefix="Local\\SurfaceFanV2."+key;
            ready=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".ready");pulse=new EventWaitHandle(false,EventResetMode.AutoReset,prefix+".pulse");quit=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".quit");recover=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".recover");
            guard=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--watchdog "+key){UseShellExecute=false,CreateNoWindow=true});
        }
        if(!ready.WaitOne(15000)||guard.HasExited)throw new Exception("자동 복귀 감시가 준비되지 않았습니다.");pulse.Set();Log("감시 시작");
    }
    internal int GuardProcessId { get { return guard==null||guard.HasExited?0:guard.Id; } }
    internal bool Pulse(){if(!heartbeatEnabled||guard==null||guard.HasExited)return false;pulse.Set();return true;}
    void RecoveryNeeded(){heartbeatEnabled=false;try{if(recover!=null)recover.Set();}catch{} }
    int[] Speeds(){return new int[]{FanProtocol.ParseRpm(FanProtocol.Query(device,1,1)),FanProtocol.ParseRpm(FanProtocol.Query(device,1,2))};}
    internal void Apply(bool[] modes,int[] values,bool forceStop){lock(sync){
        if(forceStop)throw new NotSupportedException("두 팬 정지 전환은 상한 제어에서 지원하지 않습니다.");
        if(modes.Length!=2||values.Length!=2)throw new ArgumentException("Two fans required");
        // Validate every requested value before sending the first write.
        for(int i=0;i<2;i++){ToRpm(values[i]);if(!modes[i]){if(i==0&&FanCeiling.RequiresStop(values[i]))throw new NotSupportedException("팬 1은 3,300 RPM 이상의 상한만 지원합니다.");ceilings[i].AcousticForRpm(values[i]);}}
        if(!Pulse())throw new Exception("복귀 감시가 종료됐습니다. 앱을 다시 실행해 주세요.");
        try{
            FanCeilingWriter.Apply(modes,values,automatic,requestedRpm,delegate(byte fan,int value,bool auto){
                FanProtocol.SetMinimum(device,fan,0);
                float acoustic=auto?0:ceilings[fan-1].AcousticForRpm(value);
                FanProtocol.SetAcoustic(device,fan,acoustic);
                if(auto)FanProtocol.VerifyAcousticReleased(device,fan);
                else if(Math.Abs(FanProtocol.ReadAcoustic(device,fan)-acoustic)>0.02f)
                    throw new Exception("팬 상한 요청이 유지되지 않았습니다.");
            });
            Array.Copy(modes,automatic,2);Array.Copy(values,requestedRpm,2);
            Log("상한 요청 전송: 팬1="+RequestDescription(modes[0],values[0])+", 팬2="+RequestDescription(modes[1],values[1]));
        }catch{
            // A failed restrictive write may still complete after cancellation.
            // Stop this writer and let the watchdog repeat restoration even
            // when an immediate clear/readback appears to have succeeded.
            RecoveryNeeded();try{ReleaseUnlocked();}catch{}throw;
        }
    }}
    // Each release is independent: one failed command must not skip another fan.
    internal static bool RestoreTransport(SafeFileHandle h,out string failure,Action onFailure=null){
        return RestoreRequests(delegate(byte fan,float value){FanProtocol.SetAcoustic(h,fan,value);FanProtocol.VerifyAcousticReleased(h,fan);},(fan,rpm)=>FanProtocol.SetMinimum(h,fan,rpm),delegate{
            FanProtocol.SetState(h,1);if(FanProtocol.ReadState(h)!=1)throw new Exception("정상 팬 상태 응답이 다릅니다.");
        },out failure,onFailure);
    }
    internal static bool RestoreRequests(Action<byte,float> ceiling,Action<byte,int> minimum,Action normal,out string failure,Action onFailure=null){
        var errors=new StringBuilder();
        Action<string> failed=delegate(string message){errors.AppendLine(message);if(onFailure!=null)try{onFailure();}catch{}};
        for(byte f=1;f<=2;f++){
            try{ceiling(f,0);}catch(Exception e){failed("팬 "+f+" 상한 해제: "+e.Message);}
            try{minimum(f,0);}catch(Exception e){failed("팬 "+f+" 최소 요청 해제: "+e.Message);}
        }
        try{normal();}catch(Exception e){failed("정상 상태 복귀: "+e.Message);}
        failure=errors.ToString().Trim();return errors.Length==0;
    }
    internal static string BackendSelfTest(){
        foreach(float value in new float[]{0,25,30,32,40,45})if(!FanProtocol.IsReleasedAcousticProfile(value))throw new Exception("Released profile rejected");
        foreach(float value in new float[]{3,29.990513f,39.997833f,Single.NaN,Single.PositiveInfinity})if(FanProtocol.IsReleasedAcousticProfile(value))throw new Exception("Restrictive request mistaken for a released profile");
        for(int failing=-1;failing<5;failing++){
            int step=0,notified=0;var sequence=new StringBuilder();string failure;
            Action<string> record=delegate(string operation){sequence.Append(operation);if(step++==failing)throw new Exception("injected failure");};
            bool ok=RestoreRequests(delegate(byte fan,float value){if(value!=0)throw new Exception("Restrictive restore");record("C"+fan);},delegate(byte fan,int rpm){if(rpm!=0)throw new Exception("Nonzero restore floor");record("M"+fan);},()=>record("N"),out failure,()=>notified++);
            if(sequence.ToString()!="C1M1C2M2N"||ok!=(failing<0)||notified!=(failing<0?0:1)||(failing>=0&&!failure.Contains("injected failure")))
                throw new Exception("Independent restore failure handling failed");
        }
        return "PASS: exact released-profile readback classification; both ceilings/floors and normal state attempted despite a failure at each restore step. No device calls.";
    }
    void ReleaseUnlocked(){
        string failure;if(!RestoreTransport(device,out failure,RecoveryNeeded)){RecoveryNeeded();throw new Exception("자동 복귀를 확인하지 못했습니다. 감시 프로세스가 복원을 계속합니다. "+failure);}
        automatic[0]=automatic[1]=true;Log("두 팬 상한·최소 요청 해제, 정상 자동 제어 복귀 완료");
    }
    internal void Release(){lock(sync)ReleaseUnlocked();}
    internal Reading Read(){lock(sync){
        // Firmware and the OS may reset an override across power transitions.
        // Observe that change and release control; never fight it by rewriting.
        for(byte f=1;f<=2;f++)if(!automatic[f-1]){
            float expected=ceilings[f-1].AcousticForRpm(requestedRpm[f-1]);
            if(Math.Abs(FanProtocol.ReadAcoustic(device,f)-expected)>0.02f)
                throw new Exception("펌웨어가 팬 "+f+"의 상한 설정을 변경했습니다. 자동 제어로 복귀합니다.");
        }
        var result=new Reading{Rpm=Speeds(),Auto=(bool[])automatic.Clone(),RequestedRpm=(int[])requestedRpm.Clone(),Temperature=Double.NaN};
        // Temperature is observational only; firmware retains thermal authority.
        try{if(sensorMask==0)sensorMask=FanProtocol.SensorMask(device);var temp=FanProtocol.ReadTemperatures(device,sensorMask);result.Temperature=temp.Maximum;result.TemperatureSensor=temp.Sensor;result.TemperatureDetails=temp.Details;lastTemperatureError=null;}
        catch(Exception e){result.TemperatureError=e.Message;if(lastTemperatureError!=e.Message)Log("온도 조회 실패: "+e.Message);lastTemperatureError=e.Message;}
        return result;
    }}
    public void Dispose(){lock(sync){bool normal=false;try{ReleaseUnlocked();normal=true;}finally{
        if(normal&&quit!=null)quit.Set();else RecoveryNeeded();device.Dispose();if(guard!=null){if(normal)guard.WaitForExit(3000);guard.Dispose();}
        foreach(var e in new EventWaitHandle[]{ready,pulse,quit,recover})if(e!=null)e.Dispose();
    }}}
    static Process VerifiedParent(int pid,long started){
        var parent=Process.GetProcessById(pid);
        try{
            IntPtr retainedHandle=parent.Handle;
            if(parent.StartTime.ToUniversalTime().Ticks!=started||!String.Equals(Path.GetFullPath(parent.MainModule.FileName),Path.GetFullPath(Application.ExecutablePath),StringComparison.OrdinalIgnoreCase))
                throw new Exception("감시 대상 앱을 확인하지 못했습니다.");
            return parent;
        }catch{parent.Dispose();throw;}
    }
    internal static void Watchdog(string key){
        string[] parts=key.Split('.');Guid token;int pid;long started;
        if(parts.Length!=3||!Int32.TryParse(parts[0],out pid)||!Int64.TryParse(parts[1],out started)||!Guid.TryParseExact(parts[2],"N",out token))return;
        string prefix="Local\\SurfaceFanV2."+key;
        // Retaining this object before READY keeps Program's created=false gate
        // closed even after the parent exits, until all recovery writes finish.
        using(var retainedSession=Mutex.OpenExisting(SessionMutex))
        using(var parent=VerifiedParent(pid,started))using(var h=OpenVerified())
        using(var ready=EventWaitHandle.OpenExisting(prefix+".ready"))using(var pulse=EventWaitHandle.OpenExisting(prefix+".pulse"))using(var quit=EventWaitHandle.OpenExisting(prefix+".quit"))using(var recover=EventWaitHandle.OpenExisting(prefix+".recover")){
            var clock=Stopwatch.StartNew();long last=0;bool normal=false;string reason="";ready.Set();
            while(true){int signal=WaitHandle.WaitAny(new WaitHandle[]{pulse,quit,recover},250);long now=clock.ElapsedMilliseconds;
                if(signal==0)last=now;
                if(signal==1){normal=true;reason="정상 종료";break;}
                if(signal==2){reason="앱의 복원 실패";break;}
                if(parent.HasExited){reason="앱 종료 감지";break;}
                if(now-last>8000){reason="앱 응답 없음";break;}
            }
            var log=new StringBuilder(DateTimeOffset.Now.ToString("o")+" "+reason+Environment.NewLine);
            if(!normal&&!parent.HasExited){
                try{parent.Kill();if(!parent.WaitForExit(10000))throw new Exception("앱 종료 대기 시간 초과");}
                catch(Exception e){log.AppendLine("앱 종료 확인 실패: "+e.Message);normal=false;}
            }
            var recoveryClock=Stopwatch.StartNew();int successful=0;
            do{
                string failure;bool restored=RestoreTransport(h,out failure);
                successful=restored?successful+1:0;
                log.AppendLine(DateTimeOffset.Now.ToString("o")+" "+(restored?"두 팬 상한·최소 요청 해제, 정상 상태 확인":failure));
                try{File.WriteAllText(Path.Combine(Root,"SurfaceFan-watchdog-v06.txt"),log.ToString(),Encoding.UTF8);}catch{}
                if(normal&&restored)break;
                if(!parent.HasExited){try{parent.Kill();parent.WaitForExit(1000);}catch{}successful=0;}
                Thread.Sleep(1000);
            }while(recoveryClock.ElapsedMilliseconds<20000||successful<2);
        }
    }
}

internal sealed partial class ControlForm : Form {
    readonly FanPanel[] panels={new FanPanel(1),new FanPanel(2)};readonly Label status=new CompactStatus(),temperature=new Label();readonly Button autoAll=new UiButton(),diagnostics=new Button(),updates=new Button(),exitButton=new Button();readonly UiButton settingsButton=new UiButton{Glyph=UiGlyph.Settings};readonly CheckBox autoStart=new CheckBox();readonly ToolTip temperatureTip=new ToolTip();
    readonly NotifyIcon tray=new NotifyIcon();readonly ContextMenuStrip trayMenu=new ContextMenuStrip(),settingsMenu=new ContextMenuStrip();readonly ToolStripMenuItem trayStartup=new ToolStripMenuItem("로그인 시 실행"),trayUpdate=new ToolStripMenuItem("업데이트 확인");readonly EventWaitHandle showWindow;readonly bool startHidden,previewMode;
    readonly FanFeedback[] feedback={new FanFeedback(),new FanFeedback()};readonly string[] lastObservation={"",""};readonly Stopwatch observations=Stopwatch.StartNew();Reading evaluatedReading;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer(),debounce=new System.Windows.Forms.Timer();
    FanController controller;Reading lastReading;bool busy,closing,canClose,suppress,faulted,exitRequested,startupBusy,updating,trayNoticeShown;int edits;
    internal ControlForm(bool test,bool background,EventWaitHandle showSignal,bool designPreview=false,int initialFan2Cap=-1){
        SuspendLayout();
        startHidden=background;showWindow=showSignal;previewMode=designPreview;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        Text=designPreview?"Surface Fan · Design preview":"Surface Fan · 0.12.3";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font=new Font("Segoe UI",9.5f);BackColor=UiPalette.Window;ForeColor=UiPalette.Text;
        ClientSize=new Size(624,414);FormBorderStyle=designPreview?FormBorderStyle.None:FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
        var mark=new PictureBox{Location=new Point(24,22),Size=new Size(22,22),SizeMode=PictureBoxSizeMode.Zoom,TabStop=false};
        using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("SurfaceFan.Mark.png")){
            if(stream!=null)using(var source=Image.FromStream(stream))mark.Image=new Bitmap(source);else mark.Image=Icon.ToBitmap();
        }
        Controls.Add(mark);
        Controls.Add(new Label{Text="Surface Fan",Location=new Point(55,23),Size=new Size(250,25),Font=new Font("Segoe UI Semibold",11),ForeColor=UiPalette.Text});
        temperature.Text="— °C";temperature.SetBounds(425,22,126,24);temperature.Font=new Font("Segoe UI",10);temperature.ForeColor=UiPalette.Muted;temperature.TextAlign=ContentAlignment.MiddleRight;Controls.Add(temperature);
        settingsButton.SetBounds(568,17,32,32);settingsButton.AccessibleName="설정";settingsButton.BackColor=UiPalette.Window;settingsButton.Tint=UiPalette.Muted;Controls.Add(settingsButton);temperatureTip.SetToolTip(settingsButton,"설정");
        for(int i=0;i<2;i++){int fan=i;panels[i].SetBounds(24,64+i*144,576,144);panels[i].Enabled=false;Controls.Add(panels[i]);
            panels[i].Slider.ValueChanged+=delegate{panels[fan].Preview();Queue();};
            panels[i].AutoBox.CheckedChanged+=delegate{panels[fan].Preview();Queue();};
            panels[i].Slider.DragCompleted+=delegate{if(!suppress)Queue();};
        }
        autoAll.Text="모두 자동";autoAll.BackColor=UiPalette.Window;autoAll.SetBounds(24,360,104,34);autoAll.Enabled=false;Controls.Add(autoAll);
        status.Text="연결 중…";status.SetBounds(146,366,454,24);status.ForeColor=UiPalette.Muted;Controls.Add(status);
        autoAll.Click+=delegate{suppress=true;foreach(var panel in panels){panel.AutoBox.Checked=true;panel.Preview();}suppress=false;Queue();};
        diagnostics.Click+=delegate{SaveDiagnostics();};updates.Click+=async delegate{await CheckUpdates();};exitButton.Click+=delegate{ExitApp();};
        autoStart.Enabled=false;autoStart.CheckedChanged+=async delegate{if(!startupBusy)await ConfigureStartup(autoStart.Checked);};
        foreach(var menu in new[]{trayMenu,settingsMenu}){menu.Renderer=new DarkMenuRenderer();menu.BackColor=UiPalette.Card;menu.ForeColor=UiPalette.Text;menu.Font=new Font("Segoe UI",9.5f);menu.Padding=new Padding(4);menu.ShowImageMargin=false;menu.ShowCheckMargin=true;}
        trayMenu.Items.Add("열기",null,delegate{OpenWindow();});trayMenu.Items.Add("모두 자동",null,delegate{autoAll.PerformClick();});trayMenu.Items.Add(new ToolStripSeparator());trayMenu.Items.Add("종료",null,delegate{ExitApp();});
        settingsMenu.Items.Add(trayStartup);settingsMenu.Items.Add(trayUpdate);
        var advanced=new ToolStripMenuItem("고급");advanced.DropDownItems.Add("진단 저장…",null,delegate{SaveDiagnostics();});settingsMenu.Items.Add(advanced);
        settingsMenu.Items.Add(new ToolStripSeparator());settingsMenu.Items.Add("종료",null,delegate{ExitApp();});
        foreach(var menu in new[]{trayMenu,settingsMenu})foreach(ToolStripItem item in menu.Items)if(!(item is ToolStripSeparator))item.Padding=new Padding(8,5,8,5);
        temperatureTip.SetToolTip(autoAll,"두 팬의 상한·정지 요청을 해제합니다.");
        settingsButton.Click+=delegate{settingsMenu.Show(settingsButton,new Point(settingsButton.Width,settingsButton.Height),ToolStripDropDownDirection.BelowLeft);};
        trayStartup.Click+=async delegate{await ConfigureStartup(!autoStart.Checked);};trayUpdate.Click+=async delegate{await CheckUpdates();};
        FormClosed+=delegate{tray.Visible=false;tray.Dispose();trayMenu.Dispose();settingsMenu.Dispose();temperatureTip.Dispose();timer.Dispose();debounce.Dispose();mark.Image.Dispose();};
        BuildUpdateUi();
        ResumeLayout(false);PerformAutoScale();
        if(designPreview){suppress=true;panels[0].Enabled=panels[1].Enabled=autoAll.Enabled=true;panels[0].AutoBox.Checked=true;panels[1].AutoBox.Checked=false;panels[1].Slider.Value=1000;panels[0].Actual(4048,"",false);panels[1].Actual(0,"0 RPM 응답",false);panels[0].Preview();panels[1].Preview();temperature.Text="43.2 °C";status.Text="";suppress=false;return;}
        tray.Icon=Icon;tray.Text="Surface Fan";tray.ContextMenuStrip=trayMenu;tray.DoubleClick+=delegate{OpenWindow();};tray.Visible=true;
        if(startHidden){WindowState=FormWindowState.Minimized;ShowInTaskbar=false;}
        Resize+=delegate{if(WindowState==FormWindowState.Minimized&&!closing)Hide();};
        debounce.Interval=400;debounce.Tick+=async delegate{debounce.Stop();if(busy||panels[0].Slider.IsDragging||panels[1].Slider.IsDragging){debounce.Start();return;}await Apply();};
        timer.Interval=1000;timer.Tick+=async delegate{if(showWindow.WaitOne(0))OpenWindow();if(controller==null||closing)return;if(!controller.Pulse()){if(!faulted)Fault("복귀 감시가 종료됐습니다. 앱을 다시 실행해 주세요.");return;}if(!busy&&!faulted)await Poll();};timer.Start();
        Shown+=async delegate{
            if(startHidden)Hide();await LoadStartup();await Initialize();
            // An explicit launch request applies once, only after model checks,
            // watchdog startup and release of old requests have all succeeded.
            // Ordinary startup and sign-in still leave both fans automatic.
            if(initialFan2Cap>=0&&!faulted&&controller!=null){
                suppress=true;panels[1].Slider.Value=initialFan2Cap;panels[1].AutoBox.Checked=false;panels[1].Preview();suppress=false;
                await Apply();
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--verify-tray")>=0)await VerifyTray();StartUpdateChecks();
        };FormClosing+=OnClosing;
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);WindowChrome.Apply(Handle);}
    void OpenWindow(){if(closing)return;ShowInTaskbar=true;Show();WindowState=FormWindowState.Normal;Activate();}
    void ExitApp(){exitRequested=true;Close();}
    async Task VerifyTray(){string report=Path.Combine(FanController.Root,"SurfaceFan-tray-verification.txt");try{if(faulted||controller==null)throw new Exception("App initialization failed");Close();await Task.Delay(400);if(Visible||!tray.Visible||closing||!controller.Pulse())throw new Exception("Close-to-tray failed");OpenWindow();if(!Visible)throw new Exception("Tray reopen failed");WindowState=FormWindowState.Minimized;await Task.Delay(400);if(Visible||!tray.Visible)throw new Exception("Minimize-to-tray failed");using(var second=Process.Start(new ProcessStartInfo(Application.ExecutablePath){UseShellExecute=false,CreateNoWindow=true})){bool exited=await Task.Run(()=>second.WaitForExit(5000));if(!exited)throw new Exception("Second instance did not exit");}await Task.Delay(1500);if(!Visible||WindowState!=FormWindowState.Normal||!controller.Pulse())throw new Exception("Second launch did not reopen the live app");File.WriteAllText(report,"PASS: close/minimize keep tray and watchdog alive; reopen and second-launch focus work. No fan speed request changed by this UI test.");status.Text="트레이 숨김·다시 열기·중복 실행 확인 완료";}catch(Exception e){File.WriteAllText(report,"FAIL: "+e.Message);OpenWindow();status.Text="트레이 검사: "+e.Message;}}
    async Task LoadStartup(){startupBusy=true;try{autoStart.Checked=await Task.Run(()=>DesktopIntegration.IsAutoStartEnabled());if(autoStart.Checked)await Task.Run(()=>DesktopIntegration.EnsureTaskLaunchPermissionForExecutable(Application.ExecutablePath));trayStartup.Checked=autoStart.Checked;}catch(Exception e){FanController.Log("자동 시작 조회 실패: "+e.Message);}finally{startupBusy=false;autoStart.Enabled=true;}}
    async Task ConfigureStartup(bool wanted){if(startupBusy||closing)return;startupBusy=true;autoStart.Enabled=false;trayStartup.Enabled=false;try{await Task.Run(()=>DesktopIntegration.SetAutoStart(wanted));bool actual=await Task.Run(()=>DesktopIntegration.IsAutoStartEnabled());autoStart.Checked=actual;trayStartup.Checked=actual;status.Text=actual?"Windows 로그인 시 트레이에서 자동으로 실행합니다.":"자동 시작을 해제했습니다.";}catch(Exception e){MessageBox.Show(this,e.Message,"자동 시작 설정 실패");}finally{startupBusy=false;autoStart.Enabled=true;trayStartup.Enabled=true;}await LoadStartup();}
    void Queue(){if(previewMode||suppress||closing||faulted)return;edits++;debounce.Stop();debounce.Start();if(lastReading!=null)Show(lastReading);}
    void Sync(Reading r){suppress=true;for(int i=0;i<2;i++){panels[i].AutoBox.Checked=r.Auto[i];panels[i].Slider.Value=r.RequestedRpm[i];panels[i].Preview();}suppress=false;Show(r);}
    void Show(Reading r){
        lastReading=r;
        for(int i=0;i<2;i++){
            if(!Object.ReferenceEquals(evaluatedReading,r))feedback[i].Observe(r.Auto[i],r.RequestedRpm[i],r.Rpm[i],observations.Elapsed.TotalSeconds);
            bool pending=panels[i].AutoBox.Checked!=r.Auto[i]||(!r.Auto[i]&&panels[i].Slider.Value!=r.RequestedRpm[i]);
            string observation=pending?"전송 대기":feedback[i].Text;
            panels[i].Actual(r.Rpm[i],observation,!pending&&feedback[i].Attention);
            if(!pending&&lastObservation[i]!=observation){lastObservation[i]=observation;FanController.Log("팬"+(i+1)+" 관측: "+FanController.RequestDescription(r.Auto[i],r.RequestedRpm[i])+", 응답="+r.Rpm[i]+" RPM, "+observation);}
        }
        evaluatedReading=r;temperature.Text=Double.IsNaN(r.Temperature)?"— °C":r.Temperature.ToString("F1")+" °C";temperatureTip.SetToolTip(temperature,"Surface 센서 최고 온도 · CPU 코어 온도 아님\n"+(r.TemperatureDetails??r.TemperatureError??""));
    }
    void SaveDiagnostics(){try{using(var dialog=new SaveFileDialog{Title="호환성 진단 정보 저장",Filter="Text file|*.txt",FileName="SurfaceFan-diagnostics.txt",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)})if(dialog.ShowDialog(this)==DialogResult.OK){File.WriteAllText(dialog.FileName,SurfaceFanDiagnostics.CreateReport(),Encoding.UTF8);status.Text="진단 정보를 저장했습니다. 파일 내용은 자동 전송되지 않습니다.";}}catch(Exception e){MessageBox.Show(this,e.Message,"저장 실패");}}
    async Task Initialize(){busy=true;try{controller=await Task.Run(()=>new FanController());await Task.Run(()=>controller.StartGuard());timer.Start();await Task.Run(()=>controller.Release());Sync(await Task.Run(()=>controller.Read()));
        status.Text="";
        foreach(var panel in panels)panel.Enabled=!faulted;autoAll.Enabled=!faulted;
    }catch(Exception e){Fault(e.Message);}finally{busy=false;}}
    async Task Apply(){if(controller==null||closing||faulted)return;busy=true;int version=edits;
        bool[] modes={panels[0].AutoBox.Checked,panels[1].AutoBox.Checked};int[] values={panels[0].Slider.Value,panels[1].Slider.Value};
        Exception error=null;
        try{status.Text="전송 중…";await Task.Run(()=>controller.Apply(modes,values,false));Reading r=await Task.Run(()=>controller.Read());if(!faulted){Show(r);if(version==edits)Sync(r);status.ForeColor=UiPalette.Muted;status.Text="";}FanController.Log("Surface 센서 최고="+r.Temperature.ToString("F1")+" °C, 센서="+r.TemperatureSensor);}
        catch(Exception e){error=e;if(!faulted){status.Text=e.Message;status.ForeColor=Color.FromArgb(255,151,135);}FanController.Log("적용 오류: "+e.Message);}
        if(error!=null)try{Reading r=await Task.Run(()=>controller.Read());if(version==edits)Sync(r);}catch{Fault("통신 오류가 발생했습니다. 앱을 다시 실행해 주세요.");}
        busy=false;
    }
    async Task Poll(){busy=true;try{Show(await Task.Run(()=>controller.Read()));}catch(Exception e){Fault(e.Message);}finally{busy=false;}}
    async void Fault(string message){faulted=true;debounce.Stop();foreach(var panel in panels)panel.Enabled=false;autoAll.Enabled=false;status.Text=message;temperature.Text="— °C";status.ForeColor=Color.FromArgb(255,151,135);FanController.Log("오류: "+message);if(controller!=null)try{await Task.Run(()=>controller.Release());}catch{}}
    async void OnClosing(object sender,FormClosingEventArgs e){if(canClose)return;e.Cancel=true;if(!exitRequested&&e.CloseReason==CloseReason.UserClosing){Hide();if(!trayNoticeShown){trayNoticeShown=true;tray.ShowBalloonTip(2500,"Surface Fan","트레이에서 계속 실행 중입니다. 완전히 닫으려면 트레이 메뉴의 '종료'를 선택하세요.",ToolTipIcon.Info);}return;}if(closing)return;if(busy||startupBusy||updating){exitRequested=false;OpenWindow();status.Text="현재 요청이 끝난 뒤 종료해 주세요.";return;}closing=true;timer.Stop();debounce.Stop();foreach(var p in panels)p.Enabled=false;autoAll.Enabled=false;status.Text="정상 팬 상태와 자동 제어로 복귀 중…";try{if(controller!=null)await Task.Run(()=>controller.Dispose());}catch(Exception ex){MessageBox.Show(ex.Message,"복귀 확인 필요");}canClose=true;Close();}
}
internal static class Program {
    internal static int ParseInitialFan2Cap(string[] args){
        if(args.Length==0||(args.Length==1&&(args[0]=="--background"||args[0]=="--verify-tray")))return -1;
        int rpm;
        if(args.Length==2&&args[0]=="--fan2-cap"&&Int32.TryParse(args[1],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out rpm))return FanCeiling.RequestRpm(rpm);
        throw new ArgumentException("지원하지 않는 실행 인수입니다.");
    }
    static void TestInitialFan2Cap(){
        if(ParseInitialFan2Cap(new string[0])!=-1||ParseInitialFan2Cap(new[]{"--background"})!=-1||ParseInitialFan2Cap(new[]{"--fan2-cap","500"})!=500||ParseInitialFan2Cap(new[]{"--fan2-cap","1000"})!=1000||ParseInitialFan2Cap(new[]{"--fan2-cap","7500"})!=7500)throw new Exception("Explicit cap launch parsing failed");
        foreach(var args in new[]{new[]{"--fan2-cap"},new[]{"--fan2-cap","-1"},new[]{"--fan2-cap","7501"},new[]{"--fan2-cap","NaN"},new[]{"--fan2-cap","1000","extra"},new[]{"--background","1000"}}){bool rejected=false;try{ParseInitialFan2Cap(args);}catch(ArgumentException){rejected=true;}if(!rejected)throw new Exception("Invalid cap launch accepted");}
    }
    [STAThread] static void Main(string[] args){
        if((args.Length==2||args.Length==3)&&args[0]=="--render-preview"){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var form=new ControlForm(false,false,null,true)){
                if(args.Length==3&&args[2]=="update")form.PreviewUpdateUi();
                form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-5000,-5000);form.Show();Application.DoEvents();
                var layout=new StringBuilder();foreach(Control control in form.Controls)layout.AppendLine(control.GetType().Name+" | "+control.Text+" | "+control.Bounds+" | "+control.Visible+" | "+control.ForeColor);File.WriteAllText(args[1]+".layout.txt",layout.ToString());
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));bitmap.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);}form.Close();
            }return;
        }
        if(args.Length==2&&args[0]=="--watchdog"){try{FanController.Watchdog(args[1]);}catch(Exception e){FanController.Log("감시 오류: "+e);}return;}
        if(args.Length==2&&args[0]=="--self-test"){
            TestInitialFan2Cap();
            string result=FanProtocol.SelfTest();if(FanController.ToRpm(0)!=0||FanController.ToRpm(1000)!=1000||FanController.ToRpm(7500)!=7500)throw new Exception("Mapping failed");
            if(BitConverter.ToString(FanProtocol.MinimumRequest(1,1500))!="05-01-01-00-0B-02-00-DC-05")throw new Exception("Low RPM packet failed");
            if(BitConverter.ToString(FanProtocol.StateRequest(2))!="05-01-01-00-0F-01-00-02")throw new Exception("State packet failed");
            if(BitConverter.ToString(FanProtocol.StateRequest(1))!="05-01-01-00-0F-01-00-01")throw new Exception("Restore packet failed");
            int failures=0;try{FanProtocol.MinimumRequest(1,-1);}catch(ArgumentException){failures++;}try{FanProtocol.MinimumRequest(1,11001);}catch(ArgumentException){failures++;}try{FanProtocol.StateRequest(0);}catch(ArgumentException){failures++;}try{FanProtocol.ThermalRequest(3,0);}catch(ArgumentException){failures++;}if(failures!=4)throw new Exception("Allowlist failed");
            File.WriteAllText(args[1],result+" "+FanController.BackendSelfTest()+" "+FanCeiling.PureSelfTest()+" "+DesktopIntegration.SelfTest()+" "+FanFeedback.SelfTest()+" "+FanRpmInput.SelfTest()+" "+AppUpdate.SelfTest());return;
        }
        int initialFan2Cap;try{initialFan2Cap=ParseInitialFan2Cap(args);}catch(Exception e){MessageBox.Show(e.Message);return;}
        if(!DeviceGate.IsAdmin){MessageBox.Show("관리자 권한으로 실행해 주세요.");return;}
        bool created;using(var mutex=new Mutex(true,"Local\\SurfaceFanControl-Session",out created)){if(!created){try{using(var signal=EventWaitHandle.OpenExisting("Local\\SurfaceFanControl-ShowWindow"))signal.Set();if(initialFan2Cap>=0)MessageBox.Show("이미 실행 중입니다. 열린 창에서 팬 2 상한을 설정해 주세요. 실행 인수의 요청은 적용하지 않았습니다.");}catch{MessageBox.Show("Surface Fan이 이미 실행 중이거나 자동 복귀 중입니다.");}return;}using(var showSignal=DesktopIntegration.CreateShowWindowSignal()){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new ControlForm(false,args.Length==1&&args[0]=="--background",showSignal,false,initialFan2Cap));}}
    }
}
