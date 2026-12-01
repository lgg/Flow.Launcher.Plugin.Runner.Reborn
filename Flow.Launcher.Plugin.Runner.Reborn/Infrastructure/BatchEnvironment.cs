using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class BatchEnvironment
{
    internal const string ArgumentPrefix="RUNNER_REBORN_ARG_";
    internal const string FileVariable="RUNNER_REBORN_BATCH_FILE";
    internal const int MaximumCmdLength=8191;

    internal static bool IsReserved(string key) =>
        key.StartsWith(ArgumentPrefix,StringComparison.OrdinalIgnoreCase) ||
        string.Equals(key,FileVariable,StringComparison.OrdinalIgnoreCase);

    internal static void ValidateTemplate(string? template)
    {
        if (template==null) return;
        // A static template must not reference the same namespace as generated
        // substitutions. Otherwise its meaning depends on supplied arguments.
        if (template.Contains("%"+ArgumentPrefix,StringComparison.OrdinalIgnoreCase) ||
            template.Contains("%"+FileVariable,StringComparison.OrdinalIgnoreCase) ||
            template.Contains("!"+ArgumentPrefix,StringComparison.OrdinalIgnoreCase) ||
            template.Contains("!"+FileVariable,StringComparison.OrdinalIgnoreCase))
            throw new FormatException("The batch template references variables reserved for Runner Reborn.");
    }

    internal static void Validate(IReadOnlyDictionary<string,string>? values)
    {
        if (values==null) return;
        if (values.Count>1025) throw new FormatException("Too many batch arguments.");
        long total=0;
        var strict=new UTF8Encoding(false,true);
        var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in values)
        {
            if (!pair.Key.StartsWith(ArgumentPrefix,StringComparison.Ordinal) ||
                !int.TryParse(pair.Key.AsSpan(ArgumentPrefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out int index) ||
                index<0 || index>=1025 ||
                !string.Equals(pair.Key,ArgumentPrefix+index.ToString(CultureInfo.InvariantCulture),StringComparison.Ordinal) || !keys.Add(pair.Key) ||
                string.IsNullOrEmpty(pair.Value) || pair.Value.IndexOfAny(new[]{'"','\r','\n','\0'})>=0)
                throw new FormatException("Invalid batch argument environment.");
            // The elevated helper transports values in JSON. Its encoder
            // would silently replace an unpaired UTF-16 surrogate. Apply
            // the same lossless-input requirement to both launch modes.
            try { strict.GetByteCount(pair.Value); }
            catch (EncoderFallbackException ex)
            { throw new FormatException("Batch arguments contain invalid Unicode text.",ex); }
            total+=pair.Key.Length+pair.Value.Length+2L;
            if (total>32767) throw new FormatException("Batch argument environment is too large.");
        }
    }

    internal static void ValidateCommandLength(string executable,string arguments,IReadOnlyDictionary<string,string>? values)
    {
        // Count only the known argument substitutions, not recursive shell expansions.
        // Leave static user-defined environment expansions to cmd.exe itself.
        long expanded=arguments.Length+executable.Length+32L;
        if (values!=null)
        {
            foreach (var pair in values)
            {
                var token="%"+pair.Key+"%";
                int index=0;
                // cmd.exe environment-variable names are case-insensitive,
                // including references received through the helper protocol.
                while ((index=arguments.IndexOf(token,index,StringComparison.OrdinalIgnoreCase))>=0)
                {
                    expanded+=pair.Value.Length-token.Length;
                    index+=token.Length;
                }
            }
        }
        if (expanded>MaximumCmdLength)
            throw new FormatException("Batch command exceeds the cmd.exe command-line limit.");
    }
}
