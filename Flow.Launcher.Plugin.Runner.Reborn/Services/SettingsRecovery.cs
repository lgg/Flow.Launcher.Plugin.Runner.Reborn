using System;
using System.IO;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

internal static class SettingsRecovery
{
    internal static string? Capture(string path)
    {
        if(!File.Exists(path))return null;
        var recovery=path+".reborn-recovery-"+Guid.NewGuid().ToString("N");
        try
        {
            using var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(source.Length>SettingsMigration.MaxSettingsBytes)
                throw new InvalidDataException("Existing settings are oversized. Back them up manually before replacing them.");
            using var output=new FileStream(recovery,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            source.CopyTo(output);
            output.Flush(true);
            return recovery;
        }
        catch
        {
            if(File.Exists(recovery))File.Delete(recovery);
            throw;
        }
    }
}
