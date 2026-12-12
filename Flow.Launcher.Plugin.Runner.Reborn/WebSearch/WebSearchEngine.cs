using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace Flow.Launcher.Plugin.Runner.Reborn.WebSearch;

internal sealed class WebSearchEngine
{
    internal static readonly string[] Providers={"Google","Baidu","Bing","DuckDuckGo"};
    private const int MaxSettingsBytes=8*1024*1024;
    internal const int MaxWebResults=200;
    internal const int MaxUrlLength=32767;
    private static readonly SemaphoreSlim ImportGate=new(1,1);
    private readonly PluginInitContext _context;
    private readonly string _file;
    private static readonly object SaveGate=new();
    private WebSettings _active=new(){Revision=0};
    private CancellationTokenSource _generation=new();
    private string? _fileFingerprint;
    private volatile bool _loadFailed;
    internal event EventHandler<EventArgs>? SettingsChanged;
    internal long? Revision=>Volatile.Read(ref _active).Revision;
    private readonly List<WebSettings> _pendingDrafts=new();
    internal WebSettings EditDraft()
    {
        lock(SaveGate)
        {
            if(_pendingDrafts.Count>0)
            {
                var draft=_pendingDrafts[^1];
                _pendingDrafts.RemoveAt(_pendingDrafts.Count-1);
                var recovered=draft.Copy();recovered.EditorId=Guid.NewGuid();return recovered;
            }
            var fresh=_active.Copy();fresh.EditorId=Guid.NewGuid();return fresh;
        }
    }

    internal void RememberDraft(WebSettings draft)
    {
        lock(SaveGate)
        {
            _pendingDrafts.RemoveAll(x=>x.EditorId==draft.EditorId);
            _pendingDrafts.Add(draft.Copy());
        }
    }

