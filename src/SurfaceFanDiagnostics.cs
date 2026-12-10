using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

// Local metadata only. Never opens the Surface device or sends firmware commands.
internal static class SurfaceFanDiagnostics {
    internal const string ValidatedModel = "Surface Laptop Studio 2";
    internal const string ValidatedDriverVersion = "9.165.4.0";
    internal const string ValidatedDriverHash = "A9FB214F925EBCFEFD4119D0B31741AB7B04EAE312E99D100891AF508D8A6D11";

    static string SingleLine(object value) {
        string text = Convert.ToString(value).Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length > 160 ? text.Substring(0, 160) : text;
    }

    static ManagementObjectSearcher Search(string query) {
        var searcher = new ManagementObjectSearcher(query);
        searcher.Options.Timeout = TimeSpan.FromSeconds(5);
        return searcher;
    }

    static string ReadModel() {
        using (var searcher = Search("SELECT Model FROM Win32_ComputerSystem"))
        using (var rows = searcher.Get()) {
            foreach (ManagementObject row in rows) {
                using (row) { return SingleLine(row["Model"]); }
            }
        }
        return "Unavailable";
    }

    static string ReadWindowsVersion() {
        using (var searcher = Search("SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem"))
        using (var rows = searcher.Get()) {
            foreach (ManagementObject row in rows) {
                using (row) {
                    return SingleLine(row["Caption"]) + " / " + SingleLine(row["Version"]) +
                        " / build " + SingleLine(row["BuildNumber"]);
                }
            }
        }
        return "Unavailable";
    }

    // Accept only the named driver inside Windows. Never expose the resolved path.
    static string ResolveDriverPath(string configuredPath) {
        string path = configuredPath == null ? "" : configuredPath.Trim();
        if (path.StartsWith("\"", StringComparison.Ordinal)) {
            int endQuote = path.IndexOf('"', 1);
            if (endQuote < 0 || path.Substring(endQuote + 1).Trim().Length != 0) return null;
            path = path.Substring(1, endQuote - 1);
        }
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (String.IsNullOrEmpty(windows)) return null;
        if (path.StartsWith(@"\??\", StringComparison.Ordinal)) path = path.Substring(4);
        if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
            path = Path.Combine(windows, path.Substring(12));
        else if (path.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase))
            path = Path.Combine(windows, path);
        path = Environment.ExpandEnvironmentVariables(path);
        if (!Path.IsPathRooted(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        string fullPath = Path.GetFullPath(path);
        string windowsPrefix = Path.GetFullPath(windows).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(windowsPrefix, StringComparison.OrdinalIgnoreCase)) return null;
        if (!String.Equals(Path.GetFileName(fullPath), "SurfaceSerialHubDriver.sys", StringComparison.OrdinalIgnoreCase)) return null;
        return fullPath;
    }

    static void AppendDriver(StringBuilder report, out bool matched) {
        matched = false;
        using (var searcher = Search("SELECT PathName, State FROM Win32_SystemDriver WHERE Name='SurfaceSerialHubDriver'"))
        using (var rows = searcher.Get()) {
            foreach (ManagementObject row in rows) {
                using (row) {
                    report.AppendLine("Surface Serial Hub driver: registered");
                    report.AppendLine("Driver state: " + SingleLine(row["State"]));
                    string path = ResolveDriverPath(Convert.ToString(row["PathName"]));
                    if (path == null) {
                        report.AppendLine("Driver file: not inspected (unexpected location or filename)");
                        return;
                    }
                    if (!File.Exists(path)) {
                        report.AppendLine("Driver file: unavailable or missing");
                        return;
                    }
                    report.AppendLine("Driver file: present");
                    report.AppendLine("Driver version: " + SingleLine(FileVersionInfo.GetVersionInfo(path).FileVersion));
                    using (var file = File.OpenRead(path))
                    using (var sha = SHA256.Create()) {
                        string hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                        report.AppendLine("Driver SHA-256: " + hash);
                        matched = String.Equals(hash, ValidatedDriverHash, StringComparison.OrdinalIgnoreCase);
                    }
                    return;
                }
            }
        }
        report.AppendLine("Surface Serial Hub driver: not registered");
    }

    internal static string CreateReport() {
        var report = new StringBuilder();
        report.AppendLine("Surface Fan compatibility report");
        Assembly entry = Assembly.GetEntryAssembly();
        report.AppendLine("App assembly version: " + (entry == null ? "Unavailable" : entry.GetName().Version.ToString()));
        report.AppendLine("Process bitness: " + (IntPtr.Size * 8));
        report.AppendLine("Windows bitness: " + (Environment.Is64BitOperatingSystem ? "64" : "32"));
        try {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) {
                bool admin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                report.AppendLine("Administrator: " + (admin ? "yes" : "no"));
            }
        } catch { report.AppendLine("Administrator: unavailable"); }

        string model = "Unavailable";
        try { model = ReadModel(); } catch { }
        report.AppendLine("Model: " + model);
        try { report.AppendLine("Windows: " + ReadWindowsVersion()); }
        catch { report.AppendLine("Windows: unavailable (metadata query failed)"); }

        bool driverMatched = false;
        try { AppendDriver(report, out driverMatched); }
        catch { report.AppendLine("Driver inspection: unavailable (metadata or file read failed)"); }
        bool modelMatched = String.Equals(model, ValidatedModel, StringComparison.Ordinal);
        report.AppendLine();
        report.AppendLine("Currently validated control configuration:");
        report.AppendLine("Model: " + ValidatedModel);
        report.AppendLine("Driver version: " + ValidatedDriverVersion);
        report.AppendLine("Driver SHA-256: " + ValidatedDriverHash);
        report.AppendLine("Model match: " + (modelMatched ? "yes" : "no / unavailable"));
        report.AppendLine("Driver hash match: " + (driverMatched ? "yes" : "no / unavailable"));
        report.AppendLine("Compatibility: " + (modelMatched && driverMatched
            ? "matches the validated model and driver; fan access and behavior are not tested by this report"
            : "unverified configuration; this report does not enable fan control"));
        report.AppendLine();
        report.AppendLine("This report reads Windows metadata and hashes the installed driver file only.");
        report.AppendLine("No Surface device connection, firmware commands, driver installation, or setting changes.");
        report.AppendLine("No serial numbers, usernames, computer names, personal paths, or device instance IDs are collected.");
        return report.ToString();
    }
}
