using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

internal sealed class UpdateInfo {
    internal Version Version;
    internal string Url;
}

// Opt-in local logon task and manual, read-only public release check.
// No passwords, drivers, OS security changes, or automatic software installation.
internal static class DesktopIntegration {
    internal const string TaskPrefix = "SurfaceFan-";
    internal const string TaskSource = "HanChangHun.SurfaceFan.AutoStart.v1";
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
    static string TaskSecurity(string sid) { return "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRSD;;;" + sid + ")"; }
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
            return String.Equals(Path.GetFullPath(NodeText(actions[0], "t:Command", ns)), Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase);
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
                settings.ExecutionTimeLimit = "PT0S"; settings.AllowHardTerminate = false; settings.StartWhenAvailable = true;
                settings.MultipleInstances = 2;
                dynamic triggers = scheduler.Keep(definition.Triggers);
                dynamic trigger = scheduler.Keep(triggers.Create(9));
                trigger.UserId = sid; trigger.Enabled = true; trigger.Delay = "PT10S";
                dynamic actions = scheduler.Keep(definition.Actions);
                dynamic action = scheduler.Keep(actions.Create(0));
                action.Path = executable; action.Arguments = "--background"; action.WorkingDirectory = Path.GetDirectoryName(executable);
                // Same user may read/delete during unelevated uninstall, not modify.
                // 22 = CREATE_OR_UPDATE | DONT_ADD_PRINCIPAL_ACE.
                scheduler.Keep(scheduler.Folder.RegisterTaskDefinition(name, definition, 22, sid, null, 3, TaskSecurity(sid)));
            }
        }
        if (IsAutoStartEnabled() != enabled) throw new InvalidOperationException("자동 시작 설정을 다시 확인하지 못했습니다.");
    }

    [DataContract]
    sealed class ReleaseMetadata {
        [DataMember(Name = "tag_name")] public string Tag { get; set; }
        [DataMember(Name = "html_url")] public string Url { get; set; }
        [DataMember(Name = "draft")] public bool Draft { get; set; }
    }
    static bool TryRelease(string tag, string url, out Version version) {
        version = null;
        if (tag == null || !Regex.IsMatch(tag, @"\Av(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z", RegexOptions.CultureInvariant)) return false;
        if (!Version.TryParse(tag.Substring(1), out version)) return false;
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;
        return String.Equals(uri.AbsoluteUri, ReleasePrefix + tag, StringComparison.OrdinalIgnoreCase);
    }
    static UpdateInfo SelectRelease(Stream json) {
        var serializer = new DataContractJsonSerializer(typeof(ReleaseMetadata[]));
        var releases = (ReleaseMetadata[])serializer.ReadObject(json);
        UpdateInfo selected = null;
        if (releases == null) return null;
        foreach (ReleaseMetadata release in releases) {
            Version version;
            if (release == null || release.Draft || !TryRelease(release.Tag, release.Url, out version)) continue;
            if (selected == null || version > selected.Version) selected = new UpdateInfo { Version = version, Url = release.Url };
        }
        return selected;
    }
    internal static Task<UpdateInfo> CheckForUpdatesAsync() {
        return Task.Run(delegate {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(ReleaseApi);
            request.Method = "GET"; request.AllowAutoRedirect = false; request.Timeout = 15000; request.ReadWriteTimeout = 15000;
            request.UserAgent = "SurfaceFan/" + typeof(DesktopIntegration).Assembly.GetName().Version;
            request.Accept = "application/vnd.github+json";
            using (var response = (HttpWebResponse)request.GetResponse()) {
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > 1048576) throw new InvalidDataException("업데이트 응답을 확인하지 못했습니다.");
                using (Stream input = response.GetResponseStream()) using (var copy = new MemoryStream()) {
                    var buffer = new byte[8192]; int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) > 0) {
                        if (copy.Length + count > 1048576) throw new InvalidDataException("업데이트 응답이 너무 큽니다.");
                        copy.Write(buffer, 0, count);
                    }
                    copy.Position = 0; return SelectRelease(copy);
                }
            }
        });
    }

    internal static string SelfTest() {
        const string example = "[{\"tag_name\":\"v0.7.1\",\"html_url\":\"https://github.com/HanChangHun/surface-fan-control/releases/tag/v0.7.1\",\"draft\":false},{\"tag_name\":\"v9.0.0\",\"html_url\":\"https://github.com/HanChangHun/surface-fan-control/releases/tag/v9.0.0\",\"draft\":true},{\"tag_name\":\"v0.8.0\",\"html_url\":\"https://github.com/HanChangHun/surface-fan-control/releases/tag/v0.8.0\",\"draft\":false},{\"tag_name\":\"v10.0.0\",\"html_url\":\"https://github.com/other/repository/releases/tag/v10.0.0\",\"draft\":false}]";
        using (var data = new MemoryStream(Encoding.UTF8.GetBytes(example))) {
            UpdateInfo selected = SelectRelease(data);
            if (selected == null || selected.Version != new Version(0, 8, 0)) throw new Exception("Release selection self-test failed.");
        }
        Version ignored;
        if (TryRelease("v01.2.3", ReleasePrefix + "v01.2.3", out ignored) || TryRelease("v1.2.3-beta", ReleasePrefix + "v1.2.3-beta", out ignored) || TryRelease("v1.2.3", "https://github.com.evil.test/HanChangHun/surface-fan-control/releases/tag/v1.2.3", out ignored) || TryRelease("v1.2.3", ReleasePrefix + "v1.2.3?redirect=1", out ignored)) throw new Exception("Release validation self-test failed.");
        const string testSid = "S-1-5-21-111-222-333-1001", testPath = @"C:\SurfaceFan\SurfaceFanControl.exe";
        string xml = "<Task xmlns=\"" + TaskNamespace + "\"><RegistrationInfo><Source>" + TaskSource + "</Source></RegistrationInfo><Principals><Principal><UserId>" + testSid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Triggers><LogonTrigger><UserId>" + testSid + "</UserId></LogonTrigger></Triggers><Actions><Exec><Command>" + testPath + "</Command><Arguments>--background</Arguments></Exec></Actions></Task>";
        if (!OwnsTask(xml, testSid, testPath) || OwnsTask(xml.Replace(TaskSource, "Other.App"), testSid, testPath) || OwnsTask(xml.Replace("--background", "--other"), testSid, testPath) || OwnsTask(xml, testSid, @"C:\Other\SurfaceFanControl.exe") || OwnsTask(xml, "S-1-5-21-111-222-333-1002", testPath)) throw new Exception("Task ownership self-test failed.");
        var security = new RawSecurityDescriptor(TaskSecurity(testSid));
        var userAce = (CommonAce)security.DiscretionaryAcl[2];
        if (userAce.SecurityIdentifier.Value != testSid || (userAce.AccessMask & 0x10000) == 0 || (userAce.AccessMask & (0x40000 | 0x2 | 0x4)) != 0) throw new Exception("Task cleanup permission self-test failed.");
        return "PASS: release selection, draft exclusion, strict version/repository URL validation and task ownership. No network or task writes.";
    }
}
