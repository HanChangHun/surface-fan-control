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
    internal int[] Rpm;internal bool[] Auto;internal int[] Percent;internal double Temperature;internal byte TemperatureSensor;internal string TemperatureDetails,TemperatureError;
}
internal sealed class FanController : IDisposable {
    internal static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    readonly object sync=new object();readonly SafeFileHandle device;
    readonly bool[] automatic={true,true};readonly int[] percent={18,18};
    EventWaitHandle ready,pulse,quit,arm,disarm;Process guard;
    ushort sensorMask;string lastTemperatureError;
    internal static int ToRpm(int value){if(value<0||value>100)throw new ArgumentOutOfRangeException("value");return value*110;}
    internal static SafeFileHandle OpenVerified(){
        if(!DeviceGate.IsAdmin)throw new Exception("관리자 권한이 필요합니다.");string model="";
        using(var q=new ManagementObjectSearcher("SELECT Model FROM Win32_ComputerSystem"))using(var rows=q.Get())foreach(ManagementObject row in rows){model=Convert.ToString(row["Model"]);row.Dispose();}
        if(model!="Surface Laptop Studio 2"||!DeviceGate.VerifiedDriver(new StringBuilder()))throw new Exception("아직 제어를 지원하지 않는 기종 또는 드라이버입니다. '진단 정보 저장'으로 호환성 제보 자료를 만들 수 있습니다.");
        var paths=DeviceGate.Interfaces();if(paths.Count!=1)throw new Exception("Surface 제어기를 특정하지 못했습니다.");
        var h=DeviceGate.CreateFile(paths[0],0xC0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
        if(h.IsInvalid){h.Dispose();throw new Exception("Surface 제어기 연결 실패");}return h;
    }
    internal FanController(){device=OpenVerified();try{
        if(FanProtocol.ParseCount(FanProtocol.Query(device,3,0))!=2)throw new Exception("팬 개수가 다릅니다.");
        for(byte f=1;f<=2;f++){byte[] b=FanProtocol.Query(device,6,f);if(b.Length!=38||BitConverter.ToUInt16(b,4)!=3000||BitConverter.ToUInt16(b,6)!=11000)throw new Exception("팬 구성 값이 검증한 값과 다릅니다.");}
        try{sensorMask=FanProtocol.SensorMask(device);}catch(Exception e){lastTemperatureError=e.Message;Log("온도 조회 초기화 실패: "+e.Message);}
    }catch{device.Dispose();throw;}}
    internal static void Log(string value){try{File.AppendAllText(Path.Combine(Root,"SurfaceFan-actions-v06.txt"),DateTimeOffset.Now.ToString("o")+" "+value+Environment.NewLine,Encoding.UTF8);}catch{}}
    internal void StartGuard(){
        string key=Process.GetCurrentProcess().Id+"."+Guid.NewGuid().ToString("N"),prefix="Local\\SurfaceFanV2."+key;
        ready=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".ready");pulse=new EventWaitHandle(false,EventResetMode.AutoReset,prefix+".pulse");quit=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".quit");arm=new EventWaitHandle(false,EventResetMode.AutoReset,prefix+".arm");disarm=new EventWaitHandle(false,EventResetMode.AutoReset,prefix+".disarm");
        guard=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--watchdog "+key){UseShellExecute=false,CreateNoWindow=true});
        if(!ready.WaitOne(10000)||guard.HasExited)throw new Exception("자동 복귀 감시가 준비되지 않았습니다.");pulse.Set();Log("감시 시작");
    }
    internal bool Pulse(){if(guard==null||guard.HasExited)return false;pulse.Set();return true;}
    void Normal(){FanProtocol.SetState(device,1);if(FanProtocol.ReadState(device)!=1)throw new Exception("정상 팬 상태로 복귀하지 못했습니다.");}
    void SetRequests(bool[] modes,int[] values){for(byte f=1;f<=2;f++)FanProtocol.SetMinimum(device,f,modes[f-1]?0:ToRpm(values[f-1]));}
    int[] Speeds(){return new int[]{FanProtocol.ParseRpm(FanProtocol.Query(device,1,1)),FanProtocol.ParseRpm(FanProtocol.Query(device,1,2))};}
    internal void Apply(bool[] modes,int[] values,bool forceStop){lock(sync){
        if(modes.Length!=2||values.Length!=2)throw new ArgumentException("Two fans required");for(int i=0;i<2;i++)ToRpm(values[i]);
        if(!Pulse())throw new Exception("복귀 감시가 종료됐습니다. 앱을 다시 실행해 주세요.");
        int[] actual=Speeds();bool reset=false;
        for(int i=0;i<2;i++)if(!modes[i]&&ToRpm(values[i])<3000){
            bool changed=modes[i]!=automatic[i]||values[i]!=percent[i];
            if((forceStop&&values[i]==0)||(changed&&(values[i]==0||automatic[i]||ToRpm(percent[i])>=3000||actual[i]>=2900)))reset=true;
        }
        try{
            if(reset){
                Log("저속/정지를 위한 두 팬 상태 전환 시작");arm.Set();
                try{FanProtocol.SetMinimum(device,1,0);FanProtocol.SetMinimum(device,2,0);FanProtocol.SetState(device,2);Thread.Sleep(1000);}
                finally{Normal();disarm.Set();}
            }else Normal();
            SetRequests(modes,values);Array.Copy(modes,automatic,2);Array.Copy(values,percent,2);
            Log("설정: 팬1="+(modes[0]?"자동":values[0]+"%")+", 팬2="+(modes[1]?"자동":values[1]+"%")+", state="+FanProtocol.ReadState(device));
        }catch{try{ReleaseUnlocked();}catch{}throw;}
    }}
    void ReleaseUnlocked(){
        Exception error=null;try{Normal();}catch(Exception e){error=e;}
        for(byte f=1;f<=2;f++)try{FanProtocol.SetMinimum(device,f,0);}catch(Exception e){error=e;}
        automatic[0]=automatic[1]=true;if(error!=null)throw error;Log("두 팬 정상 상태·자동 제어 복귀 완료");
    }
    internal void Release(){lock(sync)ReleaseUnlocked();}
    internal Reading Read(){lock(sync){
        var result=new Reading{Rpm=Speeds(),Auto=(bool[])automatic.Clone(),Percent=(int[])percent.Clone(),Temperature=Double.NaN};
        // Temperature is observational only: no fan writes, blocking threshold, or mode changes.
        try{if(sensorMask==0)sensorMask=FanProtocol.SensorMask(device);var temp=FanProtocol.ReadTemperatures(device,sensorMask);result.Temperature=temp.Maximum;result.TemperatureSensor=temp.Sensor;result.TemperatureDetails=temp.Details;lastTemperatureError=null;}
        catch(Exception e){result.TemperatureError=e.Message;if(lastTemperatureError!=e.Message)Log("온도 조회 실패: "+e.Message);lastTemperatureError=e.Message;}
        return result;
    }}
    public void Dispose(){lock(sync){bool normal=false;try{ReleaseUnlocked();normal=true;}finally{
        if(normal&&quit!=null)quit.Set();device.Dispose();if(guard!=null){if(normal)guard.WaitForExit(3000);guard.Dispose();}
        foreach(var e in new EventWaitHandle[]{ready,pulse,quit,arm,disarm})if(e!=null)e.Dispose();
    }}}
    internal static void Watchdog(string key){
        string[] parts=key.Split('.');Guid token;if(parts.Length!=2||!Guid.TryParseExact(parts[1],"N",out token))return;
        string prefix="Local\\SurfaceFanV2."+key;
        using(var h=OpenVerified())using(var ready=EventWaitHandle.OpenExisting(prefix+".ready"))using(var pulse=EventWaitHandle.OpenExisting(prefix+".pulse"))using(var quit=EventWaitHandle.OpenExisting(prefix+".quit"))using(var arm=EventWaitHandle.OpenExisting(prefix+".arm"))using(var disarm=EventWaitHandle.OpenExisting(prefix+".disarm")){
            Process parent=null;try{parent=Process.GetProcessById(int.Parse(parts[0]));}catch(ArgumentException){}
            try{
                var clock=Stopwatch.StartNew();long last=0,deadline=0;bool normal=false;string reason="";ready.Set();
                while(true){int signal=WaitHandle.WaitAny(new WaitHandle[]{pulse,quit,arm,disarm},250);long now=clock.ElapsedMilliseconds;
                    if(signal==0)last=now;if(signal==2)deadline=now+3000;if(signal==3)deadline=0;
                    if(signal==1){normal=true;reason="정상 종료";break;}
                    if(parent==null||parent.HasExited){reason="앱 종료 감지";break;}
                    if(deadline>0&&now>=deadline){reason="정지 전환 3초 초과";break;}
                    if(now-last>8000){reason="앱 응답 없음";break;}
                }
                var log=new StringBuilder(DateTimeOffset.Now.ToString("o")+" "+reason+Environment.NewLine);
                try{FanProtocol.SetState(h,1);log.AppendLine("정상 팬 상태 복귀: "+FanProtocol.ReadState(h));}catch(Exception e){log.AppendLine("상태 복귀 실패: "+e.Message);}
                for(byte f=1;f<=2;f++)try{FanProtocol.SetMinimum(h,f,normal?0:3000);log.AppendLine("팬 "+f+": "+(normal?"자동":"3000 RPM 복구 요청"));}catch(Exception e){log.AppendLine("팬 복구 실패: "+e.Message);}
                File.WriteAllText(Path.Combine(Root,"SurfaceFan-watchdog-v06.txt"),log.ToString(),Encoding.UTF8);
            }finally{if(parent!=null)parent.Dispose();}
        }
    }
}

