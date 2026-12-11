using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// Build with an asInvoker manifest. No fan access, task registration, command
// forwarding, arbitrary executable paths, or Windows security changes.
internal static class Launcher {
    static string SiblingExecutable() {
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SurfaceFanControl.exe");
    }
    static bool WaitForWindowSignal(int milliseconds) {
        var clock = Stopwatch.StartNew();
        do {
            if (DesktopIntegration.TryShowExistingWindow()) return true;
            Thread.Sleep(150);
        } while (clock.ElapsedMilliseconds < milliseconds);
        return false;
    }
    [STAThread] static int Main(string[] args) {
        if (args.Length == 2 && args[0] == "--self-test") {
            try { File.WriteAllText(args[1], DesktopIntegration.SelfTest());return 0; }
            catch (Exception e) { File.WriteAllText(args[1], "FAIL: " + e);return 1; }
        }
        try {
            if (args.Length != 0) return 2;
            if (DesktopIntegration.TryShowExistingWindow()) return 0;
            string executable = SiblingExecutable();
            if (!File.Exists(executable)) throw new FileNotFoundException("Surface Fan 실행 파일을 찾지 못했습니다. 앱을 다시 설치해 주세요.");
            bool submitted = false;
            try { submitted = DesktopIntegration.TryStartRegisteredTask(executable); }
            catch (UnauthorizedAccessException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            if (submitted) {
                if (WaitForWindowSignal(20000)) return 0;
                // A task submission can be ignored while the previous instance
                // recovers. Do not create a second elevation prompt in that case.
                throw new InvalidOperationException("Surface Fan이 시작 중이거나 자동 복귀 중입니다. 잠시 뒤 다시 열어 주세요.");
            }
            // Missing/disabled/legacy task: one normal UAC prompt, preserving
            // the user's automatic-start preference. Never lower UAC globally.
            using (var process = Process.Start(new ProcessStartInfo(executable) {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(executable)
            })) { }
            return 0;
        } catch (Win32Exception e) {
            if (e.NativeErrorCode == 1223) return 0; // User cancelled UAC.
            MessageBox.Show(e.Message, "Surface Fan 실행 실패");return 1;
        } catch (Exception e) {
            MessageBox.Show(e.Message, "Surface Fan 실행 실패");return 1;
        }
    }
}
