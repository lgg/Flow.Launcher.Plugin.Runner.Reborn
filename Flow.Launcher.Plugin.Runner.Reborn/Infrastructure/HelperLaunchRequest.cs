using System;
using System.IO;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

// One explicit launch request; there are no commands to move arbitrary HWNDs or PIDs.
internal sealed record HelperLaunchRequest(string Monitor,string Executable,string Arguments,
    string WorkingDirectory,bool MoveExisting,bool HideConsole)
{
    internal string[] ToArguments() =>
        new[]{Monitor,Executable,Arguments,WorkingDirectory,MoveExisting?"1":"0",HideConsole?"1":"0"};

    internal static HelperLaunchRequest Parse(string[] args,Func<string,bool>? fileExists=null)
    {
        fileExists ??= File.Exists;
        if (args.Length != 6 || args[0].Length > 1024 ||
            !Path.IsPathFullyQualified(args[1]) || !fileExists(args[1]) ||
            (!string.IsNullOrEmpty(args[3]) && !Path.IsPathFullyQualified(args[3])) ||
            (args[4] != "0" && args[4] != "1") || (args[5] != "0" && args[5] != "1"))
            throw new ArgumentException("Invalid elevated launch request.");
        return new(args[0],args[1],args[2],args[3],args[4]=="1",args[5]=="1");
    }
}
