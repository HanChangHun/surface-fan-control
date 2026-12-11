using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32.SafeHandles;

// Opt-in current-user logon task and owned-task cleanup.
internal static class DesktopIntegration {
    internal const string TaskPrefix = "SurfaceFan-";
    internal const string TaskSource = "HanChangHun.SurfaceFan.AutoStart.v1";
    internal const string ShowWindowEventName = "Local\\SurfaceFanControl-ShowWindow";
    const string TaskDescription = "Starts Surface Fan in the notification area when this user signs in.";
    const string ReleasePrefix = "https://github.com/HanChangHun/surface-fan-control/releases/tag/";
    const string ReleaseApi = "https://api.github.com/repos/HanChangHun/surface-fan-control/releases?per_page=20";
    const string TaskNamespace = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    sealed class Scheduler : IDisposable {
        readonly List<object> objects = new List<object>();
        internal dynamic Service, Folder;
        internal Scheduler() {
            try {
                Type type = Type.GetTypeFromProgID("Schedule.Service", true);
                Service = Keep(Activator.CreateInstance(type));
                Service.Connect();
                Folder = Keep(Service.GetFolder("\\"));
            } catch { Dispose(); throw; }
        }
        internal dynamic Keep(object value) {
            foreach (object existing in objects) if (Object.ReferenceEquals(existing, value)) return value;
            objects.Add(value); return value;
        }
        internal dynamic Find(string name) {
            try { return Keep(Folder.GetTask(name)); }
            catch (FileNotFoundException) { return null; }
            catch (COMException e) { if (e.ErrorCode == unchecked((int)0x80070002)) return null; throw; }
        }
        public void Dispose() {
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null && Marshal.IsComObject(objects[i]))
                    try { Marshal.FinalReleaseComObject(objects[i]); } catch { }
            objects.Clear();
        }
    }

    static string CurrentSid() {
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) {
            if (identity.User == null) throw new InvalidOperationException("현재 Windows 사용자를 확인하지 못했습니다.");
            return identity.User.Value;
        }
    }
    static string TaskName(string sid) { return TaskPrefix + sid; }
    // FILE_GENERIC_EXECUTE permits demand-start of this fixed task. It does
    // not permit the unelevated user to edit the task action or its ACL.
    static string TaskSecurity(string sid) { return "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFXSD;;;" + sid + ")"; }
    static string ShowWindowDiscretionarySecurity(string sid) {
        // Only this harmless UI notification crosses integrity levels. Fan
        // commands, watchdog events, and recovery IPC retain their own ACLs.
        return "D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;0x100002;;;" + sid + ")";
    }
    static string ShowWindowSecurity(string sid) { return ShowWindowDiscretionarySecurity(sid) + "S:(ML;;NW;;;ME)"; }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string text,uint revision,out IntPtr descriptor,out uint length);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool GetSecurityDescriptorSacl(IntPtr descriptor,out bool present,out IntPtr sacl,out bool defaulted);
    [DllImport("advapi32.dll")]
    static extern uint SetSecurityInfo(SafeWaitHandle handle,int type,uint information,IntPtr owner,IntPtr group,IntPtr dacl,IntPtr sacl);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
    static void SetMediumShowWindowLabel(EventWaitHandle signal) {
        IntPtr descriptor = IntPtr.Zero;
        try {
            uint length;
            if (!ConvertStringSecurityDescriptorToSecurityDescriptor("S:(ML;;NW;;;ME)",1,out descriptor,out length))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            bool present,defaulted;IntPtr sacl;
            if (!GetSecurityDescriptorSacl(descriptor,out present,out sacl,out defaulted) || !present)
                throw new InvalidOperationException("창 열기 신호의 권한을 만들지 못했습니다.");
            // LABEL_SECURITY_INFORMATION only, not SACL_SECURITY_INFORMATION:
            // this changes the label of our own event, not audit policy, and
            // does not require granting or enabling SeSecurityPrivilege.
            uint error = SetSecurityInfo(signal.SafeWaitHandle,6,0x10,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,sacl);
            if (error != 0) throw new Win32Exception((int)error);
        } finally { if (descriptor != IntPtr.Zero) LocalFree(descriptor); }
    }
    internal static EventWaitHandle CreateShowWindowSignal() {
        var security = new EventWaitHandleSecurity();
        security.SetSecurityDescriptorSddlForm(ShowWindowDiscretionarySecurity(CurrentSid()));
        bool created;
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName, out created, security);
        try { SetMediumShowWindowLabel(signal);return signal; }
        catch { signal.Dispose();throw; }
    }
    internal static bool TryShowExistingWindow() {
        try {
            // Set only; no query, reset, or arbitrary command is exposed.
            using (var signal = EventWaitHandle.OpenExisting(ShowWindowEventName, EventWaitHandleRights.Modify)) signal.Set();
            return true;
        } catch (WaitHandleCannotBeOpenedException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
    static string ValidateExecutable(string executable) {
        if (String.IsNullOrEmpty(executable) || !Path.IsPathRooted(executable) || !String.Equals(Path.GetFileName(executable), "SurfaceFanControl.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid Surface Fan executable path.");
        string path = Path.GetFullPath(executable);
        if (!File.Exists(path)) throw new FileNotFoundException("Surface Fan 실행 파일을 찾지 못했습니다.");
        return path;
    }
    static string ExecutablePath() {
        string path = Path.GetFullPath(Application.ExecutablePath);
        if (!String.Equals(Path.GetFileName(path), "SurfaceFanControl.exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            throw new InvalidOperationException("설치된 Surface Fan 앱에서 자동 시작을 설정해 주세요.");
        return path;
    }
    static string ResolveSid(string value) {
        if (String.IsNullOrEmpty(value)) return "";
        try {
            if (value.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)) return new SecurityIdentifier(value).Value;
            return ((SecurityIdentifier)new NTAccount(value).Translate(typeof(SecurityIdentifier))).Value;
        } catch { return ""; }
    }
    static XmlDocument ReadTaskXml(string xml) {
        var document = new XmlDocument(); document.XmlResolver = null;
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 65536 };
        using (var reader = XmlReader.Create(new StringReader(xml), settings)) document.Load(reader);
        return document;
    }
    static string NodeText(XmlNode node, string xpath, XmlNamespaceManager ns) {
        XmlNode child = node.SelectSingleNode(xpath, ns); return child == null ? "" : child.InnerText;
    }
    static bool OwnsTask(string xml, string sid, string executable) {
        try {
            XmlDocument document = ReadTaskXml(xml);
            var ns = new XmlNamespaceManager(document.NameTable); ns.AddNamespace("t", TaskNamespace);
            if (NodeText(document, "/t:Task/t:RegistrationInfo/t:Source", ns) != TaskSource) return false;
            XmlNodeList principals = document.SelectNodes("/t:Task/t:Principals/t:Principal", ns);
            XmlNodeList triggers = document.SelectNodes("/t:Task/t:Triggers/*", ns);
            XmlNodeList actions = document.SelectNodes("/t:Task/t:Actions/*", ns);
            if (principals.Count != 1 || triggers.Count != 1 || actions.Count != 1) return false;
            if (ResolveSid(NodeText(principals[0], "t:UserId", ns)) != sid) return false;
            if (NodeText(principals[0], "t:LogonType", ns) != "InteractiveToken" || NodeText(principals[0], "t:RunLevel", ns) != "HighestAvailable") return false;
            if (triggers[0].LocalName != "LogonTrigger" || ResolveSid(NodeText(triggers[0], "t:UserId", ns)) != sid) return false;
            if (actions[0].LocalName != "Exec" || NodeText(actions[0], "t:Arguments", ns) != "--background") return false;
            string command = NodeText(actions[0], "t:Command", ns), directory = NodeText(actions[0], "t:WorkingDirectory", ns);
            if (!Path.IsPathRooted(command) || !Path.IsPathRooted(directory)) return false;
            return String.Equals(Path.GetFullPath(command), Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase)
                && String.Equals(Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(Path.GetFullPath(executable)).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        } catch { return false; }
    }
    static void RequireOwned(dynamic task, string sid, string executable) {
        if (!OwnsTask((string)task.Xml, sid, executable))
            throw new InvalidOperationException("같은 이름의 자동 시작 작업이 다른 설정을 사용하고 있어 변경하지 않았습니다. Windows 작업 스케줄러에서 확인해 주세요.");
    }

    internal static bool IsAutoStartEnabled() {
        string sid = CurrentSid(), executable = ExecutablePath();
        using (var scheduler = new Scheduler()) {
            dynamic task = scheduler.Find(TaskName(sid));
            if (task == null) return false;
            RequireOwned(task, sid, executable); return (bool)task.Enabled;
        }
    }

    // The launcher cannot create, enable, or rewrite a task. It can only run
    // the current user's already approved, exactly matching fixed action.
    internal static bool TryStartRegisteredTask(string executable) {
        executable = ValidateExecutable(executable);
        string sid = CurrentSid();
        using (var scheduler = new Scheduler()) {
            dynamic task = scheduler.Find(TaskName(sid));
            if (task == null) return false;
            RequireOwned(task, sid, executable);
            if (!(bool)task.Enabled) return false;
            dynamic definition = scheduler.Keep(task.Definition);
            dynamic settings = scheduler.Keep(definition.Settings);
            if (!(bool)settings.AllowDemandStart) return false;
            scheduler.Keep(task.Run(null));
            return true; // Submission only; the launcher waits for the UI signal.
        }
    }

    // One-time migration by the elevated app/setup flow after the user has
    // requested prompt-free opening. Never creates/enables a missing task or
    // changes its action, principal, trigger, or automatic-start preference.
    internal static bool EnsureTaskLaunchPermissionForExecutable(string executable) {
        executable = ValidateExecutable(executable);
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                throw new UnauthorizedAccessException("기존 앱 실행 작업의 권한을 갱신하려면 관리자 승인이 필요합니다.");
        string sid = CurrentSid();
        using (var scheduler = new Scheduler()) {
            dynamic task = scheduler.Find(TaskName(sid));
            if (task == null) return false;
            RequireOwned(task, sid, executable);
            if (!(bool)task.Enabled) return false;
            // TASK_DONT_ADD_PRINCIPAL_ACE = 0x10, not TASK_CREATE (4).
            task.SetSecurityDescriptor(TaskSecurity(sid), 16);
            if (!HasDemandLaunchPermission((string)task.GetSecurityDescriptor(4), sid))
                throw new InvalidOperationException("앱 실행 작업의 권한 갱신을 확인하지 못했습니다.");
            return true;
        }
    }
    static bool HasDemandLaunchPermission(string sddl, string sid) {
        var descriptor = new RawSecurityDescriptor(sddl);
        foreach (GenericAce item in descriptor.DiscretionaryAcl) {
            var ace = item as CommonAce;
            if (ace == null || ace.SecurityIdentifier.Value != sid) continue;
            if (ace.AceQualifier != AceQualifier.AccessAllowed) return false;
            const int required = 0x1300A9; // FR | FX | SD
            const int forbidden = 0x40000 | 0x80000 | 0x2 | 0x4; // write ACL/owner/data/append
            if ((ace.AccessMask & required) == required && (ace.AccessMask & forbidden) == 0) return true;
        }
        return false;
    }

    // For an asInvoker uninstaller helper before deleting the installed executable.
    // Only the current user's exact, app-owned task is eligible for removal.
    internal static void RemoveAutoStartForExecutable(string executable) {
        if (String.IsNullOrEmpty(executable) || !Path.IsPathRooted(executable) || !String.Equals(Path.GetFileName(executable), "SurfaceFanControl.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid Surface Fan executable path.");
        executable = Path.GetFullPath(executable);
        string sid = CurrentSid(), name = TaskName(sid);
        using (var scheduler = new Scheduler()) {
            dynamic task = scheduler.Find(name);
            if (task == null) return;
            RequireOwned(task, sid, executable);
            scheduler.Folder.DeleteTask(name, 0);
            if (scheduler.Find(name) != null) throw new InvalidOperationException("자동 시작 작업 제거를 확인하지 못했습니다.");
        }
    }

    // Call only for an explicit user toggle. Registration may require elevation.
    internal static void SetAutoStart(bool enabled) {
        string sid = CurrentSid(), executable = ExecutablePath(), name = TaskName(sid);
        using (var scheduler = new Scheduler()) {
            dynamic existing = scheduler.Find(name);
            if (existing != null) RequireOwned(existing, sid, executable);
            if (!enabled) {
                if (existing != null) scheduler.Folder.DeleteTask(name, 0);
            } else {
                dynamic definition = scheduler.Keep(scheduler.Service.NewTask(0));
                dynamic registration = scheduler.Keep(definition.RegistrationInfo);
                registration.Source = TaskSource; registration.Description = TaskDescription;
                dynamic principal = scheduler.Keep(definition.Principal);
                principal.UserId = sid; principal.LogonType = 3; principal.RunLevel = 1;
                dynamic settings = scheduler.Keep(definition.Settings);
                settings.Enabled = true; settings.DisallowStartIfOnBatteries = false; settings.StopIfGoingOnBatteries = false;
                settings.ExecutionTimeLimit = "PT0S"; settings.AllowHardTerminate = false; settings.StartWhenAvailable = true; settings.AllowDemandStart = true;
                settings.MultipleInstances = 2;
                dynamic triggers = scheduler.Keep(definition.Triggers);
                dynamic trigger = scheduler.Keep(triggers.Create(9));
                trigger.UserId = sid; trigger.Enabled = true; trigger.Delay = "PT10S";
                dynamic actions = scheduler.Keep(definition.Actions);
                dynamic action = scheduler.Keep(actions.Create(0));
                action.Path = executable; action.Arguments = "--background"; action.WorkingDirectory = Path.GetDirectoryName(executable);
                // Same user may read/run/delete this exact task, not modify it.
                // 22 = CREATE_OR_UPDATE | DONT_ADD_PRINCIPAL_ACE.
                scheduler.Keep(scheduler.Folder.RegisterTaskDefinition(name, definition, 22, sid, null, 3, TaskSecurity(sid)));
            }
        }
        if (IsAutoStartEnabled() != enabled) throw new InvalidOperationException("자동 시작 설정을 다시 확인하지 못했습니다.");
    }

    internal static string SelfTest() {
        const string testSid = "S-1-5-21-111-222-333-1001", testPath = @"C:\SurfaceFan\SurfaceFanControl.exe";
        string xml = "<Task xmlns=\"" + TaskNamespace + "\"><RegistrationInfo><Source>" + TaskSource + "</Source></RegistrationInfo><Principals><Principal><UserId>" + testSid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Triggers><LogonTrigger><UserId>" + testSid + "</UserId></LogonTrigger></Triggers><Actions><Exec><Command>" + testPath + "</Command><Arguments>--background</Arguments><WorkingDirectory>C:\\SurfaceFan</WorkingDirectory></Exec></Actions></Task>";
        if (!OwnsTask(xml, testSid, testPath) || OwnsTask(xml.Replace(TaskSource, "Other.App"), testSid, testPath) || OwnsTask(xml.Replace("--background", "--other"), testSid, testPath) || OwnsTask(xml, testSid, @"C:\Other\SurfaceFanControl.exe") || OwnsTask(xml, "S-1-5-21-111-222-333-1002", testPath)
            || OwnsTask(xml.Replace("HighestAvailable","LeastPrivilege"),testSid,testPath) || OwnsTask(xml.Replace("<WorkingDirectory>C:\\SurfaceFan</WorkingDirectory>","<WorkingDirectory>C:\\Other</WorkingDirectory>"),testSid,testPath)
            || OwnsTask(xml.Replace("</Actions>","<Exec><Command>C:\\Other.exe</Command></Exec></Actions>"),testSid,testPath)) throw new Exception("Task ownership self-test failed.");
        var security = new RawSecurityDescriptor(TaskSecurity(testSid));
        var userAce = (CommonAce)security.DiscretionaryAcl[2];
        if (userAce.SecurityIdentifier.Value != testSid || !HasDemandLaunchPermission(TaskSecurity(testSid),testSid) || HasDemandLaunchPermission(TaskSecurity(testSid).Replace("FRFXSD","FRSD"),testSid) || HasDemandLaunchPermission(TaskSecurity(testSid).Replace("FRFXSD","FA"),testSid)) throw new Exception("Task launch permission self-test failed.");
        var showSecurity = new RawSecurityDescriptor(ShowWindowSecurity(testSid));
        var showAce = (CommonAce)showSecurity.DiscretionaryAcl[2];
        // .NET Framework represents a mandatory-label ACE as CustomAce.
        GenericAce label = showSecurity.SystemAcl[0];byte[] labelBytes = new byte[label.BinaryLength];label.GetBinaryForm(labelBytes,0);
        if (showAce.SecurityIdentifier.Value != testSid || showAce.AccessMask != 0x100002 || (int)label.AceType != 17 || new SecurityIdentifier(labelBytes,8).Value != "S-1-16-8192" || BitConverter.ToInt32(labelBytes,4) != 1) throw new Exception("Show-window IPC permission self-test failed.");
        return "PASS: task ownership, read/run/delete without task modification, and scoped medium-integrity show-window signal. No task or event writes.";
    }
}
