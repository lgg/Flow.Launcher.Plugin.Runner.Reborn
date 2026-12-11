using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace Flow.Launcher.Plugin.Runner.Reborn.WebSearch;

internal sealed class WebSearchEngine
{
    internal static readonly string[] Providers={"Google","Baidu","Bing","DuckDuckGo"};
    private const int MaxSettingsBytes=8*1024*1024;
    private readonly PluginInitContext _context;
    private readonly string _file;
    private WebSettings _active=new();
    private bool _loadFailed;
    private WebSettings? _pendingDraft;
    internal WebSettings EditDraft() => (_pendingDraft ?? Volatile.Read(ref _active)).Copy();
    internal void RememberDraft(WebSettings? draft) => _pendingDraft=draft?.Copy();
    internal WebSearchEngine(PluginInitContext context)
    {
        _context=context;
        _file=Path.Combine(context.CurrentPluginMetadata.PluginSettingsDirectoryPath,"WebSearch.json");
        if (!File.Exists(_file)) return;
        try { _active=Read(_file,false); }
        catch (Exception ex) { _loadFailed=true; Warn("Web search settings could not be loaded: "+ex.Message); }
    }

    private void Warn(string message)
    {
        try { _context.API.LogWarn(nameof(WebSearchEngine),message); }
        catch(Exception) { }
    }

    internal WebSettings Draft() => Volatile.Read(ref _active).Copy();
    internal bool LoadFailed => _loadFailed;
    internal bool Enabled => Volatile.Read(ref _active).Enabled;
    internal WebSettings Snapshot() => Volatile.Read(ref _active);
    internal string? BuiltInSettings
    {
        get
        {
            var parent=Path.GetDirectoryName(Path.GetDirectoryName(_file));
            var path=Path.Combine(parent??"", "Flow.Launcher.Plugin.WebSearch","Settings.json");
            return File.Exists(path)?path:null;
        }
    }

