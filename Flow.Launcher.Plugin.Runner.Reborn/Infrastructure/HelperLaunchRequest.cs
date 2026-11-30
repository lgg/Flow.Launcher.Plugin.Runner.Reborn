using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

// One explicit launch request; there are no commands to move arbitrary HWNDs or PIDs.
internal sealed record HelperLaunchRequest(string Monitor,string Executable,string Arguments,
    string WorkingDirectory,bool MoveExisting,bool HideConsole,IReadOnlyDictionary<string,string>? BatchValues=null)
{
    internal string[] ToArguments()
    {
        BatchEnvironment.Validate(BatchValues);
        var basic=new[]{Monitor,Executable,Arguments,WorkingDirectory,MoveExisting?"1":"0",HideConsole?"1":"0"};
        return BatchValues is {Count:>0} ? basic.Append(JsonSerializer.Serialize(BatchValues)).ToArray() : basic;
    }

    internal static HelperLaunchRequest Parse(string[] args,Func<string,bool>? fileExists=null)
    {
        fileExists ??= File.Exists;
        if ((args.Length != 6 && args.Length != 7) || args[0].Length > 1024 ||
            !Path.IsPathFullyQualified(args[1]) || !fileExists(args[1]) ||
            (!string.IsNullOrEmpty(args[3]) && !Path.IsPathFullyQualified(args[3])) ||
            (args[4] != "0" && args[4] != "1") || (args[5] != "0" && args[5] != "1"))
            throw new ArgumentException("Invalid elevated launch request.");
        Dictionary<string,string>? values=null;
        if (args.Length==7)
        {
            if (args[6].Length>32767 || !LaunchOptions.IsBatch(args[1]))
                throw new ArgumentException("Invalid batch environment request.");
            values=JsonSerializer.Deserialize<Dictionary<string,string>>(args[6])
                ?? throw new ArgumentException("Invalid batch environment request.");
            BatchEnvironment.Validate(values);
        }
        return new(args[0],args[1],args[2],args[3],args[4]=="1",args[5]=="1",values);
    }
}
