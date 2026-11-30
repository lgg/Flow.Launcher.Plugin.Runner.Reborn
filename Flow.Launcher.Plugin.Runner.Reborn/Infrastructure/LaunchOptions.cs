using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;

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
        bool elevate, bool hideConsole,IReadOnlyDictionary<string,string>? batchEnvironment=null)
    {
        ProcessStartInfo info;
        bool batch=IsBatch(executable);
        bool hasValues=batchEnvironment is {Count:>0};
        BatchEnvironment.Validate(batchEnvironment);
        if (hasValues && (!batch || elevate))
            throw new InvalidOperationException("Batch argument environment requires a direct cmd wrapper or the elevated helper.");
        if (batch) BatchEnvironment.ValidateCommandLength(executable,arguments,batchEnvironment);
        if (batch && !elevate && (hideConsole || hasValues))
        {
            // CREATE_NO_WINDOW applies to the intermediate console process, not the GUI child.
            // A variable avoids interpreting percent signs in the already-resolved batch file path.
            info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /v:off /s /c \"\"%RUNNER_REBORN_BATCH_FILE%\"" +
                (string.IsNullOrEmpty(arguments) ? "" : " " + arguments) + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = hideConsole
            };
            info.Environment[BatchEnvironment.FileVariable] = executable;
            if (batchEnvironment!=null)
                foreach (var value in batchEnvironment) info.Environment[value.Key]=value.Value;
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
        string arguments, string? workingDirectory, bool moveExisting, bool hideConsole,IReadOnlyDictionary<string,string>? batchEnvironment=null)
    {
        var info = new ProcessStartInfo(helper) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(helper) ?? "" };
        var request = new HelperLaunchRequest(monitor ?? "",executable,arguments,workingDirectory ?? "",moveExisting,hideConsole,batchEnvironment);
        foreach (var value in request.ToArguments()) info.ArgumentList.Add(value);
        return info;
    }
}
