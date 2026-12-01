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
    public static string[] Parse(string? input) => ParseCore(input,char.IsWhiteSpace);

    // Flow query input accepts general whitespace, but Windows argv only uses
    // space and tab as delimiters. Inspect already formatted native arguments
    // with the latter grammar, not the interactive query grammar.
    internal static string[] ParseNative(string? input) => ParseCore(input,c=>c is ' ' or '\t');

    private static string[] ParseCore(string? input,Func<char,bool> separator)
    {
        if (string.IsNullOrEmpty(input)) return Array.Empty<string>();
        var result=new List<string>();
        int i=0;
        while (i<input.Length)
        {
            while (i<input.Length && separator(input[i])) i++;
            if (i==input.Length) break;
            result.Add(ReadArgument(input,ref i,separator,out _));
        }
        return result.ToArray();
    }

    private static string ReadArgument(string input,ref int i,Func<char,bool> separator,out bool hadSyntaxQuote)
    {
        var value=new StringBuilder();
        bool quoted=false;
        hadSyntaxQuote=false;
        while (i<input.Length && (quoted || !separator(input[i])))
        {
            int slashes=0;
            while (i<input.Length && input[i]=='\\') { slashes++;i++; }
            if (i<input.Length && input[i]=='"')
            {
                value.Append('\\',slashes/2);
                if (slashes%2!=0) value.Append('"');
                else
                {
                    hadSyntaxQuote=true;
                    if (quoted && i+1<input.Length && input[i+1]=='"')
                    { value.Append('"');i++; }
                    else quoted=!quoted;
                }
                i++;
            }
            else
            {
                value.Append('\\',slashes);
                if (i<input.Length && (quoted || !separator(input[i]))) value.Append(input[i++]);
            }
        }
        return value.ToString();
    }

    private static string EscapeQuoted(string value)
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
        // Every caller encloses the result in double quotes.
        output.Append('\\', slashes * 2);
        return output.ToString();
    }

    public static string Quote(string value) =>
        value.Length == 0 || value.Any(char.IsWhiteSpace) || value.Contains('"')
            ? "\"" + EscapeQuoted(value) + "\"" : value;

    internal const int MaximumCommandLineLength = 32767;

    public static string Format(string? template,IEnumerable<string>? terms)
    {
        if (string.IsNullOrEmpty(template)) return "";
        // Substitute opaque markers first, then render each affected argv token
        // once. Independent quoted substitutions can otherwise produce adjacent
        // closing/opening quotes that Windows interprets as a literal quote.
        if (template.Length>MaximumCommandLineLength) throw new FormatException("Command line exceeds the Windows length limit.");
        // Keep the marker short, but ensure literal input cannot be mistaken for it.
        string marker="\uE000";
        if (template.Contains(marker,StringComparison.Ordinal))
            marker="\uE000"+Guid.NewGuid().ToString("N");
        const char endMarker='\uE001';
        var values=new List<(string Value,bool Missing)>();
        long substitutedLength=0;
        var marked=Expand(template,terms?.ToArray() ?? Array.Empty<string>(),(value,_,missing) =>
        {
            var token=marker+values.Count.ToString(CultureInfo.InvariantCulture)+endMarker;
            // The marker is shorter than many aligned/repeated substitutions.
            // Limit the actual retained values before building the marker string.
            substitutedLength+=value.Length;
            if (substitutedLength>MaximumCommandLineLength)
                throw new FormatException("Expanded command line exceeds the Windows length limit.");
            values.Add((value,missing));
            return token;
        },maximumExpandedLength:MaximumCommandLineLength*40).Text;
        if (values.Count==0) return marked;

        static bool WindowsSeparator(char c) => c is ' ' or '\t';
        var output=new StringBuilder();
        int i=0;
        while (i<marked.Length)
        {
            if (WindowsSeparator(marked[i])) { output.Append(marked[i++]); continue; }
            int start=i;
            var decoded=ReadArgument(marked,ref i,WindowsSeparator,out bool quoted);
            if (!decoded.Contains(marker,StringComparison.Ordinal))
            {
                output.Append(marked,start,i-start);
                continue;
            }

            var token=new StringBuilder();
            int offset=0;
            bool hasPresentValue=false;
            while (offset<decoded.Length)
            {
                int next=decoded.IndexOf(marker,offset,StringComparison.Ordinal);
                if (next<0) { token.Append(decoded,offset,decoded.Length-offset);break; }
                token.Append(decoded,offset,next-offset);
                int numberStart=next+marker.Length;
                int index=ReadMarkerIndex(decoded,numberStart,endMarker,values.Count,out int end);
                token.Append(values[index].Value);
                hasPresentValue|=!values[index].Missing;
                if (token.Length>MaximumCommandLineLength) throw new FormatException("Expanded argument is too long.");
                offset=end+1;
            }
            string literal=token.ToString();
            // A token made solely of absent unquoted placeholders is omitted;
            // explicit empty input and literal quotes still denote an argument.
            if (literal.Length==0 && !quoted && !hasPresentValue) continue;
            output.Append(quoted ? "\""+EscapeQuoted(literal)+"\"" : Quote(literal));
            if (output.Length>MaximumCommandLineLength) throw new FormatException("Expanded command line exceeds the Windows length limit.");
        }
        if (output.Length>MaximumCommandLineLength) throw new FormatException("Expanded command line exceeds the Windows length limit.");
        return output.ToString();
    }

    // Validate the decoded opaque token before indexing the substitution table.
    // Keeping this parser separate makes the invariant and its error contract explicit.
    internal static int ReadMarkerIndex(string decoded,int numberStart,char endMarker,int count,out int end)
    {
        end=decoded.IndexOf(endMarker,numberStart);
        if (end<0) throw new FormatException("Invalid argument marker.");
        var digits=decoded.AsSpan(numberStart,end-numberStart);
        // TryParse accepts some noncanonical representations (including
        // trailing NULs); generated marker indices never contain them.
        if (!int.TryParse(digits,NumberStyles.None,CultureInfo.InvariantCulture,out int index) ||
            index>=count || !digits.SequenceEqual(index.ToString(CultureInfo.InvariantCulture).AsSpan()))
            throw new FormatException("Invalid argument marker.");
        return index;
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
        BatchEnvironment.ValidateTemplate(template);
        var environment=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        long environmentLength=0;
        var expanded=Expand(template ?? "",terms?.ToArray() ?? Array.Empty<string>(),(value,quoted,_)=>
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
            // Batch positional parameters use cmd delimiters in addition to
            // Windows argv whitespace. Keep a value containing comma, semicolon
            // or equals intact even if it has no shell operators or spaces.
            bool wrap=!quoted && (value.Any(char.IsWhiteSpace) ||
                value.IndexOfAny(new[]{'&','|','<','>','^','(',')','%','!',',',';','='})>=0);
            var reference="%"+key+"%";
            return wrap ? "\""+reference+"\"" : reference;
        },shellSyntax:true);
        BatchEnvironment.Validate(environment);
        return new(expanded.Text,environment);
    }

    private static (string Text, int Count, bool Wildcard) Expand(string template, string[] terms,Func<string,bool,bool,string>? substitute=null,bool shellSyntax=false,int maximumExpandedLength=MaximumCommandLineLength)
    {
        if (template.IndexOf('\0')>=0 || terms.Any(t=>t.IndexOf('\0')>=0))
            throw new FormatException("Command lines cannot contain a NUL character.");
        if (template.Length > MaximumCommandLineLength || terms.Any(t => t.Length > MaximumCommandLineLength))
            throw new FormatException("Command line exceeds the Windows length limit.");

        var output = new StringBuilder();
        bool quoted = false, wildcard = false;
        int maximum = -1;
        int rawSlashes=0;
        bool escapedByCaret=false;

        void CheckLength()
        {
            // Format uses bounded opaque markers, which can be larger than
            // the actual argv. Only the final renderer enforces the OS limit.
            if (output.Length>maximumExpandedLength) throw new FormatException("Expanded argument template is too long.");
        }

        void Raw(char ch)
        {
            if (shellSyntax)
            {
                if (ch=='"' && !escapedByCaret) quoted=!quoted;
                if (ch=='^' && !quoted && !escapedByCaret) escapedByCaret=true;
                else escapedByCaret=false;
            }
            else
            {
                if (ch=='"' && rawSlashes%2==0) quoted=!quoted;
                rawSlashes=ch=='\\' ? rawSlashes+1 : 0;
            }
            output.Append(ch);
        }

        void Value(string value,bool missing=false)
        {
            // The placeholder entry validates an unescaped caret before any
            // values are emitted (including empty wildcards). Raw separators
            // and Value itself clear that state; no second check is necessary.
            output.Append(substitute==null ? value : substitute(value,quoted,missing));
            rawSlashes=0;
            escapedByCaret=false;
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
                // Reject the unsafe template itself, even when the query
                // has no values. Settings validation also uses an empty query.
                if (shellSyntax && escapedByCaret)
                    throw new FormatException("A batch placeholder cannot directly follow an unescaped caret outside quotes.");
                if (token == "*")
                {
                    wildcard = true;
                    // Keep absent substitutions as markers until token decoding.
                    // Removing one here could join separate quoted spans or make
                    // a preceding backslash escape an otherwise syntactic quote.
                    if (terms.Length==0 && !shellSyntax && substitute!=null)
                        Value("",missing:true);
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
                    else if (!shellSyntax && substitute!=null) Value("",missing:true);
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
