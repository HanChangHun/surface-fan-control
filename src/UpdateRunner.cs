using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal static class UpdateRunner {
    internal static string Quote(string value){if(value==null||value.IndexOf('"')>=0||value.IndexOf('\r')>=0||value.IndexOf('\n')>=0)throw new ArgumentException("Invalid path");return "\""+value+"\"";}
    [STAThread] static void Main(string[] args){
        string directory=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),executable=null;
        bool committed=false,installerFinished=false;
        try{
            int parentId,guardId;Guid token;
            if(args.Length!=6||args[0]!="--install"||!Int32.TryParse(args[1],out parentId)||!Int32.TryParse(args[2],out guardId)||!Guid.TryParseExact(args[3],"N",out token))throw new ArgumentException("Invalid update handoff");
            Version approvedVersion=Version.Parse(args[5]);
            executable=Path.GetFullPath(args[4]);
            if(Path.GetFileName(executable)!="SurfaceFanControl.exe"||!File.Exists(executable)||!File.Exists(Path.Combine(Path.GetDirectoryName(executable),"unins000.exe")))throw new InvalidOperationException("설치된 Surface Fan을 확인하지 못했습니다.");
            string prefix="Local\\SurfaceFan.Update."+token.ToString("N");
            using(var parent=Process.GetProcessById(parentId))
            using(var ready=EventWaitHandle.OpenExisting(prefix+".ready"))
            using(var commit=EventWaitHandle.OpenExisting(prefix+".commit"))
            using(var cancel=EventWaitHandle.OpenExisting(prefix+".cancel")){
                if(!String.Equals(parent.MainModule.FileName,executable,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("업데이트를 요청한 앱을 확인하지 못했습니다.");
                Process guard=null;
                try{
                    if(guardId>0){guard=Process.GetProcessById(guardId);if(!String.Equals(guard.MainModule.FileName,executable,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("팬 복귀 감시를 확인하지 못했습니다.");}
                    var update=AppUpdate.ReadStagedUpdate(directory);
                    if(update.Version!=approvedVersion)throw new InvalidOperationException("선택한 업데이트 버전과 설치 파일이 다릅니다.");
                    var current=Version.Parse(FileVersionInfo.GetVersionInfo(executable).FileVersion);
                    if(update.Version<=new Version(current.Major,current.Minor,current.Build))throw new InvalidOperationException("이전 버전으로 업데이트할 수 없습니다.");
                    using(var lockedInstaller=AppUpdate.OpenVerifiedInstaller(directory,approvedVersion)){
                        ready.Set();
                        if(WaitHandle.WaitAny(new WaitHandle[]{commit,cancel},120000)!=0)return;
                        committed=true;
                        if(!parent.WaitForExit(30000)||(guard!=null&&!guard.WaitForExit(30000)))throw new InvalidOperationException("앱 종료가 완료되지 않아 설치를 시작하지 않았습니다.");
                        string installDirectory=Path.GetDirectoryName(executable);
                        var start=new ProcessStartInfo(lockedInstaller.Name,"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTEXITCODE=3010 /SP- /LANG=korean /DIR="+Quote(installDirectory)){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=directory};
                        using(var setup=Process.Start(start)){
                            if(!setup.WaitForExit(180000))throw new TimeoutException("설치가 진행 중입니다. 완료된 뒤 Surface Fan을 다시 열어 주세요.");
                            installerFinished=true;
                            if(setup.ExitCode!=0)throw new InvalidOperationException(setup.ExitCode==3010?"업데이트를 마치려면 Windows를 다시 시작해 주세요.":"업데이트 설치 실패 ("+setup.ExitCode+")");
                        }
                        var installed=Version.Parse(FileVersionInfo.GetVersionInfo(executable).FileVersion);
                        if(new Version(installed.Major,installed.Minor,installed.Build)!=update.Version)throw new InvalidOperationException("설치된 버전을 확인하지 못했습니다.");
                    }
                    Process.Start(new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)});
                    File.WriteAllText(Path.Combine(directory,"result.txt"),"Installed "+update.Version+" and restarted Surface Fan.");
                }finally{if(guard!=null)guard.Dispose();}
            }
        }catch(Exception e){
            try{File.WriteAllText(Path.Combine(directory,"result.txt"),"FAILED: "+e.Message);}catch{}
            if(committed&&installerFinished&&executable!=null&&File.Exists(executable))try{Process.Start(new ProcessStartInfo(executable){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(executable)});}catch{}
            MessageBox.Show(e.Message+(committed?"\n팬 요청은 자동 제어로 해제된 상태입니다.":""),"Surface Fan 업데이트",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }
}
