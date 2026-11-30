using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

internal static class CommandArguments
{
    // Windows double-quote/backslash rules; single quotes remain literal (e.g. don't).
    // An unfinished double-quoted group is accepted while the user is typing.
    public static string[] Parse(string? input)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(input)) return result.ToArray();
        var i = 0;
        while (i < input.Length)
        {
            while (i < input.Length && char.IsWhiteSpace(input[i])) i++;
            if (i == input.Length) break;
            var value = new StringBuilder();
            bool quoted = false;
            while (i < input.Length && (quoted || !char.IsWhiteSpace(input[i])))
            {
                int slashes = 0;
                while (i < input.Length && input[i] == '\\') { slashes++; i++; }
                if (i < input.Length && input[i] == '"')
                {
                    value.Append('\\', slashes / 2);
                    if (slashes % 2 != 0) value.Append('"');
                    else if (quoted && i + 1 < input.Length && input[i + 1] == '"')
                    { value.Append('"'); i++; }
                    else quoted = !quoted;
                    i++;
                }
                else
                {
                    value.Append('\\', slashes);
                    if (i < input.Length && (quoted || !char.IsWhiteSpace(input[i])))
                        value.Append(input[i++]);
                }
            }
            result.Add(value.ToString());
        }
        return result.ToArray();
    }

    private static string EscapeQuoted(string value, bool closingQuote)
    {
        var output = new StringBuilder();
        int slashes = 0;
        foreach (char ch in value)
        {
            if (ch == '\\') { slashes++; continue; }
            output.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
            output.Append(ch);
            slashes = 0;
        }
        output.Append('\\', closingQuote ? slashes * 2 : slashes);
        return output.ToString();
    }

    public static string Quote(string value) =>
        value.Length == 0 || value.Any(char.IsWhiteSpace) || value.Contains('"')
            ? "\"" + EscapeQuoted(value, true) + "\"" : value;

    // Adjacent literal backslashes must not escape the opening quote of a
    // generated argument (for example C:\{0} where {0} contains a space).
    private static void AppendArgument(StringBuilder output, string value)
    {
        var encoded = Quote(value);
        if (encoded.StartsWith('"'))
        {
            int trailing = 0;
            for (int i = output.Length - 1; i >= 0 && output[i] == '\\'; i--) trailing++;
            output.Append('\\',trailing);
        }
        output.Append(encoded);
    }

    private static bool FollowedByQuote(string template, int index)
    {
        while (index < template.Length && template[index] == '\\') index++;
        return index < template.Length && template[index] == '"';
    }

    public static string Format(string? template, IEnumerable<string>? terms)
    {
        if (string.IsNullOrEmpty(template)) return "";
        return Expand(template, terms?.ToArray() ?? Array.Empty<string>()).Text;
    }

    public static int Count(string? template)
    {
        if (string.IsNullOrEmpty(template)) return 0;
        try { return Expand(template, Array.Empty<string>()).Count; }
        catch (FormatException) { return 0; }
    }

    public static bool HasWildcard(string? template)
    {
        if (string.IsNullOrEmpty(template)) return false;
        try { return Expand(template, Array.Empty<string>()).Wildcard; }
        catch (FormatException) { return false; }
    }

    public static int Rank(string? template, int termCount)
    {
        if (HasWildcard(template)) return 10;
        var count = Count(template);
        if (count == termCount) return 50;
        if (termCount > count) return 1;
        return Math.Max(11, 50 - (count - termCount));
    }

    private static (string Text, int Count, bool Wildcard) Expand(string template, string[] terms)
    {
        var output = new StringBuilder();
        bool quoted = false, wildcard = false;
        int maximum = -1, slashes = 0;
        for (int i = 0; i < template.Length; i++)
        {
            char c = template[i];
            if (c == '"' && slashes % 2 == 0) quoted = !quoted;
            slashes = c == '\\' ? slashes + 1 : 0;
            if (c == '{')
            {
                if (i + 1 < template.Length && template[i + 1] == '{')
                { output.Append('{'); i++; continue; }
                // Static script/JSON braces are not positional placeholders. Preserve them.
                if (i + 1 == template.Length || (!char.IsAsciiDigit(template[i + 1]) && template[i + 1] != '*'))
                { output.Append(c); continue; }
                int end = template.IndexOf('}', i + 1);
                if (end < 0) throw new FormatException("Unclosed placeholder.");
                string token = template.Substring(i + 1, end - i - 1);
                bool closes = FollowedByQuote(template,end + 1);
                if (token == "*")
                {
                    wildcard = true;
                    if (quoted) output.Append(EscapeQuoted(string.Join(" ",terms),closes));
                    else
                    {
                        for (int j = 0; j < terms.Length; j++)
                        {
                            if (j != 0) output.Append(' ');
                            AppendArgument(output,terms[j]);
                        }
                    }
                }
                else
                {
                    int separator = token.IndexOfAny(new[] { ',', ':' });
                    string indexText = separator < 0 ? token : token.Substring(0, separator);
                    if (!int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                        || index > 1024)
                        throw new FormatException("Invalid positional placeholder.");
                    maximum = Math.Max(maximum, index);
                    string value = index < terms.Length ? terms[index] : "";
                    // Preserve composite alignment/format syntax without allocating an array by index.
                    if (separator >= 0)
                    {
                        string suffix = token.Substring(separator);
                        if (suffix.StartsWith(","))
                        {
                            var alignmentText = suffix.Substring(1).Split(':')[0].Trim();
                            if (!int.TryParse(alignmentText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int alignment) || alignment < -4096 || alignment > 4096)
                                throw new FormatException("Invalid alignment.");
                        }
                        value = string.Format(CultureInfo.InvariantCulture, "{0" + suffix + "}", value);
                    }
                    if (index < terms.Length || value.Length > 0)
                    {
                        if (quoted) output.Append(EscapeQuoted(value,closes));
                        else AppendArgument(output,value);
                    }
                }
                i = end;
            }
            else if (c == '}')
            {
                if (i + 1 < template.Length && template[i + 1] == '}') i++;
                output.Append('}');
            }
            else output.Append(c);
        }
        return (output.ToString(), maximum + 1, wildcard);
    }
}
