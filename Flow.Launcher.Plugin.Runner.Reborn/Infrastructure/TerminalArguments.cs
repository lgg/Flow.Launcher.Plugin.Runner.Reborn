using System;
using System.Globalization;
using System.Linq;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class TerminalArguments
{
    // Only alter the unambiguous leading "-w new"/"--window new" case.
    // In particular, do not interpret a child shell's arguments as Terminal options.
    public static bool RequestsNewWindow(string arguments)
    {
        var terms = CommandArguments.Parse(arguments);
        return terms.Length >= 2 &&
            (terms[0] == "-w" || terms[0] == "--window") &&
            (string.Equals(terms[1], "new", StringComparison.OrdinalIgnoreCase) || terms[1] == "-1");
    }

    public static string WithPosition(string arguments, int x, int y)
    {
        if (!RequestsNewWindow(arguments)) return arguments;
        var terms = CommandArguments.Parse(arguments);
        if (terms.Any(t => t == "--pos" || t.StartsWith("--pos=", StringComparison.Ordinal)))
            return arguments;
        // A later window option might override the initial one; leave complex requests alone.
        if (terms.Skip(2).Any(t => t == "-w" || t == "--window" || t.StartsWith("--window=", StringComparison.Ordinal)))
            return arguments;
        return "--pos " + x.ToString(CultureInfo.InvariantCulture) + "," +
            y.ToString(CultureInfo.InvariantCulture) + " " + arguments;
    }
}
