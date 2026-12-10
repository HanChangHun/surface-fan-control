// Surface Laptop Studio 2 transport, pinned to the locally verified driver.
// GET: FAN 01,03,06,10; thermal 01,04 (read only).
// SET: FAN 0B per-fan minimum; FAN 0F global state 2 pulse followed by state 1.
// No PWM, thermal writes, power-setting commands, or external driver installation.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal static class DeviceGate {
    const string DriverHash="A9FB214F925EBCFEFD4119D0B31741AB7B04EAE312E99D100891AF508D8A6D11";
    static readonly Guid SurfaceHubInterface = new Guid("99bbc337-05d6-4819-b648-39589febb93e");
    [StructLayout(LayoutKind.Sequential)] struct InterfaceData {
        public uint Size; public Guid ClassGuid; public uint Flags; public IntPtr Reserved;
    }
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError=true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref InterfaceData data);
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, uint size, out uint required, IntPtr info);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    internal static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    public static bool IsAdmin { get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } }

    internal static List<string> Interfaces() {
        Guid guid=SurfaceHubInterface;
        IntPtr set=SetupDiGetClassDevs(ref guid,IntPtr.Zero,IntPtr.Zero,0x12);
        if(set==new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        var result=new List<string>();
        try {
            for(uint i=0;;i++) {
                var data=new InterfaceData(); data.Size=(uint)Marshal.SizeOf(typeof(InterfaceData));
                if(!SetupDiEnumDeviceInterfaces(set,IntPtr.Zero,ref guid,i,ref data)) {
                    int error=Marshal.GetLastWin32Error();
                    if(error==259) break;
                    throw new Win32Exception(error);
                }
                uint needed;
                SetupDiGetDeviceInterfaceDetail(set,ref data,IntPtr.Zero,0,out needed,IntPtr.Zero);
                if(needed<6 || needed>65536) throw new InvalidOperationException("Unexpected interface detail size.");
                IntPtr buffer=Marshal.AllocHGlobal((int)needed);
                try {
                    Marshal.WriteInt32(buffer,IntPtr.Size==8?8:6);
                    if(!SetupDiGetDeviceInterfaceDetail(set,ref data,buffer,needed,out needed,IntPtr.Zero))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    result.Add(Marshal.PtrToStringUni(IntPtr.Add(buffer,4)));
                } finally { Marshal.FreeHGlobal(buffer); }
            }
        } finally { SetupDiDestroyDeviceInfoList(set); }
        return result;
    }

    internal static bool VerifiedDriver(StringBuilder sb) {
        using(var q=new ManagementObjectSearcher("SELECT PathName FROM Win32_SystemDriver WHERE Name='SurfaceSerialHubDriver'"))
        using(var rows=q.Get()) foreach(ManagementObject row in rows) {
            string path=Convert.ToString(row["PathName"]).Trim('"'); row.Dispose();
            using(var file=File.OpenRead(path)) using(var sha=SHA256.Create()) {
                string hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
                sb.AppendLine("드라이버: "+FileVersionInfo.GetVersionInfo(path).FileVersion);
                sb.AppendLine("드라이버 SHA256: "+hash);
                return hash==DriverHash;
            }
        }
        return false;
    }

}
internal static class FanProtocol {
    internal sealed class TemperatureSnapshot {
        internal double Maximum;internal byte Sensor;internal string Details;
    }
    // Derived from the installed, hash-pinned SurfaceSerialHubDriver.sys:
    // 140005b8a/140005eb1 dispatch; 140005f07 validates a 7-byte header.
    // 140009794..14000997e maps tc, tid, iid, response mode, cid, LE length.
    // 140007114..14000713e and 14000779a return only the matched response payload.
    const uint SendCommand=0x04001c48;
    static bool poisoned;
    static readonly List<Operation> retained=new List<Operation>();
    [StructLayout(LayoutKind.Sequential)] struct Overlapped {
        public UIntPtr Internal,InternalHigh; public uint Offset,OffsetHigh; public IntPtr Event;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,IntPtr input,uint inputSize,IntPtr output,uint outputSize,out uint returned,IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetOverlappedResult(SafeFileHandle h,IntPtr overlapped,out uint count,bool wait);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CancelIoEx(SafeFileHandle h,IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern IntPtr CreateEvent(IntPtr security,bool manualReset,bool initial,string name);
    [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr h,uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    sealed class Operation : IDisposable {
        public IntPtr Input,Output,Native,Event;
        public Operation(byte[] request) {
            try {
                Event=CreateEvent(IntPtr.Zero,true,false,null);
                if(Event==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                Input=Marshal.AllocHGlobal(request.Length);Marshal.Copy(request,0,Input,request.Length);
                Output=Marshal.AllocHGlobal(512);Marshal.Copy(new byte[512],0,Output,512);
                Native=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Overlapped)));
                Marshal.StructureToPtr(new Overlapped{Event=Event},Native,false);
            } catch {Dispose();throw;}
        }
        public void Dispose() {
            if(Native!=IntPtr.Zero)Marshal.FreeHGlobal(Native);
            if(Input!=IntPtr.Zero)Marshal.FreeHGlobal(Input);
            if(Output!=IntPtr.Zero)Marshal.FreeHGlobal(Output);
            if(Event!=IntPtr.Zero)CloseHandle(Event);
            Native=Input=Output=Event=IntPtr.Zero;
        }
    }
    internal static byte[] Request(byte command,byte instance) {
        if(!((command==3 && instance==0)||((command==1 || command==6 || command==16) && instance>=1 && instance<=2)))
            throw new ArgumentException("허용되지 않은 명령입니다. 허용된 FAN 조회만 지원합니다.");
        return new byte[]{5,1,instance,1,command,0,0};
    }
    internal static int ParseCount(byte[] data) {
        if(data.Length!=1 || data[0]<1 || data[0]>2)throw new InvalidDataException("팬 개수 응답 형식/범위가 예상과 다릅니다.");
        return data[0];
    }
    internal static int ParseRpm(byte[] data) {
        if(data.Length!=2)throw new InvalidDataException("RPM 응답 길이가 2바이트가 아닙니다.");
        int rpm=data[0]|data[1]<<8;
        if(rpm>30000)throw new InvalidDataException("RPM 응답이 예상 범위를 벗어납니다.");
        return rpm;
    }
    internal static byte[] Query(SafeFileHandle handle,byte command,byte instance) {
        if(poisoned) throw new InvalidOperationException("이전 통신이 완료되지 않아 추가 조회를 차단했습니다. 앱을 닫아 주세요.");
        return Exchange(handle,Request(command,instance));
    }
    internal static void SetMinimum(SafeFileHandle handle,byte instance,int rpm) {
        if(poisoned && rpm!=0)throw new InvalidOperationException("통신 상태 오류로 수동 요청을 차단했습니다.");
        byte[] result=Exchange(handle,MinimumRequest(instance,rpm));
        if(result.Length!=0)throw new InvalidDataException("Unexpected minimum-RPM response.");
    }
    internal static byte[] MinimumRequest(byte instance,int rpm) {
        if(instance<1 || instance>2 || (rpm<0 || rpm>11000))throw new ArgumentException("Fan/RPM out of verified range.");
        return new byte[]{5,1,instance,0,11,2,0,(byte)(rpm&255),(byte)(rpm>>8)};
    }
    internal static byte[] StateRequest(byte state) {
        if(state!=1 && state!=2)throw new ArgumentException("Only normal/standby fan states are allowed.");
        return new byte[]{5,1,1,0,15,1,0,state};
    }
    internal static void SetState(SafeFileHandle h,byte state){
        if(poisoned && state!=1)throw new InvalidOperationException("통신 오류로 정지 요청을 차단했습니다.");
        byte[] result=Exchange(h,StateRequest(state));if(result.Length!=0)throw new InvalidDataException("Unexpected state response.");
    }
    internal static byte ReadState(SafeFileHandle h){byte[] b=Query(h,16,1);if(b.Length!=1||(b[0]!=1&&b[0]!=2))throw new InvalidDataException("Invalid fan state.");return b[0];}
    internal static byte[] ThermalRequest(byte command,byte instance){
        if(!((command==4 && instance==0)||(command==1 && instance>=1 && instance<=16)))throw new ArgumentException("Only known temperature reads allowed.");
        return new byte[]{3,1,instance,1,command,0,0};
    }
    internal static ushort SensorMask(SafeFileHandle h){byte[] b=Exchange(h,ThermalRequest(4,0));if(b.Length!=2)throw new InvalidDataException("Invalid sensor mask.");ushort mask=BitConverter.ToUInt16(b,0);if(mask==0)throw new InvalidDataException("No temperature sensors.");return mask;}
    internal static double ParseTemperature(byte[] b){
        if(b.Length!=2)throw new InvalidDataException("Invalid temperature response.");
        double value=(BitConverter.ToUInt16(b,0)-2731)/10.0;
        if(value<0||value>110)throw new InvalidDataException("Invalid temperature range.");return value;
    }
    internal static TemperatureSnapshot ReadTemperatures(SafeFileHandle h,ushort mask){
        if(mask==0)throw new InvalidDataException("No temperature sensors.");
        var result=new TemperatureSnapshot{Maximum=Double.NegativeInfinity};var details=new StringBuilder();
        for(byte sensor=1;sensor<=16;sensor++)if((mask&(1<<(sensor-1)))!=0){
            double value=ParseTemperature(Exchange(h,ThermalRequest(1,sensor)));
            if(value>result.Maximum){result.Maximum=value;result.Sensor=sensor;}
            details.AppendLine("센서 "+sensor+": "+value.ToString("F1")+" °C");
        }result.Details=details.ToString().TrimEnd();return result;
    }
    static byte[] Exchange(SafeFileHandle handle,byte[] request) {
        var op=new Operation(request);bool mayFree=true;
        try {
            uint bytes;
            bool ok=DeviceIoControl(handle,SendCommand,op.Input,(uint)request.Length,op.Output,512,out bytes,op.Native);
            if(!ok) {
                int error=Marshal.GetLastWin32Error();
                if(error!=997)throw new Win32Exception(error,"조회 IOCTL 오류 "+error+": "+new Win32Exception(error).Message);
                uint wait=WaitForSingleObject(op.Event,12000);
                if(wait!=0) {
                    CancelIoEx(handle,op.Native);
                    // Never release buffers while the driver may still reference them.
                    if(WaitForSingleObject(op.Event,5000)!=0) {
                        poisoned=true;mayFree=false;retained.Add(op);
                        throw new TimeoutException("요청 취소가 완료되지 않았습니다. 추가 수동 요청을 차단했습니다.");
                    }
                    GetOverlappedResult(handle,op.Native,out bytes,false);
                    throw new TimeoutException("12초 내 응답이 없어 요청을 취소했습니다. 실제 팬 상태를 확인하세요.");
                }
            }
            if(!GetOverlappedResult(handle,op.Native,out bytes,false)) {
                int error=Marshal.GetLastWin32Error();
                throw new Win32Exception(error,"조회 응답 오류 "+error+": "+new Win32Exception(error).Message);
            }
            if(bytes>512)throw new InvalidDataException("드라이버 응답 크기가 버퍼 범위를 벗어납니다.");
            var result=new byte[(int)bytes];Marshal.Copy(op.Output,result,0,result.Length);return result;
        } finally {if(mayFree)op.Dispose();}
    }
    internal static string SelfTest() {
        int checks=0;
        Action<bool> check=delegate(bool value){if(!value)throw new Exception("Self-test failed at "+checks);checks++;};
        check(BitConverter.ToString(Request(3,0))=="05-01-00-01-03-00-00");
        check(BitConverter.ToString(Request(1,2))=="05-01-02-01-01-00-00");
        check(ParseCount(new byte[]{2})==2);check(ParseRpm(new byte[]{0x88,0x13})==5000);check(ParseRpm(new byte[]{0,0})==0);
        check(ParseTemperature(BitConverter.GetBytes((ushort)3123))==39.2);
        check(ParseTemperature(BitConverter.GetBytes((ushort)3181))==45.0);
        check(ParseTemperature(BitConverter.GetBytes((ushort)2731))==0.0);
        check(ParseTemperature(BitConverter.GetBytes((ushort)3531))==80.0);
        int rejected=0;
        Action<Action> reject=delegate(Action action){try{action();}catch(ArgumentException){rejected++;}catch(InvalidDataException){rejected++;}};
        reject(()=>Request(11,1));reject(()=>Request(12,1));reject(()=>Request(1,0));reject(()=>Request(1,5));reject(()=>Request(3,1));
        reject(()=>ParseCount(new byte[0]));reject(()=>ParseCount(new byte[]{0}));reject(()=>ParseCount(new byte[]{255}));
        reject(()=>ParseRpm(new byte[]{1}));reject(()=>ParseRpm(new byte[]{255,255}));
        reject(()=>ParseTemperature(new byte[]{1}));reject(()=>ParseTemperature(new byte[]{255,255}));
        check(rejected==12);check(Marshal.SizeOf(typeof(Overlapped))==(IntPtr.Size==8?32:20));
        return "PASS: packet layout, read-only allowlist (including rejection of setters), response validation, OVERLAPPED layout. No device calls.";
    }
}
