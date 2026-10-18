using System.Diagnostics;
using GpuLog.Core;

namespace GpuLog.Viewer;

internal static class ServiceLauncher
{
    public static string? ResolveServiceExe()
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, GpuPaths.ServiceFileName),
            Path.Combine(GpuPaths.InstallDirectory, GpuPaths.ServiceFileName)
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    public static Process Launch(string arguments)
    {
        var exe = ResolveServiceExe()
            ?? throw new FileNotFoundException("GpuLogService.exe needs to sit in the same folder as GpuLog.exe.");
        return Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas"
        }) ?? throw new InvalidOperationException("Windows did not start the installer.");
    }

    public static void ShowInExplorer(string path)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(path))
            return;

        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "/select,\"" + path + "\"",
            UseShellExecute = true
        });
    }
}
