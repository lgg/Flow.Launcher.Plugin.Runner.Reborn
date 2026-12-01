using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Linq;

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

    // Validate the resolved executable type when possible, not just the spelling
    // of the configured path: PATHEXT can resolve a bare name to a batch file.
    // Avoid accessing offline network shares during settings validation.
    internal static void ValidateConfiguredTemplate(string path,string? directory,string? template)
    {
        var executable=ExecutablePathResolver.Resolve(path,directory,allowRemote:false) ??
            ExecutablePathResolver.NormalizeDirectory(path);
        if (IsBatch(executable))
            CommandArguments.FormatBatch(template,Array.Empty<string>());
        else
            CommandArguments.Format(template,Array.Empty<string>());
    }

    internal static void Validate(string executable,string arguments,string? workingDirectory,
        bool elevate,IReadOnlyDictionary<string,string>? batchEnvironment)
    {
        if (executable.IndexOf('\0')>=0 || arguments.IndexOf('\0')>=0 || workingDirectory?.IndexOf('\0')>=0)
            throw new FormatException("Launch parameters cannot contain a NUL character.");
        if ((long)CommandArguments.Quote(executable).Length+arguments.Length+2>CommandArguments.MaximumCommandLineLength)
            throw new FormatException("Command line, including the executable path, is too long.");
        bool batch=IsBatch(executable);
        if (batch && workingDirectory!=null && ExecutablePathResolver.IsUncPath(workingDirectory))
            throw new InvalidOperationException("cmd.exe does not support a UNC current directory. Configure a local or mapped drive directory.");
        bool hasValues=batchEnvironment is {Count:>0};
        BatchEnvironment.Validate(batchEnvironment);
        if (hasValues && (!batch || elevate))
            throw new InvalidOperationException("Batch argument environment requires a direct cmd wrapper or the elevated helper.");
        if (batch)
        {
            BatchEnvironment.ValidateCommandLength(executable,arguments,batchEnvironment);
            if (!elevate && (long)CommandArguments.Quote(CmdExecutable).Length+1+BatchWrapperArguments(arguments).Length>
                BatchEnvironment.MaximumCmdLength)
                throw new FormatException("Batch wrapper exceeds the cmd.exe command-line limit.");
        }
    }

    // The elevated account may see different drive mappings and directory
    // permissions. Apply the same explicit fallback in both processes.
    internal static string? SelectWorkingDirectory(string executable,string? requested,
        Func<string,bool> exists,out bool requestedUnavailable)
    {
        bool batch=IsBatch(executable);
        bool Usable(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOf('\0')>=0 ||
                !Path.IsPathFullyQualified(path) || (batch && ExecutablePathResolver.IsUncPath(path)))
                return false;
            try { return exists(path); }
            catch (Exception ex) when (ex is ArgumentException or IOException or
                UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
            { return false; }
        }
        bool requestedUsable=Usable(requested);
        requestedUnavailable=!string.IsNullOrWhiteSpace(requested) && !requestedUsable;
        if (requestedUsable) return requested;
        if (ExecutablePathResolver.IsUrl(executable)) return null;
        var fallback=Path.GetDirectoryName(executable);
        if (Usable(fallback)) return fallback;
        // Never run a network batch from cmd's implicit Windows directory
        // just because its intended UNC directory cannot be the current one.
        if (batch && ((requested!=null && ExecutablePathResolver.IsUncPath(requested)) ||
            (fallback!=null && ExecutablePathResolver.IsUncPath(fallback))))
            throw new InvalidOperationException("cmd.exe cannot use the UNC working directory. Configure an accessible local or mapped drive directory for this batch command.");
        return null;
    }

    private static string CmdExecutable => Path.Combine(Environment.SystemDirectory,"cmd.exe");

    internal static string BatchWrapperArguments(string arguments) =>
        "/d /v:off /s /c \"\"%RUNNER_REBORN_BATCH_FILE%\"" +
        (string.IsNullOrEmpty(arguments) ? "" : " " + arguments) + "\"";

    public static ProcessStartInfo Build(string executable, string arguments, string? workingDirectory,
        bool elevate, bool hideConsole,IReadOnlyDictionary<string,string>? batchEnvironment=null)
    {
        Validate(executable,arguments,workingDirectory,elevate,batchEnvironment);
        ProcessStartInfo info;
        if (IsBatch(executable) && !elevate)
        {
            // CREATE_NO_WINDOW applies to the intermediate console process, not the GUI child.
            // A variable avoids interpreting percent signs in the already-resolved batch file path.
            info = new ProcessStartInfo(CmdExecutable,BatchWrapperArguments(arguments))
            {
                UseShellExecute = false,
                CreateNoWindow = hideConsole
            };
            // Do not leak inherited values from a parent Runner batch invocation.
            foreach (var key in info.Environment.Keys.Where(BatchEnvironment.IsReserved).ToArray())
                info.Environment.Remove(key);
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
        // Validate the actual child launch before requesting administrator consent.
        if (string.IsNullOrWhiteSpace(helper) || helper.IndexOf('\0')>=0 || !Path.IsPathFullyQualified(helper) ||
            !string.Equals(Path.GetExtension(helper),".exe",StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(Path.GetDirectoryName(helper)))
            throw new ArgumentException("Invalid placement helper executable path.",nameof(helper));
        Validate(executable,arguments,workingDirectory,false,batchEnvironment);
        var info = new ProcessStartInfo(helper) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(helper)! };
        var request = new HelperLaunchRequest(monitor ?? "",executable,arguments,workingDirectory ?? "",moveExisting,hideConsole,batchEnvironment);
        var values=request.ToArguments();
        long length=CommandArguments.Quote(helper).Length+2L;
        foreach (var value in values) length+=CommandArguments.Quote(value).Length+1L;
        if (length>CommandArguments.MaximumCommandLineLength)
            throw new FormatException("Elevated launch request is too long.");
        foreach (var value in values) info.ArgumentList.Add(value);
        return info;
    }
}
