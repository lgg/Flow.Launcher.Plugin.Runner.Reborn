using System;
using System.Diagnostics;
using System.IO;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class LaunchOptions
{
    public static bool IsBatch(string path)
    {
        if (ExecutablePathResolver.IsUrl(path)) return false;
        var extension = Path.GetExtension(path);
        return extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".bat", StringComparison.OrdinalIgnoreCase);
    }

    public static ProcessStartInfo Build(string executable, string arguments, string? workingDirectory,
        bool elevate, bool hideConsole)
    {
        ProcessStartInfo info;
        if (hideConsole && IsBatch(executable) && !elevate)
        {
            // CREATE_NO_WINDOW applies to the intermediate console process, not the GUI child.
            // A variable avoids interpreting percent signs in the already-resolved batch file path.
            info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /v:off /s /c \"\"%RUNNER_REBORN_BATCH_FILE%\"" +
                (string.IsNullOrEmpty(arguments) ? "" : " " + arguments) + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            info.Environment["RUNNER_REBORN_BATCH_FILE"] = executable;
        }
        else
        {
            info = new ProcessStartInfo(executable, arguments) { UseShellExecute = true };
            if (elevate) info.Verb = "runas";
            // If elevation was requested but the helper is unavailable, keep the console
            // visible rather than accidentally hiding the target GUI.
        }
        if (!string.IsNullOrWhiteSpace(workingDirectory)) info.WorkingDirectory = workingDirectory;
        return info;
    }

    public static ProcessStartInfo BuildHelper(string helper, string? monitor, string executable,
        string arguments, string? workingDirectory, bool moveExisting, bool hideConsole)
    {
        var info = new ProcessStartInfo(helper) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(helper) ?? "" };
        info.ArgumentList.Add(monitor ?? "");
        info.ArgumentList.Add(executable);
        info.ArgumentList.Add(arguments);
        info.ArgumentList.Add(workingDirectory ?? "");
        info.ArgumentList.Add(moveExisting ? "1" : "0");
        info.ArgumentList.Add(hideConsole ? "1" : "0");
        return info;
    }
}
