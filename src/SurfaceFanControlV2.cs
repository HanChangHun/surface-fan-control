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
    int[] Speeds(){return new int[]{FanProtocol.ParseRpm(FanProtocol.Query(device,1,1)),FanProtocol.ParseRpm(FanProtocol.Query(device,1,2))};}
    internal void Apply(bool[] modes,int[] values,bool forceStop){lock(sync){
        if(modes.Length!=2||values.Length!=2)throw new ArgumentException("Two fans required");for(int i=0;i<2;i++)ToRpm(values[i]);
        if(!Pulse())throw new Exception("복귀 감시가 종료됐습니다. 앱을 다시 실행해 주세요.");
        try{
            FanRequestWriter.Apply(modes,values,automatic,percent,forceStop,delegate{
                Log("사용자가 요청한 두 팬 정지 시도 시작");arm.Set();
                try{FanProtocol.SetMinimum(device,1,0);FanProtocol.SetMinimum(device,2,0);FanProtocol.SetState(device,2);Thread.Sleep(1000);}
                finally{Normal();disarm.Set();}
            },delegate(byte fan,int rpm){FanProtocol.SetMinimum(device,fan,rpm);});
            Array.Copy(modes,automatic,2);Array.Copy(values,percent,2);
            Log("최소 요청 전송: 팬1="+(modes[0]?"자동":ToRpm(values[0])+" RPM")+", 팬2="+(modes[1]?"자동":ToRpm(values[1])+" RPM"));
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

internal sealed class ControlForm : Form {
    readonly FanPanel[] panels={new FanPanel(1),new FanPanel(2)};readonly Label status=new CompactStatus(),temperature=new Label();readonly Button autoAll=new UiButton(),diagnostics=new Button(),updates=new Button(),exitButton=new Button();readonly UiButton settingsButton=new UiButton{Glyph=UiGlyph.Settings};readonly CheckBox autoStart=new CheckBox();readonly ToolTip temperatureTip=new ToolTip();
    readonly NotifyIcon tray=new NotifyIcon();readonly ContextMenuStrip trayMenu=new ContextMenuStrip(),settingsMenu=new ContextMenuStrip();readonly ToolStripMenuItem trayStartup=new ToolStripMenuItem("로그인 시 실행"),trayUpdate=new ToolStripMenuItem("업데이트 확인"),transitionItem=new ToolStripMenuItem("두 팬 정지 시도 · 실험");readonly EventWaitHandle showWindow;readonly bool startHidden,previewMode;
    readonly FanFeedback[] feedback={new FanFeedback(),new FanFeedback()};readonly string[] lastObservation={"",""};readonly Stopwatch observations=Stopwatch.StartNew();Reading evaluatedReading;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer(),debounce=new System.Windows.Forms.Timer();
    FanController controller;Reading lastReading;bool busy,verifying,closing,canClose,suppress,forceStop,faulted,exitRequested,startupBusy,updating,trayNoticeShown;int edits;readonly bool verify;
    internal ControlForm(bool test,bool background,EventWaitHandle showSignal,bool designPreview=false){
        SuspendLayout();
        verify=test;startHidden=background;showWindow=showSignal;previewMode=designPreview;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        Text=designPreview?"Surface Fan · Design preview":"Surface Fan";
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
            panels[i].Slider.ValueChanged+=delegate{panels[fan].Preview();Queue(false);};
            panels[i].AutoBox.CheckedChanged+=delegate{panels[fan].Preview();Queue(false);};
            panels[i].Slider.DragCompleted+=delegate{if(!suppress)Queue(false);};
        }
        autoAll.Text="모두 자동";autoAll.BackColor=UiPalette.Window;autoAll.SetBounds(24,360,104,34);autoAll.Enabled=false;Controls.Add(autoAll);
        status.Text="연결 중…";status.SetBounds(146,366,454,24);status.ForeColor=UiPalette.Muted;Controls.Add(status);
        autoAll.Click+=delegate{suppress=true;foreach(var panel in panels){panel.AutoBox.Checked=true;panel.Preview();}suppress=false;Queue(false);};
        diagnostics.Click+=delegate{SaveDiagnostics();};updates.Click+=async delegate{await CheckUpdates();};exitButton.Click+=delegate{ExitApp();};
        autoStart.Enabled=false;autoStart.CheckedChanged+=async delegate{if(!startupBusy)await ConfigureStartup(autoStart.Checked);};
        foreach(var menu in new[]{trayMenu,settingsMenu}){menu.Renderer=new DarkMenuRenderer();menu.BackColor=UiPalette.Card;menu.ForeColor=UiPalette.Text;menu.Font=new Font("Segoe UI",9.5f);menu.Padding=new Padding(4);menu.ShowImageMargin=false;menu.ShowCheckMargin=true;}
        trayMenu.Items.Add("열기",null,delegate{OpenWindow();});trayMenu.Items.Add("모두 자동",null,delegate{autoAll.PerformClick();});trayMenu.Items.Add(new ToolStripSeparator());trayMenu.Items.Add("종료",null,delegate{ExitApp();});
        settingsMenu.Items.Add(trayStartup);settingsMenu.Items.Add(trayUpdate);
        var advanced=new ToolStripMenuItem("고급");advanced.DropDownItems.Add(transitionItem);advanced.DropDownItems.Add("진단 저장…",null,delegate{SaveDiagnostics();});settingsMenu.Items.Add(advanced);
        settingsMenu.Items.Add(new ToolStripSeparator());settingsMenu.Items.Add("종료",null,delegate{ExitApp();});
        foreach(var menu in new[]{trayMenu,settingsMenu})foreach(ToolStripItem item in menu.Items)if(!(item is ToolStripSeparator))item.Padding=new Padding(8,5,8,5);
        transitionItem.Enabled=false;transitionItem.ToolTipText="두 팬을 잠시 정지 상태로 전환한 뒤 현재 요청을 복원합니다. 정지 유지는 보장되지 않습니다.";settingsMenu.ShowItemToolTips=true;transitionItem.Click+=delegate{Queue(true);};
        temperatureTip.SetToolTip(autoAll,"두 팬의 최소 RPM 요청을 해제합니다.");
        settingsButton.Click+=delegate{settingsMenu.Show(settingsButton,new Point(settingsButton.Width,settingsButton.Height),ToolStripDropDownDirection.BelowLeft);};
        trayStartup.Click+=async delegate{await ConfigureStartup(!autoStart.Checked);};trayUpdate.Click+=async delegate{await CheckUpdates();};
        FormClosed+=delegate{tray.Visible=false;tray.Dispose();trayMenu.Dispose();settingsMenu.Dispose();temperatureTip.Dispose();timer.Dispose();debounce.Dispose();mark.Image.Dispose();};
        ResumeLayout(false);PerformAutoScale();
        if(designPreview){suppress=true;panels[0].Enabled=panels[1].Enabled=autoAll.Enabled=true;panels[0].AutoBox.Checked=true;panels[1].AutoBox.Checked=false;panels[1].Slider.Value=15;panels[0].Actual(4048,"",false);panels[1].Actual(3000,"요청보다 높음",false);panels[0].Preview();panels[1].Preview();temperature.Text="51.9 °C";status.Text="";suppress=false;return;}
        tray.Icon=Icon;tray.Text="Surface Fan";tray.ContextMenuStrip=trayMenu;tray.DoubleClick+=delegate{OpenWindow();};tray.Visible=true;
        if(startHidden){WindowState=FormWindowState.Minimized;ShowInTaskbar=false;}
        Resize+=delegate{if(WindowState==FormWindowState.Minimized&&!closing)Hide();};
        debounce.Interval=400;debounce.Tick+=async delegate{debounce.Stop();if(busy||panels[0].Slider.IsDragging||panels[1].Slider.IsDragging){debounce.Start();return;}await Apply();};
        timer.Interval=1000;timer.Tick+=async delegate{if(showWindow.WaitOne(0))OpenWindow();if(controller==null||closing)return;if(!controller.Pulse()){if(!faulted)Fault("복귀 감시가 종료됐습니다. 앱을 다시 실행해 주세요.");return;}if(!busy&&!verifying&&!faulted)await Poll();};timer.Start();
        Shown+=async delegate{if(startHidden)Hide();await LoadStartup();await Initialize();if(Array.IndexOf(Environment.GetCommandLineArgs(),"--verify-tray")>=0)await VerifyTray();};FormClosing+=OnClosing;
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);WindowChrome.Apply(Handle);}
    void OpenWindow(){if(closing)return;ShowInTaskbar=true;Show();WindowState=FormWindowState.Normal;Activate();}
    void ExitApp(){exitRequested=true;Close();}
    async Task VerifyTray(){string report=Path.Combine(FanController.Root,"SurfaceFan-tray-verification.txt");try{if(faulted||controller==null)throw new Exception("App initialization failed");Close();await Task.Delay(400);if(Visible||!tray.Visible||closing||!controller.Pulse())throw new Exception("Close-to-tray failed");OpenWindow();if(!Visible)throw new Exception("Tray reopen failed");WindowState=FormWindowState.Minimized;await Task.Delay(400);if(Visible||!tray.Visible)throw new Exception("Minimize-to-tray failed");using(var second=Process.Start(new ProcessStartInfo(Application.ExecutablePath){UseShellExecute=false,CreateNoWindow=true})){bool exited=await Task.Run(()=>second.WaitForExit(5000));if(!exited)throw new Exception("Second instance did not exit");}await Task.Delay(1500);if(!Visible||WindowState!=FormWindowState.Normal||!controller.Pulse())throw new Exception("Second launch did not reopen the live app");File.WriteAllText(report,"PASS: close/minimize keep tray and watchdog alive; reopen and second-launch focus work. No fan speed request changed by this UI test.");status.Text="트레이 숨김·다시 열기·중복 실행 확인 완료";}catch(Exception e){File.WriteAllText(report,"FAIL: "+e.Message);OpenWindow();status.Text="트레이 검사: "+e.Message;}}
    async Task LoadStartup(){startupBusy=true;try{autoStart.Checked=await Task.Run(()=>DesktopIntegration.IsAutoStartEnabled());trayStartup.Checked=autoStart.Checked;}catch(Exception e){FanController.Log("자동 시작 조회 실패: "+e.Message);}finally{startupBusy=false;autoStart.Enabled=true;}}
    async Task ConfigureStartup(bool wanted){if(startupBusy||closing)return;startupBusy=true;autoStart.Enabled=false;trayStartup.Enabled=false;try{await Task.Run(()=>DesktopIntegration.SetAutoStart(wanted));bool actual=await Task.Run(()=>DesktopIntegration.IsAutoStartEnabled());autoStart.Checked=actual;trayStartup.Checked=actual;status.Text=actual?"Windows 로그인 시 트레이에서 자동으로 실행합니다.":"자동 시작을 해제했습니다.";}catch(Exception e){MessageBox.Show(this,e.Message,"자동 시작 설정 실패");}finally{startupBusy=false;autoStart.Enabled=true;trayStartup.Enabled=true;}await LoadStartup();}
    async Task CheckUpdates(){if(updating||closing)return;updating=true;updates.Enabled=false;trayUpdate.Enabled=false;status.Text="GitHub 릴리스 확인 중…";try{var update=await DesktopIntegration.CheckForUpdatesAsync();var current=System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;if(update==null){status.Text="공개된 업데이트 정보를 찾지 못했습니다.";}else if(update.Version>current){status.Text="새 버전 v"+update.Version+"이 있습니다.";if(MessageBox.Show(this,"새 버전 v"+update.Version+"의 다운로드 페이지를 열까요?\n설치 전에는 트레이 메뉴의 '종료'로 앱을 닫아 주세요.","Surface Fan 업데이트",MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes)Process.Start(new ProcessStartInfo(update.Url){UseShellExecute=true});}else status.Text="현재 버전이 최신입니다.";}catch(Exception e){status.Text="업데이트 확인 실패: "+e.Message;}finally{updating=false;updates.Enabled=true;trayUpdate.Enabled=true;}}
    void Queue(bool stop){if(previewMode||suppress||verifying||closing||faulted)return;edits++;forceStop|=stop;debounce.Stop();debounce.Start();if(lastReading!=null)Show(lastReading);}
    void Sync(Reading r){suppress=true;for(int i=0;i<2;i++){panels[i].AutoBox.Checked=r.Auto[i];panels[i].Slider.Value=r.Percent[i];panels[i].Preview();}suppress=false;Show(r);}
    void Show(Reading r){
        lastReading=r;
        for(int i=0;i<2;i++){
            if(!Object.ReferenceEquals(evaluatedReading,r))feedback[i].Observe(r.Auto[i],r.Percent[i],r.Rpm[i],observations.Elapsed.TotalSeconds);
            bool pending=panels[i].AutoBox.Checked!=r.Auto[i]||(!r.Auto[i]&&panels[i].Slider.Value!=r.Percent[i]);
            string observation=pending?"전송 대기":feedback[i].Text;
            panels[i].Actual(r.Rpm[i],observation,!pending&&feedback[i].Attention);
            if(!pending&&lastObservation[i]!=observation){lastObservation[i]=observation;FanController.Log("팬"+(i+1)+" 관측: "+(r.Auto[i]?"자동":FanController.ToRpm(r.Percent[i])+" RPM 최소 요청")+", 실제="+r.Rpm[i]+" RPM, "+observation);}
        }
        evaluatedReading=r;temperature.Text=Double.IsNaN(r.Temperature)?"— °C":r.Temperature.ToString("F1")+" °C";temperatureTip.SetToolTip(temperature,"Surface 센서 최고 온도 · CPU 코어 온도 아님\n"+(r.TemperatureDetails??r.TemperatureError??""));
    }
    void SaveDiagnostics(){try{using(var dialog=new SaveFileDialog{Title="호환성 진단 정보 저장",Filter="Text file|*.txt",FileName="SurfaceFan-diagnostics.txt",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)})if(dialog.ShowDialog(this)==DialogResult.OK){File.WriteAllText(dialog.FileName,SurfaceFanDiagnostics.CreateReport(),Encoding.UTF8);status.Text="진단 정보를 저장했습니다. 파일 내용은 자동 전송되지 않습니다.";}}catch(Exception e){MessageBox.Show(this,e.Message,"저장 실패");}}
    async Task Initialize(){busy=true;try{controller=await Task.Run(()=>new FanController());await Task.Run(()=>controller.StartGuard());timer.Start();await Task.Run(()=>controller.Release());Sync(await Task.Run(()=>controller.Read()));
        if(verify)await Verify();else status.Text="";
        foreach(var panel in panels)panel.Enabled=!faulted;autoAll.Enabled=transitionItem.Enabled=!faulted;
    }catch(Exception e){Fault(e.Message);}finally{busy=false;}}
    async Task Apply(){if(controller==null||closing||faulted)return;busy=true;int version=edits;bool stop=forceStop;forceStop=false;
        bool[] modes={panels[0].AutoBox.Checked,panels[1].AutoBox.Checked};int[] values={panels[0].Slider.Value,panels[1].Slider.Value};
        Exception error=null;
        try{transitionItem.Enabled=false;status.Text=stop?"두 팬 정지 시도 중…":"전송 중…";await Task.Run(()=>controller.Apply(modes,values,stop));if(stop)foreach(var item in feedback)item.Reset();Reading r=await Task.Run(()=>controller.Read());if(!faulted){Show(r);if(version==edits)Sync(r);status.ForeColor=UiPalette.Muted;status.Text="";}FanController.Log("Surface 센서 최고="+r.Temperature.ToString("F1")+" °C, 센서="+r.TemperatureSensor);}
        catch(Exception e){error=e;if(!faulted){status.Text=e.Message;status.ForeColor=Color.FromArgb(255,151,135);}FanController.Log("적용 오류: "+e.Message);}
        if(error!=null)try{Reading r=await Task.Run(()=>controller.Read());if(version==edits)Sync(r);}catch{Fault("통신 오류가 발생했습니다. 앱을 다시 실행해 주세요.");}
        busy=false;transitionItem.Enabled=!faulted;
    }
    async Task Poll(){busy=true;try{Show(await Task.Run(()=>controller.Read()));}catch(Exception e){Fault(e.Message);}finally{busy=false;}}
    async void Fault(string message){faulted=true;debounce.Stop();foreach(var panel in panels)panel.Enabled=false;autoAll.Enabled=transitionItem.Enabled=false;status.Text=message;temperature.Text="— °C";status.ForeColor=Color.FromArgb(255,151,135);FanController.Log("오류: "+message);if(controller!=null)try{await Task.Run(()=>controller.Release());}catch{}}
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
        if(args.Length==2&&args[0]=="--render-preview"){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var form=new ControlForm(false,false,null,true)){
                form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-5000,-5000);form.Show();Application.DoEvents();
                var layout=new StringBuilder();foreach(Control control in form.Controls)layout.AppendLine(control.GetType().Name+" | "+control.Text+" | "+control.Bounds+" | "+control.Visible+" | "+control.ForeColor);File.WriteAllText(args[1]+".layout.txt",layout.ToString());
                using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));bitmap.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);}form.Close();
            }return;
        }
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
            File.WriteAllText(args[1],result+" PASS: temperature parser, independent requests, 0..100 mapping, low RPM payload, state/restore payloads, invalid commands rejected, observed-RPM verification rejects unmet goals. No device calls. "+DesktopIntegration.SelfTest()+" "+FanFeedback.SelfTest());return;
        }
        if(!DeviceGate.IsAdmin){MessageBox.Show("관리자 권한으로 실행해 주세요.");return;}
        bool created;using(var mutex=new Mutex(true,"Local\\SurfaceFanControl-Session",out created)){if(!created){try{using(var signal=EventWaitHandle.OpenExisting("Local\\SurfaceFanControl-ShowWindow"))signal.Set();}catch{MessageBox.Show("Surface Fan이 이미 실행 중입니다.");}return;}using(var showSignal=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\SurfaceFanControl-ShowWindow")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new ControlForm(args.Length==1&&args[0]=="--verify-independent",args.Length==1&&args[0]=="--background",showSignal));}}
    }
}
