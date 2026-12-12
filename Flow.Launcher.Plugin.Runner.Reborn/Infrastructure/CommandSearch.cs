using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class CommandSearch
{
    internal sealed record Match(Command Command, int Score, string[] Terms, bool Exact);

    internal static bool IsValidShortcut(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Any(ch=>char.IsWhiteSpace(ch) || char.IsControl(ch) || ch=='"');

    // Flow's global ranking remains in the host; this layer preserves configured
    // order for equal-scoring results and keeps the original query arguments.
    public static IReadOnlyList<Match> Find(IEnumerable<Command> commands, string? search, Func<string,string,int> fuzzy,
        string? actionKeyword = null, bool includeKeywordMatch = false, bool prioritizeExact = false,CancellationToken token=default)
    {
        // Pasted query text is not necessarily a valid native command line.
        // Reject NUL or excessive input before parsing or host fuzzy matching.
        if (search!=null && (search.Length>CommandArguments.MaximumCommandLineLength || search.IndexOf('\0')>=0))
            return Array.Empty<Match>();
        // Keep invalid legacy entries editable in settings, but never let
        // a structurally unlaunchable exact alias suppress usable results.
        // This is the same non-I/O validation used before launching.
        var available = commands.Where(c => {token.ThrowIfCancellationRequested();return c != null && Services.SettingsMigration.IsValidCommand(c);}).ToArray();
        var parsed = CommandArguments.Parse(search);
        if (parsed.Length == 0)
        {
            // The host removes its action keyword from Search. Keep the
            // command list, but recognize an exact shortcut matching that key.
            return available.Select(c =>
            {
                bool exactKeyword = includeKeywordMatch && !string.IsNullOrWhiteSpace(actionKeyword)
                    && string.Equals(c.Shortcut,actionKeyword,StringComparison.OrdinalIgnoreCase);
                int score = exactKeyword ? CommandArguments.Rank(c.ArgumentsFormat,0) : 50;
                return new Match(c,exactKeyword && prioritizeExact ? score+100 : score,Array.Empty<string>(),exactKeyword);
            }).OrderByDescending(m=>m.Score).ToArray();
        }
        string shortcut = parsed[0];
        if (string.IsNullOrWhiteSpace(shortcut)) return Array.Empty<Match>();
        var terms = parsed[1..];
        var exact = available.Where(c => string.Equals(c.Shortcut,shortcut,StringComparison.OrdinalIgnoreCase))
            .Select(c => new Match(c,CommandArguments.Rank(c.ArgumentsFormat,terms.Length)+(prioritizeExact?100:0),terms,true))
            .OrderByDescending(m => m.Score).ToArray();
        if (exact.Length != 0) return exact;
        return available.Select(c => {token.ThrowIfCancellationRequested();return new Match(c,fuzzy(shortcut,c.Shortcut),terms,false);})
            .Where(m => m.Score > 0).OrderByDescending(m => m.Score).ToArray();
    }

    // Flow results/history may retain an action after settings have changed.
    // Only execute a command that still matches a confirmed configuration.
    internal static bool IsCurrent(IEnumerable<Command> commands,Command candidate) =>
        commands.Any(command=>Services.SettingsMigration.SameCommand(command,candidate));

    public static string AutoComplete(string? keyword, Command command, string[]? terms = null)
    {
        string prefix=string.IsNullOrWhiteSpace(keyword) ? command.Shortcut : keyword + " " + command.Shortcut;
        if (terms is {Length:>0})
            return prefix+" "+string.Join(" ",terms.Select(CommandArguments.Quote));
        return prefix+(string.IsNullOrEmpty(command.ArgumentsFormat) ? "" : " ");
    }
}