internal sealed class FanPanel : Panel {
    internal readonly CheckBox AutoBox=new CheckBox();internal readonly TrackBar Slider=new TrackBar();
    internal readonly Button StopButton=new Button();readonly Label rpm=new Label(),request=new Label(),pct=new Label();
    internal FanPanel(int fan){
        BackColor=Color.White;BorderStyle=BorderStyle.FixedSingle;Size=new Size(730,175);
        var title=new Label{Text="팬 "+fan,Location=new Point(18,12),AutoSize=true,Font=new Font("Malgun Gothic",14,FontStyle.Bold)};
        rpm.Text="— RPM";rpm.SetBounds(195,12,260,35);rpm.Font=new Font("Segoe UI",18,FontStyle.Bold);
        pct.SetBounds(600,14,110,30);pct.Font=new Font("Segoe UI",16,FontStyle.Bold);pct.TextAlign=ContentAlignment.MiddleRight;
        AutoBox.Text="자동";AutoBox.Checked=true;AutoBox.SetBounds(20,54,110,25);
        request.SetBounds(150,54,550,25);request.ForeColor=Color.DimGray;
        Slider.SetBounds(15,88,700,43);Slider.Minimum=0;Slider.Maximum=100;Slider.TickFrequency=10;Slider.Value=18;Slider.Enabled=false;
        StopButton.Text="정지 요청";StopButton.SetBounds(20,135,110,30);
        var help=new Label{Text="0 = 정지 요청     1~100 = RPM 요청",Location=new Point(155,141),AutoSize=true,ForeColor=Color.DimGray};
        Controls.AddRange(new Control[]{title,rpm,pct,AutoBox,request,Slider,StopButton,help});Preview();
    }
    internal void Preview(){Slider.Enabled=!AutoBox.Checked;pct.Text=AutoBox.Checked?"AUTO":Slider.Value+"%";request.Text=AutoBox.Checked?"펌웨어 자동 제어":Slider.Value==0?"정지 요청 · 발열 시 다시 돌 수 있음":"최소 "+FanController.ToRpm(Slider.Value).ToString("N0")+" RPM 요청";}
    internal void Actual(int value){rpm.Text=value.ToString("N0")+" RPM";}
}
internal sealed class ControlForm : Form {
    readonly FanPanel[] panels={new FanPanel(1),new FanPanel(2)};readonly Label status=new Label(),temperature=new Label();readonly Button autoAll=new Button(),diagnostics=new Button(),updates=new Button(),exitButton=new Button();readonly CheckBox autoStart=new CheckBox();readonly ToolTip temperatureTip=new ToolTip();
    readonly NotifyIcon tray=new NotifyIcon();readonly ContextMenuStrip trayMenu=new ContextMenuStrip();readonly ToolStripMenuItem trayStartup=new ToolStripMenuItem("Windows 로그인 시 자동 시작"),trayUpdate=new ToolStripMenuItem("업데이트 확인");readonly EventWaitHandle showWindow;readonly bool startHidden;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer(),debounce=new System.Windows.Forms.Timer();
    FanController controller;bool busy,verifying,closing,canClose,suppress,forceStop,faulted,exitRequested,startupBusy,updating,trayNoticeShown;int edits;readonly bool verify;
    internal ControlForm(bool test,bool background,EventWaitHandle showSignal){
        verify=test;startHidden=background;showWindow=showSignal;Text="Surface Fan · 팬별 제어 v0.8.0";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);ClientSize=new Size(780,730);MinimumSize=new Size(796,769);StartPosition=FormStartPosition.CenterScreen;Font=new Font("Malgun Gothic",10);BackColor=Color.FromArgb(245,247,251);
        Controls.Add(new Label{Text="Surface Fan",Font=new Font("Segoe UI",24,FontStyle.Bold),AutoSize=true,Location=new Point(25,15)});
        Controls.Add(new Label{Text="각 팬을 자동 또는 수동으로 설정하세요.",AutoSize=true,Location=new Point(28,67),ForeColor=Color.DimGray});
        for(int i=0;i<2;i++){int fan=i;panels[i].Location=new Point(25,105+i*185);panels[i].Enabled=false;Controls.Add(panels[i]);
            panels[i].Slider.ValueChanged+=delegate{panels[fan].Preview();Queue(false);};
            panels[i].AutoBox.CheckedChanged+=delegate{panels[fan].Preview();Queue(false);};
            panels[i].StopButton.Click+=delegate{suppress=true;panels[fan].AutoBox.Checked=false;panels[fan].Slider.Value=0;panels[fan].Preview();suppress=false;Queue(true);};
        }
        Controls.Add(new Label{Text="저속·정지 전환은 두 팬에 잠깐 영향을 줍니다. 실제 정지·저속은 보장되지 않습니다.\n온도는 참고용으로 표시합니다. 앱의 온도 차단 기준은 없습니다.",Location=new Point(28,477),Size=new Size(725,53),ForeColor=Color.FromArgb(80,88,102)});
        temperature.Text="Surface 센서: 조회 중…";temperature.SetBounds(28,532,725,30);temperature.ForeColor=Color.FromArgb(80,88,102);Controls.Add(temperature);
        autoAll.Text="둘 다 자동으로";autoAll.SetBounds(28,580,160,36);autoAll.Enabled=false;Controls.Add(autoAll);
        diagnostics.Text="진단 정보 저장";diagnostics.SetBounds(200,580,160,36);Controls.Add(diagnostics);diagnostics.Click+=delegate{SaveDiagnostics();};
        updates.Text="업데이트 확인";updates.SetBounds(372,580,160,36);Controls.Add(updates);updates.Click+=async delegate{await CheckUpdates();};
        exitButton.Text="앱 종료";exitButton.SetBounds(544,580,160,36);Controls.Add(exitButton);exitButton.Click+=delegate{ExitApp();};
        autoStart.Text="Windows 로그인 시 자동 시작";autoStart.SetBounds(28,627,330,27);autoStart.Enabled=false;Controls.Add(autoStart);autoStart.CheckedChanged+=async delegate{if(!startupBusy)await ConfigureStartup(autoStart.Checked);};
        Controls.Add(new Label{Text="창을 닫으면 트레이에서 계속 실행합니다.",Location=new Point(368,629),Size=new Size(380,27),ForeColor=Color.DimGray});
        status.Text="연결 중…";status.SetBounds(28,668,725,52);status.ForeColor=Color.DimGray;Controls.Add(status);
        trayMenu.Items.Add("열기",null,delegate{OpenWindow();});trayMenu.Items.Add("둘 다 자동으로",null,delegate{autoAll.PerformClick();});trayMenu.Items.Add(new ToolStripSeparator());trayMenu.Items.Add(trayStartup);trayMenu.Items.Add(trayUpdate);trayMenu.Items.Add(new ToolStripSeparator());trayMenu.Items.Add("종료",null,delegate{ExitApp();});
        trayStartup.Click+=async delegate{await ConfigureStartup(!autoStart.Checked);};trayUpdate.Click+=async delegate{await CheckUpdates();};tray.Icon=Icon;tray.Text="Surface Fan";tray.ContextMenuStrip=trayMenu;tray.DoubleClick+=delegate{OpenWindow();};tray.Visible=true;
        if(startHidden){WindowState=FormWindowState.Minimized;ShowInTaskbar=false;}
        Resize+=delegate{if(WindowState==FormWindowState.Minimized&&!closing)Hide();};
        autoAll.Click+=delegate{suppress=true;foreach(var panel in panels){panel.AutoBox.Checked=true;panel.Preview();}suppress=false;Queue(false);};
        debounce.Interval=350;debounce.Tick+=async delegate{debounce.Stop();if(busy){debounce.Start();return;}await Apply();};
        timer.Interval=1000;timer.Tick+=async delegate{if(showWindow.WaitOne(0))OpenWindow();if(controller==null||closing)return;if(!controller.Pulse()){if(!faulted)Fault("복귀 감시가 종료됐습니다. 앱을 다시 실행해 주세요.");return;}if(!busy&&!verifying&&!faulted)await Poll();};timer.Start();
        Shown+=async delegate{if(startHidden)Hide();await LoadStartup();await Initialize();if(Array.IndexOf(Environment.GetCommandLineArgs(),"--verify-tray")>=0)await VerifyTray();};FormClosing+=OnClosing;FormClosed+=delegate{tray.Visible=false;tray.Dispose();trayMenu.Dispose();temperatureTip.Dispose();timer.Dispose();debounce.Dispose();};
    }
    void OpenWindow(){if(closing)return;ShowInTaskbar=true;Show();WindowState=FormWindowState.Normal;Activate();}
    void ExitApp(){exitRequested=true;Close();}
    async Task VerifyTray(){string report=Path.Combine(FanController.Root,"SurfaceFan-tray-verification.txt");try{if(faulted||controller==null)throw new Exception("App initialization failed");Close();await Task.Delay(400);if(Visible||!tray.Visible||closing||!controller.Pulse())throw new Exception("Close-to-tray failed");OpenWindow();if(!Visible)throw new Exception("Tray reopen failed");WindowState=FormWindowState.Minimized;await Task.Delay(400);if(Visible||!tray.Visible)throw new Exception("Minimize-to-tray failed");using(var second=Process.Start(new ProcessStartInfo(Application.ExecutablePath){UseShellExecute=false,CreateNoWindow=true})){bool exited=await Task.Run(()=>second.WaitForExit(5000));if(!exited)throw new Exception("Second instance did not exit");}await Task.Delay(1500);if(!Visible||WindowState!=FormWindowState.Normal||!controller.Pulse())throw new Exception("Second launch did not reopen the live app");File.WriteAllText(report,"PASS: close/minimize keep tray and watchdog alive; reopen and second-launch focus work. No fan speed request changed by this UI test.");status.Text="트레이 숨김·다시 열기·중복 실행 확인 완료";}catch(Exception e){File.WriteAllText(report,"FAIL: "+e.Message);OpenWindow();status.Text="트레이 검사: "+e.Message;}}
    async Task LoadStartup(){startupBusy=true;try{autoStart.Checked=await Task.Run(()=>DesktopIntegration.IsAutoStartEnabled());trayStartup.Checked=autoStart.Checked;}catch(Exception e){FanController.Log("자동 시작 조회 실패: "+e.Message);}finally{startupBusy=false;autoStart.Enabled=true;}}
    async Task ConfigureStartup(bool wanted){if(startupBusy||closing)return;startupBusy=true;autoStart.Enabled=false;trayStartup.Enabled=false;try{await Task.Run(()=>DesktopIntegration.SetAutoStart(wanted));bool actual=await Task.Run(()=>DesktopIntegration.IsAutoStartEnabled());autoStart.Checked=actual;trayStartup.Checked=actual;status.Text=actual?"Windows 로그인 시 트레이에서 자동으로 실행합니다.":"자동 시작을 해제했습니다.";}catch(Exception e){MessageBox.Show(this,e.Message,"자동 시작 설정 실패");}finally{startupBusy=false;autoStart.Enabled=true;trayStartup.Enabled=true;}await LoadStartup();}
    async Task CheckUpdates(){if(updating||closing)return;updating=true;updates.Enabled=false;trayUpdate.Enabled=false;status.Text="GitHub 릴리스 확인 중…";try{var update=await DesktopIntegration.CheckForUpdatesAsync();var current=System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;if(update==null){status.Text="공개된 업데이트 정보를 찾지 못했습니다.";}else if(update.Version>current){status.Text="새 버전 v"+update.Version+"이 있습니다.";if(MessageBox.Show(this,"새 버전 v"+update.Version+"의 다운로드 페이지를 열까요?\n설치 전에는 트레이 메뉴의 '종료'로 앱을 닫아 주세요.","Surface Fan 업데이트",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)Process.Start(new ProcessStartInfo(update.Url){UseShellExecute=true});}else status.Text="현재 버전이 최신입니다.";}catch(Exception e){status.Text="업데이트 확인 실패: "+e.Message;}finally{updating=false;updates.Enabled=true;trayUpdate.Enabled=true;}}
    void Queue(bool stop){if(suppress||verifying||closing||faulted)return;edits++;forceStop|=stop;debounce.Stop();debounce.Start();}
    void Sync(Reading r){suppress=true;for(int i=0;i<2;i++){panels[i].AutoBox.Checked=r.Auto[i];panels[i].Slider.Value=r.Percent[i];panels[i].Preview();}suppress=false;Show(r);}
    void Show(Reading r){for(int i=0;i<2;i++)panels[i].Actual(r.Rpm[i]);temperature.Text=Double.IsNaN(r.Temperature)?"Surface 센서: 조회할 수 없음 · 팬 설정은 유지됩니다.":"Surface 센서 최고 "+r.Temperature.ToString("F1")+" °C (센서 "+r.TemperatureSensor+") · 참고용 / CPU 코어 온도 아님";temperatureTip.SetToolTip(temperature,r.TemperatureDetails??r.TemperatureError??"");}
    void SaveDiagnostics(){try{using(var dialog=new SaveFileDialog{Title="호환성 진단 정보 저장",Filter="Text file|*.txt",FileName="SurfaceFan-diagnostics.txt",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)})if(dialog.ShowDialog(this)==DialogResult.OK){File.WriteAllText(dialog.FileName,SurfaceFanDiagnostics.CreateReport(),Encoding.UTF8);status.Text="진단 정보를 저장했습니다. 파일 내용은 자동 전송되지 않습니다.";}}catch(Exception e){MessageBox.Show(this,e.Message,"저장 실패");}}
    async Task Initialize(){busy=true;try{controller=await Task.Run(()=>new FanController());await Task.Run(()=>controller.StartGuard());timer.Start();await Task.Run(()=>controller.Release());Sync(await Task.Run(()=>controller.Read()));
        if(verify)await Verify();else status.Text="연결됨 · 팬별로 조절할 수 있습니다.";
        foreach(var panel in panels)panel.Enabled=!faulted;autoAll.Enabled=!faulted;
    }catch(Exception e){Fault(e.Message);}finally{busy=false;}}
    async Task Apply(){if(controller==null||closing||faulted)return;busy=true;int version=edits;bool stop=forceStop;forceStop=false;
        bool[] modes={panels[0].AutoBox.Checked,panels[1].AutoBox.Checked};int[] values={panels[0].Slider.Value,panels[1].Slider.Value};
        Exception error=null;
        try{status.Text="요청 적용 중…";await Task.Run(()=>controller.Apply(modes,values,stop));Reading r=await Task.Run(()=>controller.Read());Show(r);if(version==edits)Sync(r);status.ForeColor=Color.DimGray;status.Text="요청 전송됨 · 실제 RPM을 확인하세요. 반영에는 수 초 걸립니다.";FanController.Log("Surface 센서 최고="+r.Temperature.ToString("F1")+" °C, 센서="+r.TemperatureSensor);}
        catch(Exception e){error=e;status.Text=e.Message;status.ForeColor=Color.Firebrick;FanController.Log("적용 오류: "+e.Message);}
        if(error!=null)try{Reading r=await Task.Run(()=>controller.Read());if(version==edits)Sync(r);}catch{Fault("통신 오류가 발생했습니다. 앱을 다시 실행해 주세요.");}
        busy=false;
    }
    async Task Poll(){busy=true;try{Show(await Task.Run(()=>controller.Read()));}catch(Exception e){Fault(e.Message);}finally{busy=false;}}
    async void Fault(string message){faulted=true;debounce.Stop();foreach(var panel in panels)panel.Enabled=false;autoAll.Enabled=false;status.Text=message;temperature.Text="제어 연결을 사용할 수 없습니다. 호환성 확인용 진단 정보를 저장할 수 있습니다.";status.ForeColor=Color.Firebrick;FanController.Log("오류: "+message);if(controller!=null)try{await Task.Run(()=>controller.Release());}catch{}}
    internal static bool GoalObserved(int stage,Reading r){bool low=r.Rpm[0]>0&&r.Rpm[0]<2900,second=r.Rpm[1]>=3100&&r.Rpm[1]<=3500;return stage==0?low:stage==1?low&&second:stage==2&&r.Rpm[0]==0&&second;}
    async Task Verify(){verifying=true;string path=Path.Combine(FanController.Root,"SurfaceFan-independent-verification.txt");
        Action<string> log=delegate(string line){File.AppendAllText(path,DateTimeOffset.Now.ToString("o")+" "+line+Environment.NewLine,Encoding.UTF8);};
        Exception failure=null;int achieved=0;try{
            string[] labels={"FAN1_LOW_FAN2_AUTO","FAN1_LOW_FAN2_30","FAN1_STOP_FAN2_30"};
            bool[][] modes={new bool[]{false,true},new bool[]{false,false},new bool[]{false,false}};
            int[][] values={new int[]{15,18},new int[]{15,30},new int[]{0,30}};
            for(int stage=0;stage<3;stage++){
                status.Text="팬별 동작 검증 중: "+labels[stage];log("BEGIN "+labels[stage]);
                await Task.Run(()=>controller.Apply(modes[stage],values[stage],stage==2));
                int consecutive=0;for(int i=0;i<(stage==2?12:15);i++){await Task.Delay(1000);Reading r=await Task.Run(()=>controller.Read());Sync(r);log(labels[stage]+" fan1="+r.Rpm[0]+" fan2="+r.Rpm[1]+" maxTemp="+r.Temperature.ToString("F1"));consecutive=GoalObserved(stage,r)?consecutive+1:0;}
                bool observed=consecutive>=3;if(observed)achieved++;log("RESULT "+labels[stage]+" "+(observed?"OBSERVED":"NOT_OBSERVED")+" (last 3 samples)");
            }
        }catch(Exception e){failure=e;log("ERROR "+e.Message);}
        await Task.Run(()=>controller.Release());Sync(await Task.Run(()=>controller.Read()));log("END normal state, both automatic");verifying=false;
        if(failure!=null)throw failure;status.Text="팬별 시험 종료 · 목표 관측 "+achieved+"/3 · 둘 다 자동 상태입니다.";
    }
    async void OnClosing(object sender,FormClosingEventArgs e){if(canClose)return;e.Cancel=true;if(!exitRequested&&e.CloseReason==CloseReason.UserClosing){Hide();if(!trayNoticeShown){trayNoticeShown=true;tray.ShowBalloonTip(2500,"Surface Fan","트레이에서 계속 실행 중입니다. 완전히 닫으려면 트레이 메뉴의 '종료'를 선택하세요.",ToolTipIcon.Info);}return;}if(closing)return;if(busy||verifying||startupBusy||updating){exitRequested=false;OpenWindow();status.Text="현재 요청이 끝난 뒤 종료해 주세요.";return;}closing=true;timer.Stop();debounce.Stop();foreach(var p in panels)p.Enabled=false;autoAll.Enabled=false;status.Text="정상 팬 상태와 자동 제어로 복귀 중…";try{if(controller!=null)await Task.Run(()=>controller.Dispose());}catch(Exception ex){MessageBox.Show(ex.Message,"복귀 확인 필요");}canClose=true;Close();}
}
internal static class Program {
    [STAThread] static void Main(string[] args){
        if(args.Length==2&&args[0]=="--watchdog"){try{FanController.Watchdog(args[1]);}catch(Exception e){FanController.Log("감시 오류: "+e);}return;}
        if(args.Length==2&&args[0]=="--self-test"){
            string result=FanProtocol.SelfTest();if(FanController.ToRpm(0)!=0||FanController.ToRpm(15)!=1650||FanController.ToRpm(100)!=11000)throw new Exception("Mapping failed");
            if(BitConverter.ToString(FanProtocol.MinimumRequest(1,1500))!="05-01-01-00-0B-02-00-DC-05")throw new Exception("Low RPM packet failed");
            if(BitConverter.ToString(FanProtocol.StateRequest(2))!="05-01-01-00-0F-01-00-02")throw new Exception("State packet failed");
            if(BitConverter.ToString(FanProtocol.StateRequest(1))!="05-01-01-00-0F-01-00-01")throw new Exception("Restore packet failed");
            int failures=0;try{FanProtocol.MinimumRequest(1,-1);}catch(ArgumentException){failures++;}try{FanProtocol.MinimumRequest(1,11001);}catch(ArgumentException){failures++;}try{FanProtocol.StateRequest(0);}catch(ArgumentException){failures++;}try{FanProtocol.ThermalRequest(3,0);}catch(ArgumentException){failures++;}if(failures!=4)throw new Exception("Allowlist failed");
            var sample=new Reading{Rpm=new int[]{3000,3300}};for(int stage=0;stage<3;stage++)if(ControlForm.GoalObserved(stage,sample))throw new Exception("False-positive hardware verification");
            sample.Rpm[0]=1900;if(!ControlForm.GoalObserved(0,sample)||!ControlForm.GoalObserved(1,sample)||ControlForm.GoalObserved(2,sample))throw new Exception("Low-speed verification failed");
            sample.Rpm[0]=0;if(ControlForm.GoalObserved(0,sample)||!ControlForm.GoalObserved(2,sample))throw new Exception("Stop verification failed");
            File.WriteAllText(args[1],result+" PASS: temperature parser, independent requests, 0..100 mapping, low RPM payload, state/restore payloads, invalid commands rejected, observed-RPM verification rejects unmet goals. No device calls. "+DesktopIntegration.SelfTest());return;
        }
        if(!DeviceGate.IsAdmin){MessageBox.Show("관리자 권한으로 실행해 주세요.");return;}
        bool created;using(var mutex=new Mutex(true,"Local\\SurfaceFanControl-Session",out created)){if(!created){try{using(var signal=EventWaitHandle.OpenExisting("Local\\SurfaceFanControl-ShowWindow"))signal.Set();}catch{MessageBox.Show("Surface Fan이 이미 실행 중입니다.");}return;}using(var showSignal=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\SurfaceFanControl-ShowWindow")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new ControlForm(args.Length==1&&args[0]=="--verify-independent",args.Length==1&&args[0]=="--background",showSignal));}}
    }
}
