using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using GpuLog.Core;
using Microsoft.Win32;

namespace GpuLog.Service;

internal static class WindowsInstaller
{
    public static int? Handle(string[] args)
    {
        if (args.Length == 0)
            return null;

        return args[0] switch
        {
            "--install" => Install(),
            "--uninstall" => Uninstall(),
            "--start" => Start(),
            "--stop" => Stop(),
            _ => null
        };
    }

    public static int Install() => RunElevated("--install", InstallCore);

    public static int Uninstall() => RunElevated("--uninstall", UninstallCore);

    public static int Start() => RunElevated("--start", StartCore);

    public static int Stop() => RunElevated("--stop", StopCore);

    private static int RunElevated(string arguments, Func<int> action)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                WatchFiles.WriteInstallLog(GpuPaths.InstallLogPath, "GpuLog installs on Windows.");
                return 1;
            }

            if (!IsAdmin())
            {
                Relaunch(arguments);
                return 0;
            }

            return action();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            WatchFiles.WriteInstallLog(GpuPaths.InstallLogPath, "The Windows approval was cancelled.");
            return 1;
        }
        catch (Exception ex)
        {
            WatchFiles.WriteInstallLog(GpuPaths.InstallLogPath, ex.Message);
            return 1;
        }
    }

    private static int InstallCore()
    {
        Directory.CreateDirectory(GpuPaths.DataDirectory);
        GrantDataAccess(GpuPaths.DataDirectory);
        var sourceDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var copying = NeedsCopy(sourceDir);
        if (copying)
            StopAndWait();

        CopyFiles(sourceDir);
        var serviceExe = Path.Combine(GpuPaths.InstallDirectory, GpuPaths.ServiceFileName);
        if (ServiceExists())
            RunSc(ServiceControlCommands.Config(serviceExe));
        else
            RunSc(ServiceControlCommands.Create(serviceExe));

        RunSc(ServiceControlCommands.Description(), allowFailure: true);
        RunSc(ServiceControlCommands.Failure(), allowFailure: true);
        if (!IsRunning())
            RunSc(ServiceControlCommands.Start());

        TryCreateShortcut();
        WatchFiles.WriteInstallLog(GpuPaths.InstallLogPath, "Installed.");
        return 0;
    }

    private static int UninstallCore()
    {
        StopAndWait();
        if (ServiceExists())
            RunSc(ServiceControlCommands.Delete(), allowFailure: true);
        if (File.Exists(GpuPaths.StartMenuShortcut))
            File.Delete(GpuPaths.StartMenuShortcut);
        // Entry added by GpuLog-Setup.exe under Settings > Apps.
        Registry.LocalMachine.DeleteSubKeyTree(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GpuLog",
            throwOnMissingSubKey: false);
        ScheduleDirectoryDelete(GpuPaths.InstallDirectory);
        WatchFiles.WriteInstallLog(
            GpuPaths.InstallLogPath,
            "Uninstalled. GPU history is still in ProgramData\\GpuLog.");
        return 0;
    }

    private static int StartCore()
    {
        if (!IsRunning())
            RunSc(ServiceControlCommands.Start());
        WatchFiles.WriteInstallLog(GpuPaths.InstallLogPath, "Started.");
        return 0;
    }

    private static int StopCore()
    {
        StopAndWait();
        WatchFiles.WriteInstallLog(GpuPaths.InstallLogPath, "Stopped.");
        return 0;
    }

    private static void StopAndWait()
    {
        if (!ServiceExists())
            return;

        RunSc(ServiceControlCommands.Stop(), allowFailure: true);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            if (!IsRunning())
                return;
            Thread.Sleep(300);
        }

        if (IsRunning())
            throw new InvalidOperationException("The watcher did not stop. Try again.");
    }

    private static bool NeedsCopy(string sourceDir)
    {
        foreach (var name in new[] { GpuPaths.ViewerFileName, GpuPaths.ServiceFileName })
        {
            var from = Path.GetFullPath(Path.Combine(sourceDir, name));
            var to = Path.GetFullPath(Path.Combine(GpuPaths.InstallDirectory, name));
            if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static void CopyFiles(string sourceDir)
    {
        Directory.CreateDirectory(GpuPaths.InstallDirectory);
        foreach (var name in new[] { GpuPaths.ViewerFileName, GpuPaths.ServiceFileName })
        {
            var from = Path.Combine(sourceDir, name);
            var to = Path.Combine(GpuPaths.InstallDirectory, name);
            if (!File.Exists(from))
                throw new FileNotFoundException($"{name} was not found next to the installer.");
            if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase))
                continue;
            File.Copy(from, to, overwrite: true);
        }
    }

    private static void GrantDataAccess(string directory)
    {
        var info = new DirectoryInfo(directory);
        var security = info.GetAccessControl();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            security.RemoveAccessRule(rule);

        void Allow(WellKnownSidType sid, FileSystemRights rights)
        {
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid, null),
                rights,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }

        Allow(WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl);
        Allow(WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl);
        Allow(WellKnownSidType.BuiltinUsersSid, FileSystemRights.Modify);
        info.SetAccessControl(security);
    }

    private static void TryCreateShortcut()
    {
        try
        {
            var shortcut = GpuPaths.StartMenuShortcut;
            var directory = Path.GetDirectoryName(shortcut);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var viewer = Path.Combine(GpuPaths.InstallDirectory, GpuPaths.ViewerFileName);
            var scriptPath = Path.Combine(Path.GetTempPath(), "gpulog-shortcut.ps1");
            File.WriteAllText(scriptPath, $$"""
                $shell = New-Object -ComObject WScript.Shell
                $shortcut = $shell.CreateShortcut('{{Ps(shortcut)}}')
                $shortcut.TargetPath = '{{Ps(viewer)}}'
                $shortcut.WorkingDirectory = '{{Ps(GpuPaths.InstallDirectory)}}'
                $shortcut.Description = 'See which programs are using the GPU'
                $shortcut.Save()
                """);

            var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = powershell,
                Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            process?.WaitForExit(10_000);
        }
        catch (Exception ex) when (ex is IOException or Win32Exception or InvalidOperationException)
        {
            // The service is already installed. A missing shortcut is not fatal.
        }
    }

    private static void ScheduleDirectoryDelete(string directory)
    {
        if (!Directory.Exists(directory))
            return;

        var script = Path.Combine(Path.GetTempPath(), "gpulog-uninstall.cmd");
        File.WriteAllText(script, "@echo off\r\ntimeout /t 3 /nobreak >nul\r\nrmdir /s /q \"" + directory + "\"\r\ndel \"%~f0\"\r\n");
        Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = "/c \"" + script + "\"",
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }

    private static bool ServiceExists()
    {
        var (code, _) = RunSc(ServiceControlCommands.Query(), allowFailure: true);
        return code == 0;
    }

    private static bool IsRunning()
    {
        var (code, output) = RunSc(ServiceControlCommands.Query(), allowFailure: true);
        return code == 0 && output.Contains("RUNNING", StringComparison.Ordinal);
    }

    private static (int Code, string Output) RunSc(string arguments, bool allowFailure = false)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        }) ?? throw new InvalidOperationException("Could not start sc.exe.");

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var output = (stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult()).Trim();
        if (process.ExitCode != 0 && !allowFailure)
            throw new InvalidOperationException($"sc.exe {arguments} failed ({process.ExitCode}): {output}");
        return (process.ExitCode, output);
    }

    private static bool IsAdmin()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static void Relaunch(string arguments)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("The service program path is not available.");
        Process.Start(new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = arguments
        });
    }

    private static string Ps(string value) => value.Replace("'", "''", StringComparison.Ordinal);
}
