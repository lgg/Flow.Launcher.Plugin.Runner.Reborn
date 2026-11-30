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

    internal const int MaximumCommandLineLength = 32767;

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
        int count;
        try
        {
            var parsed=Expand(template ?? "",Array.Empty<string>());
            if (parsed.Wildcard) return 10;
            count=parsed.Count;
        }
        catch (FormatException) { return 1; }
        if (count == termCount) return 50;
        if (termCount > count) return 1;
        return Math.Max(11, 50 - (count - termCount));
    }

    internal sealed record BatchExpansion(string Arguments,Dictionary<string,string> Environment);

    internal static BatchExpansion FormatBatch(string? template,IEnumerable<string>? terms)
    {
        var environment=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        long environmentLength=0;
        var expanded=Expand(template ?? "",terms?.ToArray() ?? Array.Empty<string>(),(value,quoted)=>
        {
            if (value.IndexOfAny(new[]{'"','\r','\n','\0'})>=0)
                throw new FormatException("Batch-file arguments cannot safely contain embedded quotes or line breaks. Use a direct executable or a script designed for that input.");
            // cmd.exe may treat an empty environment variable as undefined.
            // Emit an actual empty argument rather than an unresolved %NAME%.
            if (value.Length==0) return quoted ? "" : "\"\"";
            if (environment.Count>=1025) throw new FormatException("Too many batch arguments.");
            var key=BatchEnvironment.ArgumentPrefix+environment.Count.ToString(CultureInfo.InvariantCulture);
            environmentLength+=key.Length+value.Length+2L;
            if (environmentLength>32767) throw new FormatException("Batch argument environment is too large.");
            environment.Add(key,value);
            bool wrap=!quoted && (value.Length==0 || value.Any(char.IsWhiteSpace) ||
                value.IndexOfAny(new[]{'&','|','<','>','^','(',')','%','!'})>=0);
            var reference="%"+key+"%";
            return wrap ? "\""+reference+"\"" : reference;
        });
        BatchEnvironment.Validate(environment);
        return new(expanded.Text,environment);
    }

    private static (string Text, int Count, bool Wildcard) Expand(string template, string[] terms,Func<string,bool,string>? batchValue=null)
    {
        if (template.IndexOf('\0')>=0 || terms.Any(t=>t.IndexOf('\0')>=0))
            throw new FormatException("Command lines cannot contain a NUL character.");
        if (template.Length > MaximumCommandLineLength || terms.Any(t => t.Length > MaximumCommandLineLength))
            throw new FormatException("Command line exceeds the Windows length limit.");

        var output = new StringBuilder();
        bool quoted = false, wildcard = false;
        int maximum = -1;
        int rawSlashes = 0, valueSlashes = 0;

        void CheckLength()
        {
            if (output.Length > MaximumCommandLineLength)
                throw new FormatException("Expanded command line exceeds the Windows length limit.");
        }

        // Raw template escapes are retained. A value's backslashes, however, must
        // be doubled before a subsequent quote to keep them literal.
        void Raw(char ch)
        {
            if (ch == '\\') { rawSlashes++; output.Append(ch); return; }
            if (ch == '"')
            {
                if (batchValue==null) output.Append('\\',valueSlashes);
                if (batchValue!=null || rawSlashes % 2 == 0) quoted = !quoted;
            }
            output.Append(ch);
            rawSlashes = valueSlashes = 0;
        }

        void Value(string value)
        {
            if (batchValue!=null)
            {
                output.Append(batchValue(value,quoted));
                rawSlashes=valueSlashes=0;
                CheckLength();
                return;
            }
            // The template's slash run before a nonempty placeholder is literal,
            // not an escape of a quote introduced by the placeholder.
            if (value.Length != 0)
            {
                valueSlashes += rawSlashes;
                rawSlashes = 0;
            }

            if (quoted)
            {
                foreach (char ch in value)
                {
                    if (ch == '\\') { output.Append(ch); valueSlashes++; continue; }
                    if (ch == '"') output.Append('\\',valueSlashes + 1);
                    output.Append(ch);
                    valueSlashes = rawSlashes = 0;
                }
            }
            else
            {
                string encoded = Quote(value);
                if (encoded.StartsWith('"'))
                {
                    output.Append('\\',valueSlashes + rawSlashes);
                    output.Append(encoded);
                    valueSlashes = rawSlashes = 0;
                }
                else
                {
                    output.Append(encoded);
                    foreach (char ch in encoded)
                    {
                        if (ch == '\\') valueSlashes++;
                        else valueSlashes = rawSlashes = 0;
                    }
                }
            }
            CheckLength();
        }

        for (int i = 0; i < template.Length; i++)
        {
            char c = template[i];
            if (c == '{')
            {
                // Escape only a placeholder-shaped double-brace expression. Raw
                // JSON and script blocks can legitimately contain consecutive braces.
                if (i + 2 < template.Length && template[i + 1] == '{' &&
                    (char.IsAsciiDigit(template[i + 2]) || template[i + 2] == '*'))
                {
                    int escapedEnd = template.IndexOf("}}",i + 2,StringComparison.Ordinal);
                    if (escapedEnd >= 0)
                    {
                        for (int j = i + 1; j <= escapedEnd; j++) Raw(template[j]);
                        i = escapedEnd + 1;
                        continue;
                    }
                }
                // Static script/JSON braces are not positional placeholders.
                if (i + 1 == template.Length || (!char.IsAsciiDigit(template[i + 1]) && template[i + 1] != '*'))
                { Raw(c); continue; }
                int end = template.IndexOf('}', i + 1);
                if (end < 0) throw new FormatException("Unclosed placeholder.");
                string token = template.Substring(i + 1, end - i - 1);
                if (token == "*")
                {
                    wildcard = true;
                    if (quoted)
                    {
                        for (int j = 0; j < terms.Length; j++)
                        {
                            if (j != 0) Value(" ");
                            Value(terms[j]);
                        }
                    }
                    else
                    {
                        for (int j = 0; j < terms.Length; j++)
                        {
                            if (j != 0) Raw(' ');
                            Value(terms[j]);
                        }
                    }
                }
                else
                {
                    int separator = token.IndexOfAny(new[] { ',', ':' });
                    string indexText = separator < 0 ? token : token.Substring(0, separator);
                    if (!int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out int index) || index > 1024)
                        throw new FormatException("Invalid positional placeholder.");
                    maximum = Math.Max(maximum, index);
                    string value = index < terms.Length ? terms[index] : "";
                    if (separator >= 0)
                    {
                        string suffix = token.Substring(separator);
                        if (suffix.StartsWith(","))
                        {
                            var alignmentText = suffix.Substring(1).Split(':')[0].Trim();
                            if (!int.TryParse(alignmentText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int alignment) ||
                                alignment < -4096 || alignment > 4096)
                                throw new FormatException("Invalid alignment.");
                        }
                        value = string.Format(CultureInfo.InvariantCulture, "{0" + suffix + "}", value);
                    }
                    if (index < terms.Length || value.Length > 0) Value(value);
                }
                i = end;
            }
            else Raw(c);
            CheckLength();
        }
        // A trailing backslash without a following quote remains literal.
        return (output.ToString(), maximum + 1, wildcard);
    }
}
