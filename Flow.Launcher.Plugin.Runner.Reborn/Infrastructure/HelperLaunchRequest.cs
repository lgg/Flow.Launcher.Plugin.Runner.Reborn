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
        ValidateFields();
        var basic=new[]{Monitor,Executable,Arguments,WorkingDirectory,MoveExisting?"1":"0",HideConsole?"1":"0"};
        if (BatchValues is not {Count:>0}) return basic;
        string json=JsonSerializer.Serialize(BatchValues);
        if (json.Length>CommandArguments.MaximumCommandLineLength)
            throw new FormatException("Elevated batch environment request is too long.");
        return basic.Append(json).ToArray();
    }

    private void ValidateFields()
    {
        if (Monitor==null || Executable==null || Arguments==null || WorkingDirectory==null ||
            Monitor.Length>1024 || Executable.Length>CommandArguments.MaximumCommandLineLength ||
            Arguments.Length>CommandArguments.MaximumCommandLineLength ||
            WorkingDirectory.Length>CommandArguments.MaximumCommandLineLength ||
            new[]{Monitor,Executable,Arguments,WorkingDirectory}.Any(v=>v.IndexOf('\0')>=0) ||
            !Path.IsPathFullyQualified(Executable) ||
            (!string.IsNullOrEmpty(WorkingDirectory) && !Path.IsPathFullyQualified(WorkingDirectory)))
            throw new ArgumentException("Invalid elevated launch request.");
        if (BatchValues is {Count:>0} && !LaunchOptions.IsBatch(Executable))
            throw new ArgumentException("Batch variables require a batch-file target.");
        BatchEnvironment.Validate(BatchValues);
    }

    internal static HelperLaunchRequest Parse(string[] args,Func<string,bool>? fileExists=null)
    {
        fileExists ??=File.Exists;
        if (args==null || (args.Length!=6 && args.Length!=7) ||
            args.Any(value=>value==null) ||
            (args[4]!="0" && args[4]!="1") || (args[5]!="0" && args[5]!="1"))
            throw new ArgumentException("Invalid elevated launch request.");
        Dictionary<string,string>? values=null;
        if (args.Length==7)
        {
            if (args[6].Length>CommandArguments.MaximumCommandLineLength || !LaunchOptions.IsBatch(args[1]))
                throw new ArgumentException("Invalid batch environment request.");
            try
            {
                using var document=JsonDocument.Parse(args[6]);
                if (document.RootElement.ValueKind!=JsonValueKind.Object)
                    throw new ArgumentException("Invalid batch environment request.");
                values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (property.Value.ValueKind!=JsonValueKind.String ||
                        !values.TryAdd(property.Name,property.Value.GetString()!))
                        throw new ArgumentException("Invalid or duplicate batch environment entry.");
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                // Invalid JSON and deferred Unicode decoding failures have
                // the same request-validation contract as other malformed fields.
                throw new ArgumentException("Invalid batch environment JSON.",ex);
            }
        }
        var request=new HelperLaunchRequest(args[0],args[1],args[2],args[3],args[4]=="1",args[5]=="1",values);
        request.ValidateFields();
        if (!fileExists(request.Executable)) throw new ArgumentException("Elevated launch target does not exist.");
        return request;
    }

}
