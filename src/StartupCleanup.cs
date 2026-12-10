using System;
using System.IO;

// Run without elevation by the uninstaller; remove only this installed app's owned task.
internal static class StartupCleanup {
    [STAThread] static int Main() {
        try {
            DesktopIntegration.RemoveAutoStartForExecutable(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SurfaceFanControl.exe"));
            return 0;
        } catch { return 2; }
    }
}
