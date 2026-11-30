using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class TerminalArguments
{
    private sealed record GlobalOptions(string? Window,bool Position,bool Ambiguous);

    // Terminal BuildCommands splits each decoded argv element at every
    // unescaped semicolon, even if it was quoted in the original command line.
    // Global window/position flags persist across the resulting command list.
    // See microsoft/terminal AppCommandlineArgs::BuildCommands and reset state.
    private static IEnumerable<string[]> SplitCommands(string arguments)
    {
        var current=new List<string>();
        foreach (var token in CommandArguments.ParseNative(arguments))
        {
            int start=0;
            for (int i=0;i<token.Length;i++)
            {
                if (token[i]!=';' || (i>0 && token[i-1]=='\\')) continue;
                if (i>start) current.Add(token[start..i]);
                yield return current.ToArray();
                current.Clear();
                start=i+1;
            }
            if (start<token.Length || token.Length==0) current.Add(token[start..]);
        }
        yield return current.ToArray();
    }

    private static GlobalOptions ReadOptions(string arguments)
    {
        string? window=null;
        bool position=false,ambiguous=false;
        foreach (var command in SplitCommands(arguments))
        {
            var options=ReadCommandOptions(command);
            ambiguous|=options.Ambiguous || (window!=null && options.Window!=null);
            if (options.Window!=null) window=options.Window;
            position|=options.Position;
        }
        return new(window,position,ambiguous);
    }

    // Inspect only leading global options per command, not the child argv.
    // Unknown options are left to Terminal; do not guess their arity.
    private static GlobalOptions ReadCommandOptions(string[] terms)
    {
        string? window=null;
        bool position=false,ambiguous=false;
        for (int i=0;i<terms.Length;i++)
        {
            string token=terms[i];
            if (token=="--" || token==";" || !token.StartsWith('-')) break;
            if (token is "-M" or "--maximized" or "-F" or "--fullscreen" or "-f" or "--focus") continue;
            if (token.Length>2 && token[0]=='-' && token[1]!='-' && token.Skip(1).All(ch=>ch is 'M' or 'F' or 'f')) continue;
            int equal=token.IndexOf('=');
            string option=equal<0 ? token : token[..equal];
            if (option is not ("-w" or "--window" or "--pos" or "--size" or "-s" or "--saved"))
            {
                ambiguous=true;
                break;
            }
            string value;
            if (equal>=0) value=token[(equal+1)..];
            else if (++i<terms.Length) value=terms[i];
            else { ambiguous=true;break; }
            if (string.IsNullOrEmpty(value) || (value.StartsWith('-') &&
                !char.IsAsciiDigit(value.Length>1 ? value[1] : ' ')))
            {
                ambiguous=true;
                break;
            }
            if (option is "-w" or "--window")
            {
                if (window!=null) ambiguous=true;
                window=value;
            }
            else if (option=="--pos") position=true;
        }
        return new(window,position,ambiguous);
    }

    private static bool IsNew(GlobalOptions options) => !options.Ambiguous &&
        (string.Equals(options.Window,"new",StringComparison.OrdinalIgnoreCase) || options.Window=="-1");

    public static bool RequestsNewWindow(string arguments) => IsNew(ReadOptions(arguments));

    // A native hint requires unambiguous options; relocating an old window
    // also requires affirmative evidence that the request is not a new window.
    // Unknown or conflicting leading options must not enable an old-window move.
    internal static bool AllowsExistingWindowRelocation(string arguments)
    {
        var options=ReadOptions(arguments);
        return !options.Ambiguous && !IsNew(options);
    }

    public static string WithPosition(string arguments,int x,int y)
    {
        var options=ReadOptions(arguments);
        if (!IsNew(options) || options.Position) return arguments;
        // An equals-form option keeps a negative X coordinate from looking like a flag.
        return "--pos="+x.ToString(CultureInfo.InvariantCulture)+","+
            y.ToString(CultureInfo.InvariantCulture)+" "+arguments;
    }
}
