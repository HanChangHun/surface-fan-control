using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class ControlForm {
    async Task<bool> BeginUpdateInstallAsync(string directory,Version version){
        if(closing||verifying||startupBusy)throw new InvalidOperationException("현재 작업이 끝난 뒤 다시 시도해 주세요.");
        string executable=Application.ExecutablePath;
        if(!File.Exists(Path.Combine(Path.GetDirectoryName(executable),"unins000.exe")))throw new InvalidOperationException("앱 내 업데이트는 설치형 Surface Fan에서 사용할 수 있습니다.");
        string helperSource=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SurfaceFanUpdater.exe");
        using(var verified=AppUpdate.OpenVerifiedInstaller(directory,version)){}
        string helperPath=Path.Combine(directory,"SurfaceFanUpdater.exe");File.Copy(helperSource,helperPath,true);
        string key=Guid.NewGuid().ToString("N"),prefix="Local\\SurfaceFan.Update."+key;
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".ready"))
        using(var commit=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".commit"))
        using(var cancel=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+".cancel")){
            Process helper=null;bool transferred=false;
            try{
                string args="--install "+Process.GetCurrentProcess().Id+" "+(controller==null?0:controller.GuardProcessId)+" "+key+" \""+executable+"\" "+version.ToString(3);
                helper=Process.Start(new ProcessStartInfo(helperPath,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=directory});
                if(!await Task.Run(()=>ready.WaitOne(15000))||helper.HasExited)throw new InvalidOperationException("업데이트 설치를 준비하지 못했습니다. 다시 시도해 주세요.");
                // Finish any in-flight fan request before restoring automatic control.
                debounce.Stop();foreach(var panel in panels)panel.Enabled=false;autoAll.Enabled=transitionItem.Enabled=false;
                var wait=Stopwatch.StartNew();while(busy){if(wait.ElapsedMilliseconds>20000)throw new TimeoutException("팬 요청이 끝나지 않아 업데이트를 보류했습니다.");await Task.Delay(100);}
                closing=true;timer.Stop();
                if(controller!=null){await Task.Run(()=>controller.Dispose());controller=null;}
                commit.Set();transferred=true;canClose=true;Close();return true;
            }finally{
                if(!transferred){cancel.Set();if(!closing){foreach(var panel in panels)panel.Enabled=!faulted;autoAll.Enabled=transitionItem.Enabled=!faulted;}else{controller=null;faulted=true;closing=false;status.Text="팬 복귀 상태를 확인한 뒤 앱을 다시 실행해 주세요.";}}
                if(helper!=null)helper.Dispose();
            }
        }
    }
}