    internal static bool ValidUrl(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        !value.Any(char.IsControl) &&
        Uri.TryCreate(value.Replace("{q}","query"),UriKind.Absolute,out var uri) &&
        (uri.Scheme==Uri.UriSchemeHttp || uri.Scheme==Uri.UriSchemeHttps) && !string.IsNullOrWhiteSpace(uri.Host);

    internal static bool ValidSource(SearchSource? source) =>
        source!=null && !string.IsNullOrWhiteSpace(source.Title) &&
        !string.IsNullOrWhiteSpace(source.ActionKeyword) &&
        !source.ActionKeyword.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)||c=='"') &&
        ValidUrl(source.Url);

    internal static string Expand(string template,string text) => template.Replace("{q}",Uri.EscapeDataString(text),StringComparison.Ordinal);

    internal static void Validate(WebSettings settings)
    {
        if (settings.SearchSources==null || settings.SearchSources.Any(s=>!ValidSource(s)))
            throw new InvalidDataException("Every search source needs a title, a single-word keyword and an HTTP(S) URL. Use {q} for the encoded query.");
        if (settings.MaxSuggestions<1 || settings.MaxSuggestions>1000 || !Providers.Contains(settings.Suggestion,StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a supported suggestion provider and a limit between 1 and 1000.");
        foreach(var source in settings.SearchSources)
        {
            if (string.IsNullOrWhiteSpace(source.Icon) || Path.GetFileName(source.Icon)!=source.Icon || source.Icon.Contains(':') ||
                source.Icon=="." || source.Icon==".." || source.Icon.Any(char.IsControl))
                throw new InvalidDataException("Invalid icon name.");
        }
    }

    internal static WebSettings Read(string path,bool import)
    {
        using var stream=File.OpenRead(path);
        if (stream.Length>MaxSettingsBytes) throw new InvalidDataException("Web search settings exceed 8 MB.");
        using var doc=JsonDocument.Parse(stream);
        if (doc.RootElement.ValueKind!=JsonValueKind.Object || !doc.RootElement.TryGetProperty("SearchSources",out var sources) ||
            sources.ValueKind!=JsonValueKind.Array) throw new InvalidDataException("This is not a Web Searches settings file.");
        var loaded=doc.RootElement.Deserialize<WebSettings>() ?? throw new InvalidDataException("Empty settings.");
        Validate(loaded);
        if (import) loaded.Enabled=true;
        return loaded;
    }

    internal WebSettings Import(string path)
    {
        var settings=Read(path,true);
        foreach(var source in settings.SearchSources.Where(s=>s.CustomIcon))
        {
            var name=Path.GetFileName(source.Icon);
            var custom=Path.Combine(Path.GetDirectoryName(path)??"", "CustomIcons",name);
            var own=Path.Combine(Path.GetDirectoryName(path)??"", "Icons",name);
            try
            {
                if (File.Exists(custom)) source.Icon=StoreIcon(custom);
                else if (File.Exists(own)) source.Icon=StoreIcon(own);
                else throw new FileNotFoundException("Imported icon unavailable.");
            }
            catch(Exception ex) when(ex is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException or FormatException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            { source.Icon="web_search.png"; source.CustomIcon=false; Warn("Imported icon unavailable: "+name); }
        }
        return settings;
    }

    internal static string StoreIcon(string path)
    {
        var ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext is ".png" or ".ico" or ".exe") return Path.GetFileName(CommandIconService.StoreIcon(path));
        if(ext is not (".jpg" or ".jpeg" or ".gif" or ".bmp"))
            throw new InvalidDataException("Choose a supported image or executable.");
        using var stream=File.OpenRead(path);
        if(stream.Length>16*1024*1024) throw new InvalidDataException("Icon image exceeds 16 MB.");
        var decoder=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,
            System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation, System.Windows.Media.Imaging.BitmapCacheOption.None);
        if(decoder.Frames.Count==0) throw new InvalidDataException("No image frames.");
        var frame=decoder.Frames[0];
        if(!CommandIconService.ValidSize(frame.PixelWidth,frame.PixelHeight))
            throw new InvalidDataException("Icon dimensions exceed the supported limit.");
        var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".png");
        try
        {
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(frame);
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) encoder.Save(output);
            return Path.GetFileName(CommandIconService.StoreIcon(temp));
        }
        finally { if(File.Exists(temp))File.Delete(temp); }
    }

    internal void Save(WebSettings settings)
    {
        Validate(settings);
        var confirmed=settings.Copy();
        var data=JsonSerializer.SerializeToUtf8Bytes(confirmed,new JsonSerializerOptions{WriteIndented=true});
        if(data.Length>MaxSettingsBytes) throw new InvalidDataException("Web search settings exceed 8 MB.");
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        if(_loadFailed && File.Exists(_file)) File.Copy(_file,_file+".recovery-"+Guid.NewGuid().ToString("N"));
        var temp=_file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { output.Write(data); output.Flush(true); }
            File.Move(temp,_file,true);
            Volatile.Write(ref _active,confirmed);
            _loadFailed=false;
            _pendingDraft=null;
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        try { _context.API.ReQuery(); } catch(Exception ex) { Warn("Saved web search settings but could not refresh: "+ex.Message); }
    }

    internal sealed record Match(SearchSource Source,string Text,bool Explicit,string Prefix);
    internal static List<Match> MatchSources(WebSettings settings,string? search,string? actionKeyword)
    {
        var matches=new List<Match>();
        if(!settings.Enabled) return matches;
        search=(search??"").Trim();
        if(search.Length>32767 || search.Any(c=>c=='\0'))return matches;
        actionKeyword=actionKeyword??"";
        var firstSpace=search.IndexOfAny(new[]{' ','\t'});
        var first=firstSpace<0?search:search[..firstSpace];
        var rest=firstSpace<0?"":search[(firstSpace+1)..].TrimStart();
        foreach(var source in settings.SearchSources.Where(s=>s.Enabled && s.ActionKeyword!="*"))
        {
            if(actionKeyword.Length==0 && string.Equals(source.ActionKeyword,first,StringComparison.OrdinalIgnoreCase))
                matches.Add(new(source,rest,true,source.ActionKeyword));
            else if(actionKeyword.Length>0 && string.Equals(source.ActionKeyword,actionKeyword,StringComparison.OrdinalIgnoreCase))
                matches.Add(new(source,search,true,actionKeyword));
        }
        if(actionKeyword.Length==0 && search.Length>0 && !Path.IsPathFullyQualified(search) && !search.StartsWith(@"\\",StringComparison.Ordinal))
            foreach(var source in settings.SearchSources.Where(s=>s.Enabled && s.ActionKeyword=="*"))
                matches.Add(new(source,search,false,""));
        return matches;
    }

    internal static bool IsExplicitSearchWithTerms(WebSettings settings,Query query)
    {
        if(!string.IsNullOrEmpty(query.ActionKeyword)) return false;
        return MatchSources(settings,query.Search,query.ActionKeyword).Any(m=>m.Explicit && m.Text.Length>0);
    }

    internal string IconFor(SearchSource source)
    {
        if(source.CustomIcon) return CommandIconService.ResolveCustom("Icons/"+source.Icon) ?? "Images/globe.png";
        var relative="Images/WebSearch/"+source.Icon;
        var directory=_context.CurrentPluginMetadata.PluginDirectory;
        return !string.IsNullOrWhiteSpace(directory) && File.Exists(Path.Combine(directory,relative))?relative:"Images/globe.png";
    }

    private sealed record LinkData(string Url);
    private bool Current(SearchSource s)
    {
        var active=Volatile.Read(ref _active);
        return active.Enabled && active.SearchSources.Any(x=>x.Enabled && x.Title==s.Title &&
            x.ActionKeyword==s.ActionKeyword && x.Url==s.Url && x.IsPrivateMode==s.IsPrivateMode);
    }

    private Result Build(Match match,string text,bool suggestion,bool preferExplicit)
    {
        var s=match.Source;
        var prefix=match.Prefix;
        var score=match.Explicit?(suggestion?52:preferExplicit?160:54):(suggestion?48:50);
        if(text.Length==0)
            return new Result
            {
                Title="Search "+s.Title, IcoPath=IconFor(s), Score=score,
                AutoCompleteText=prefix+" ", Action=_=>{if(Current(s))_context.API.ChangeQuery(prefix+" ");return false;}
            };
        var url=Expand(s.Url,text);
        return new Result
        {
            Title=text,SubTitle="Search "+s.Title,IcoPath=IconFor(s),Score=score,
            AutoCompleteText=string.IsNullOrEmpty(prefix)?text:prefix+" "+text,
            ContextData=new LinkData(url),
            Action=_=>{
                if(!Current(s))return false;
                _context.API.OpenWebUrl(url,s.IsPrivateMode);return true;}
        };
    }

    internal List<Result> ContextMenus(Result selected)
    {
        if(selected?.ContextData is not LinkData data) return new();
        return new(){new Result{Title="Copy URL",IcoPath="Images/WebSearch/copylink.png",
            Action=_=>{_context.API.CopyToClipboard(data.Url);return true;}}};
    }

    internal async Task<List<Result>> SearchAsync(WebSettings settings,Query query,List<Result> commandResults,Action<List<Result>>? update,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var matches=MatchSources(settings,query.Search,query.ActionKeyword);
        var results=new List<Result>(commandResults);
        foreach(var m in matches) results.Add(Build(m,m.Text,false,settings.PreferExplicitSearch));
        if(!settings.EnableSuggestion || matches.Count==0 || matches.Any(m=>m.Explicit && m.Source.IsPrivateMode)) return results;
        var groups=matches.Where(m=>m.Text.Length>0 && !m.Source.IsPrivateMode)
            .GroupBy(m=>m.Text,StringComparer.Ordinal).ToArray();
        if(groups.Length==0) return results;
        token.ThrowIfCancellationRequested();
        update?.Invoke(new List<Result>(results));
        await Task.Delay(300,token).ConfigureAwait(false);
        foreach(var group in groups)
        {
            token.ThrowIfCancellationRequested();
            var suggestions=await SuggestionsAsync(settings.Suggestion,group.Key,token).ConfigureAwait(false);
            foreach(var m in group)
                foreach(var suggestion in suggestions.Where(x=>x!=m.Text).Take(settings.MaxSuggestions))
                    results.Add(Build(m,suggestion,true,settings.PreferExplicitSearch));
        }
        token.ThrowIfCancellationRequested();
        return results;
    }

    internal static string SuggestionUrl(string provider,string text)
    {
        var url=provider.ToLowerInvariant() switch
        {
            "google"=>"https://www.google.com/complete/search?output=chrome&q=",
            "baidu"=>"https://suggestion.baidu.com/su?json=1&wd=",
            "bing"=>"https://api.bing.com/qsonhs.aspx?q=",
            "duckduckgo"=>"https://duckduckgo.com/ac/?type=list&q=",
            _=>throw new ArgumentException("Unsupported suggestion provider.")
        };
        return url+Uri.EscapeDataString(text);
    }

    internal static string[] ParseSuggestions(string provider,string payload)
    {
        if(string.IsNullOrWhiteSpace(payload)) return Array.Empty<string>();
        if(provider.Equals("Baidu",StringComparison.OrdinalIgnoreCase))
        {
            var start=payload.IndexOf('(');var end=payload.LastIndexOf(')');
            if(start<0 || end<=start) return Array.Empty<string>();
            payload=payload[(start+1)..end];
        }
        using var doc=JsonDocument.Parse(payload);
        var root=doc.RootElement;
        IEnumerable<JsonElement> items;
        if(provider.Equals("Baidu",StringComparison.OrdinalIgnoreCase))
            items=root.GetProperty("s").EnumerateArray();
        else if(provider.Equals("Bing",StringComparison.OrdinalIgnoreCase))
        {
            var a=root.GetProperty("AS");
            if(a.GetProperty("FullResults").GetInt32()==0) return Array.Empty<string>();
            items=a.GetProperty("Results").EnumerateArray().SelectMany(r=>r.GetProperty("Suggests").EnumerateArray().Select(x=>x.GetProperty("Txt")));
        }
        else
        {
            if(root.ValueKind!=JsonValueKind.Array || root.GetArrayLength()<2) return Array.Empty<string>();
            items=root[1].EnumerateArray();
        }
        return items.Where(x=>x.ValueKind==JsonValueKind.String).Select(x=>x.GetString()!)
            .Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
    }

    private async Task<string[]> SuggestionsAsync(string provider,string text,CancellationToken token)
    {
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            var data=await _context.API.HttpGetStringAsync(SuggestionUrl(provider,text),timeout.Token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return data.Length<=MaxSettingsBytes?ParseSuggestions(provider,data):Array.Empty<string>();
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) { throw; }
        catch(Exception ex)
        {
            Warn("Web suggestions unavailable: "+ex.GetType().Name);
            return Array.Empty<string>();
        }
    }
}