    internal void ForgetDraft(Guid editorId)
    {
        lock(SaveGate) _pendingDrafts.RemoveAll(x=>x.EditorId==editorId);
    }
    internal WebSearchEngine(PluginInitContext context)
    {
        _context=context;
        _file=Path.Combine(context.CurrentPluginMetadata.PluginSettingsDirectoryPath,"WebSearch.json");
        if (!File.Exists(_file)) return;
        try
        {
            _active=ReadSnapshot(_file,out _fileFingerprint); _active.Revision=0;
        }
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

    private static bool ValidText(string? value)
    {
        if(value==null)return false;
        try { new UTF8Encoding(false,true).GetByteCount(value);return true; }
        catch(EncoderFallbackException){return false;}
    }

    private static bool TryHttpUrl(string value,out Uri? uri) =>
        Uri.TryCreate(value,UriKind.Absolute,out uri) &&
        (uri.Scheme==Uri.UriSchemeHttp || uri.Scheme==Uri.UriSchemeHttps) &&
        !string.IsNullOrWhiteSpace(uri.Host) && string.IsNullOrEmpty(uri.UserInfo) &&
        !value.Any(char.IsControl);

    internal static bool ValidUrl(string? value)
    {
        if(string.IsNullOrWhiteSpace(value) || value.Length>MaxUrlLength || !ValidText(value))return false;
        if(!TryReplaceBounded(value,"reborn-query-marker",out var a) ||
            !TryReplaceBounded(value,"another-query-marker",out var b) ||
            !TryHttpUrl(a,out var first) || !TryHttpUrl(b,out var second))return false;
        return first!.Scheme==second!.Scheme && first.IdnHost==second.IdnHost && first.Port==second.Port;
    }

    internal static bool TryReplaceBounded(string template,string replacement,out string result)
    {
        result="";
        if(template.Length>MaxUrlLength || replacement.Length>MaxUrlLength)return false;
        long length=template.Length;
        int offset=0;
        while((offset=template.IndexOf("{q}",offset,StringComparison.Ordinal))>=0)
        {
            length+=replacement.Length-3L;
            if(length>MaxUrlLength)return false;
            offset+=3;
        }
        result=template.Replace("{q}",replacement,StringComparison.Ordinal);
        return true;
    }

    internal static bool TryExpand(string template,string text,out string url)
    {
        url="";
        if(text.Length>MaxUrlLength || !ValidUrl(template) || !ValidText(text))return false;
        if(!TryReplaceBounded(template,Uri.EscapeDataString(text),out var candidate))return false;
        if(!TryHttpUrl(candidate,out var target) || !TryHttpUrl(template.Replace("{q}","reborn-query-marker"),out var baseline))return false;
        if(target!.Scheme!=baseline!.Scheme || target.IdnHost!=baseline.IdnHost || target.Port!=baseline.Port)return false;
        url=candidate;return true;
    }

    internal static bool ValidSource(SearchSource? source) =>
        source!=null && ValidText(source.Title) && ValidText(source.ActionKeyword) && !string.IsNullOrWhiteSpace(source.Title) &&
        !string.IsNullOrWhiteSpace(source.ActionKeyword) &&
        !source.ActionKeyword.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)||c=='"') &&
        ValidUrl(source.Url);

    internal static string Expand(string template,string text) => TryExpand(template,text,out var url) ? url : throw new InvalidDataException("Invalid expanded web URL.");

    internal static void Validate(WebSettings settings)
    {
        if (settings.SearchSources==null || settings.SearchSources.Any(s=>!ValidSource(s)))
            throw new InvalidDataException("Every search source needs a title, a single-word keyword and an HTTP(S) URL. Use {q} for the encoded query.");
        if (settings.MaxSuggestions<1 || settings.MaxSuggestions>1000 || !Providers.Contains(settings.Suggestion,StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a supported suggestion provider and a limit between 1 and 1000.");
        foreach(var source in settings.SearchSources)
        {
            if (!ValidText(source.Icon) || string.IsNullOrWhiteSpace(source.Icon) || Path.GetFileName(source.Icon)!=source.Icon || source.Icon.Contains(':') ||
                source.Icon=="." || source.Icon==".." || source.Icon.Any(char.IsControl))
                throw new InvalidDataException("Invalid icon name.");
        }
    }

    private static string CanonicalProvider(string provider) => Providers.Single(p=>string.Equals(p,provider,StringComparison.OrdinalIgnoreCase));

    private static string? Fingerprint(string path)
    {
        if(!File.Exists(path))return null;
        using var stream=File.OpenRead(path);
        // Hash even an oversized damaged file without loading it into memory.
        // Read() independently enforces the JSON limit; recovery must still
        // compare the original content before replacing and backing it up.
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void ValidateJson(JsonElement node)
    {
        if(node.ValueKind==JsonValueKind.Object)
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var property in node.EnumerateObject())
            {
                if(!ValidText(property.Name) || !names.Add(property.Name))throw new InvalidDataException("Duplicate or invalid JSON property.");
                ValidateJson(property.Value);
            }
        }
        else if(node.ValueKind==JsonValueKind.Array)
            foreach(var item in node.EnumerateArray())ValidateJson(item);
        else if(node.ValueKind==JsonValueKind.String && !ValidText(node.GetString()))
            throw new InvalidDataException("Invalid Unicode in web search settings.");
    }

    internal static WebSettings ReadSnapshot(string path,out string? fingerprint,Action? afterHash=null)
    {
        fingerprint=null;
        using var stream=File.OpenRead(path);
        fingerprint=Convert.ToHexString(SHA256.HashData(stream));
        afterHash?.Invoke();
        stream.Position=0;
        return Read(stream,false);
    }

    internal static WebSettings Read(string path,bool import)
    {
        using var stream=File.OpenRead(path);
        return Read(stream,import);
    }

    internal static WebSettings Read(Stream stream,bool import)
    {
        if (stream.Length>MaxSettingsBytes) throw new InvalidDataException("Web search settings exceed 8 MB.");
        using var doc=JsonDocument.Parse(stream);
        ValidateJson(doc.RootElement);
        if (doc.RootElement.ValueKind!=JsonValueKind.Object || !doc.RootElement.TryGetProperty("SearchSources",out var sources) ||
            sources.ValueKind!=JsonValueKind.Array) throw new InvalidDataException("This is not a Web Searches settings file.");
        var loaded=doc.RootElement.Deserialize<WebSettings>() ?? throw new InvalidDataException("Empty settings.");
        Validate(loaded);
        loaded.Suggestion=CanonicalProvider(loaded.Suggestion);
        if (import) loaded.Enabled=true;
        return loaded;
    }

    internal WebSettings Import(string path,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var settings=Read(path,true);
        settings.Revision=Volatile.Read(ref _active).Revision;
        foreach(var source in settings.SearchSources.Where(s=>s.CustomIcon))
        {
            token.ThrowIfCancellationRequested();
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
        token.ThrowIfCancellationRequested();
        return settings;
    }

    internal Task<WebSettings> ImportAsync(string path,CancellationToken token) => RunIconWorkAsync(()=>Import(path,token),token);
    internal static Task<string> StoreIconAsync(string path,CancellationToken token) => RunIconWorkAsync(()=>StoreIcon(path),token);

    internal static async Task<T> RunIconWorkAsync<T>(Func<T> work,CancellationToken token)
    {
        await ImportGate.WaitAsync(token).ConfigureAwait(false);
        Task<T> worker;
        try {worker=Task.Run(work,token);}
        catch {ImportGate.Release();throw;}
        try
        {
            var result=await worker.WaitAsync(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return result;
        }
        finally
        {
            if(worker.IsCompleted){_ = worker.Exception;ImportGate.Release();}
            else _=worker.ContinueWith(completed=>{_ = completed.Exception;ImportGate.Release();},
                CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        }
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

    internal void Save(WebSettings settings,Action? beforeReplace=null)
    {
        CancellationTokenSource previous;
        lock(SaveGate)
        {
        Validate(settings);
        if(settings.Revision.HasValue && settings.Revision!=_active.Revision)
            throw new InvalidOperationException("Settings changed in another editor. Reload before saving.");
        var confirmed=settings.Copy();
        confirmed.Suggestion=CanonicalProvider(confirmed.Suggestion);
        var data=JsonSerializer.SerializeToUtf8Bytes(confirmed,new JsonSerializerOptions{WriteIndented=true});
        if(data.Length>MaxSettingsBytes) throw new InvalidDataException("Web search settings exceed 8 MB.");
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        using var lease=new FileStream(_file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        if(Fingerprint(_file)!=_fileFingerprint)throw new InvalidOperationException("Settings changed on disk. Reopen the plugin before saving.");
        confirmed.Revision=checked((_active.Revision??0)+1);
        confirmed.PendingLimit=null;
        confirmed.EditorId=Guid.Empty;
        var wasRecovery=_loadFailed;
        var expectedFingerprint=_fileFingerprint;
        var temp=_file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { output.Write(data); output.Flush(true); }
            beforeReplace?.Invoke();
            if(expectedFingerprint==null)
            {
                // A concurrent first writer must not be overwritten.
                File.Move(temp,_file,false);
            }
            else
            {
                // Replace preserves the exact displaced file, not a separately
                // read copy that may already have become stale.
                var backup=_file+(wasRecovery?".recovery-":".transaction-")+Guid.NewGuid().ToString("N");
                File.Replace(temp,_file,backup);
                if(Fingerprint(backup)!=expectedFingerprint)
                {
                    // Do not automatically overwrite a third writer. Preserve
                    // the competing version and leave the in-memory draft unconfirmed.
                    throw new InvalidOperationException("Settings changed during save. The displaced version is preserved at: "+backup+". Review both files with Flow Launcher closed.");
                }
                if(!wasRecovery)
                    try {File.Delete(backup);} catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Warn("Could not remove settings transaction backup: "+ex.Message);}
            }
            _fileFingerprint=Convert.ToHexString(SHA256.HashData(data));
            previous=_generation;
            _generation=new CancellationTokenSource();
            Volatile.Write(ref _active,confirmed);
            settings.Revision=confirmed.Revision;
            settings.Suggestion=confirmed.Suggestion;
            _loadFailed=false;
            _pendingDrafts.RemoveAll(x=>x.EditorId==settings.EditorId);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        try { previous.Cancel(); } catch(AggregateException ex) { Warn("Cancellation callback failed: "+ex.GetType().Name); } finally { previous.Dispose(); }
        if(SettingsChanged is { } changed)
            foreach(EventHandler<EventArgs> subscriber in changed.GetInvocationList())
                try {subscriber(this,EventArgs.Empty);} catch(Exception ex){Warn("Settings observer failed: "+ex.GetType().Name);}
        try { _context.API.ReQuery(); } catch(Exception ex) { Warn("Saved web search settings but could not refresh: "+ex.Message); }
    }

    internal sealed record Match(SearchSource Source,string Text,bool Explicit,string Prefix);
    internal static List<Match> MatchSources(WebSettings settings,string? search,string? actionKeyword)
    {
        var matches=new List<Match>();
        if(!settings.Enabled) return matches;
        search=(search??"").Trim();
        if(search.Length>32767 || !ValidText(search) || search.Any(c=>c=='\0'))return matches;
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

    private sealed record LinkData(string Url,SearchSource Source);
    private bool Current(SearchSource s)
    {
        var active=Volatile.Read(ref _active);
        return active.Enabled && active.SearchSources.Any(x=>x.Enabled && x.Title==s.Title &&
            x.ActionKeyword==s.ActionKeyword && x.Url==s.Url && x.IsPrivateMode==s.IsPrivateMode);
    }

    private Result? Build(Match match,string text,bool suggestion,bool preferExplicit)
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
        if(!TryExpand(s.Url,text,out var url))return null;
        return new Result
        {
            Title=text,SubTitle="Search "+s.Title,IcoPath=IconFor(s),Score=score,
            AutoCompleteText=string.IsNullOrEmpty(prefix)?text:prefix+" "+text,
            ContextData=new LinkData(url,s),
            Action=_=>{
                if(!Current(s))return false;
                _context.API.OpenWebUrl(url,s.IsPrivateMode);return true;}
        };
    }

    internal List<Result> ContextMenus(Result selected)
    {
        if(selected?.ContextData is not LinkData data || !Current(data.Source)) return new();
        return new(){new Result{Title="Copy URL",IcoPath="Images/WebSearch/copylink.png",
            Action=_=>{if(!Current(data.Source))return false;_context.API.CopyToClipboard(data.Url);return true;}}};
    }

    internal async Task<List<Result>> SearchAsync(WebSettings settings,Query query,List<Result> commandResults,Action<List<Result>>? update,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CancellationTokenSource linked;
        lock(SaveGate)
        {
            if(!ReferenceEquals(settings,_active))return commandResults;
            linked=CancellationTokenSource.CreateLinkedTokenSource(token,_generation.Token);
        }
        using var lifetime=linked;
        var hostToken=token;
        token=linked.Token;
        try
        {
        var matches=MatchSources(settings,query.Search,query.ActionKeyword);
        var results=new List<Result>(commandResults);
        var visible=new List<Match>();
        int remaining=MaxWebResults;
        foreach(var m in matches)
        {
            token.ThrowIfCancellationRequested();
            if(remaining==0)break;
            if(Build(m,m.Text,false,settings.PreferExplicitSearch) is not Result result)continue;
            results.Add(result);visible.Add(m);remaining--;
        }
        token.ThrowIfCancellationRequested();
        // Inspect every match for private sources, even those beyond
        // the display budget. Commands never consume the web result budget.
        if(remaining==0 || !settings.EnableSuggestion || visible.Count==0 || matches.Any(m=>m.Source.IsPrivateMode)) return results;
        var groups=visible.Where(m=>m.Text.Length>0 && !m.Source.IsPrivateMode)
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
            {
                foreach(var suggestion in suggestions.Where(x=>x!=m.Text).Take(settings.MaxSuggestions))
                {
                    token.ThrowIfCancellationRequested();
                    if(Build(m,suggestion,true,settings.PreferExplicitSearch) is not Result suggestionResult)continue;
                    results.Add(suggestionResult);
                    if(--remaining==0)
                    {
                        token.ThrowIfCancellationRequested();
                        return results;
                    }
                }
            }
        }
        token.ThrowIfCancellationRequested();
        return results;
        }
        catch(OperationCanceledException) when(!hostToken.IsCancellationRequested && linked.IsCancellationRequested) { return commandResults; }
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
        if(text.Length>MaxUrlLength || !ValidText(text))throw new ArgumentException("Suggestion query is too long or invalid.");
        var escaped=Uri.EscapeDataString(text);
        if(url.Length+escaped.Length>MaxUrlLength)throw new ArgumentException("Suggestion URL is too long.");
        return url+escaped;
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
            await using var stream=await _context.API.HttpGetStreamAsync(SuggestionUrl(provider,text),timeout.Token).ConfigureAwait(false);
            using var buffer=new MemoryStream();
            var chunk=new byte[8192];
            while(true)
            {
                var count=await stream.ReadAsync(chunk.AsMemory(),timeout.Token).ConfigureAwait(false);
                if(count==0)break;
                if(buffer.Length+count>MaxSettingsBytes)return Array.Empty<string>();
                buffer.Write(chunk,0,count);
            }
            token.ThrowIfCancellationRequested();
            return ParseSuggestions(provider,new UTF8Encoding(false,true).GetString(buffer.ToArray()).TrimStart('\uFEFF'));
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) { throw; }
        catch(Exception ex)
        {
            Warn("Web suggestions unavailable: "+ex.GetType().Name);
            return Array.Empty<string>();
        }
    }
}
