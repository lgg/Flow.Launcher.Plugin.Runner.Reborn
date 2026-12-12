using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.WebSearch;
using Xunit;

namespace RunnerReborn.Tests;

public class WebSearchTests
{
    private static SearchSource Source(string key="a",bool enabled=true,bool privacy=false)
        => new(){Title="Example",ActionKeyword=key,Url="https://example.com/?q={q}",Enabled=enabled,IsPrivateMode=privacy};
    private static WebSettings Config(params SearchSource[] sources)
        => new(){Enabled=true,SearchSources=new ObservableCollection<SearchSource>(sources)};
    private static Command Cmd(string shortcut="a") => new(){Shortcut=shortcut,Path="https://example.org/",Description="Open page",IconMode=CommandIconMode.Default};

    [Fact]
    public void DefaultsContainAllUpstreamSourcesAndAreOptIn()
    {
        var settings=new WebSettings();
        Assert.False(settings.Enabled);
        Assert.Equal(21,settings.SearchSources.Count);
        Assert.Single(settings.SearchSources.Where(s=>s.ActionKeyword=="*"));
        WebSearchEngine.Validate(settings);
    }

    [Fact]
    public void BareKeywordAndGlobalSourceAreDistinct()
    {
        var settings=Config(Source(),Source("*"),Source("a",false));
        var results=WebSearchEngine.MatchSources(settings,"A","");
        Assert.Equal(2,results.Count);
        Assert.True(results[0].Explicit);
        Assert.Equal("",results[0].Text);
        Assert.Equal("A",results[1].Text);
        Assert.False(results[1].Explicit);
        var withTerms=WebSearchEngine.MatchSources(settings,"a two words","");
        Assert.Equal("two words",withTerms[0].Text);
        Assert.Equal("a two words",withTerms[1].Text);
        Assert.Empty(WebSearchEngine.MatchSources(settings,"a","r"));
    }

    [Fact]
    public void OwnActionKeywordCanBeUsedForWebSearch()
    {
        var settings=Config(Source("r"),Source("*"));
        Assert.Equal("",Assert.Single(WebSearchEngine.MatchSources(settings,"","r")).Text);
        Assert.Equal("two words",Assert.Single(WebSearchEngine.MatchSources(settings,"two words","r")).Text);
    }

    [Theory]
    [InlineData("javascript:alert(1)",false)]
    [InlineData("file:///C:/test",false)]
    [InlineData("https://example.org/",true)]
    [InlineData("https://example.org/?q={q}",true)]
    [InlineData("not a url",false)]
    public void UrlValidation(string url,bool valid)=>Assert.Equal(valid,WebSearchEngine.ValidUrl(url));

    [Theory]
    [InlineData("Google","[\"test\",[\"one\",\"two\"]]")]
    [InlineData("DuckDuckGo","[\"test\",[\"one\",\"two\"]]")]
    [InlineData("Baidu","window.baidu.sug({\"s\":[\"one\",\"two\"]});")]
    [InlineData("Bing","{\"AS\":{\"FullResults\":2,\"Results\":[{\"Suggests\":[{\"Txt\":\"one\"},{\"Txt\":\"two\"}]}]}}")]
    public void AllSuggestionProvidersParseExpectedResponse(string provider,string data)
    {
        Assert.Equal(new[]{"one","two"},WebSearchEngine.ParseSuggestions(provider,data));
        Assert.StartsWith("https://",WebSearchEngine.SuggestionUrl(provider,"a & b"));
        Assert.EndsWith("a%20%26%20b",WebSearchEngine.SuggestionUrl(provider,"a & b"));
    }

    [Fact]
    public async Task HostAsyncDispatchCombinesBareCommandAndWebResultAndPreservesExplicitRunnerPrefix()
    {
        using var f=new FlowHostFixture(Cmd());
        f.Runner.WebSearch.Save(Config(Source()));
        IAsyncPlugin plugin=f.Runner;
        var both=await plugin.QueryAsync(FlowHostFixture.QueryFor("a",""),CancellationToken.None);
        Assert.Equal(2,both.Count);
        var web=Assert.Single(both.Where(x=>x.Title=="Search Example"));
        Assert.True(web.Score>Assert.Single(both.Where(x=>x.Title=="Open page")).Score);
        Assert.False(web.Action(null!));
        Assert.Equal("a ",Assert.Single(f.Host.ChangedQueries));
        var prefixed=await plugin.QueryAsync(FlowHostFixture.QueryFor("a","r"),CancellationToken.None);
        Assert.Equal("Open page",Assert.Single(prefixed).Title);
        var search=await plugin.QueryAsync(FlowHostFixture.QueryFor("a words & more",""),CancellationToken.None);
        Assert.Equal(2,search.Count);
        Assert.Contains(search,x=>x.Title=="Open page → words & more" && x.AsyncAction!=null);
        var result=Assert.Single(search,x=>x.Title=="words & more");
        Assert.True(result.Action(null!));
        Assert.Equal(("https://example.com/?q=words%20%26%20more",(bool?)false),Assert.Single(f.Host.WebLaunches));
        Assert.True(Assert.Single(f.Runner.LoadContextMenus(result)).Action(null!));
        Assert.Equal("https://example.com/?q=words%20%26%20more",Assert.Single(f.Host.CopiedUrls));
    }

    [Fact]
    public async Task PrivateSourceDoesNotLeakAutocompleteThroughGlobalSource()
    {
        using var f=new FlowHostFixture();
        var config=Config(Source("a",privacy:true),Source("*"));
        config.EnableSuggestion=true;
        f.Runner.WebSearch.Save(config);
        var results=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a private terms",""),CancellationToken.None);
        Assert.Empty(f.Host.SuggestionRequests);
        var result=Assert.Single(results.Where(x=>x.Title=="private terms"));
        Assert.True(result.Action(null!));
        Assert.Equal(true,Assert.Single(f.Host.WebLaunches).Private);
    }

    [Fact]
    public async Task SuggestionsAreDeduplicatedLimitedAndCancellationIsHonored()
    {
        using var f=new FlowHostFixture();
        var settings=Config(Source());settings.EnableSuggestion=true;settings.MaxSuggestions=1;
        f.Runner.WebSearch.Save(settings);
        f.Host.WebResponse=(_,_)=>Task.FromResult("[\"text\",[\"text\",\"first\",\"first\",\"second\"]]");
        var results=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None);
        Assert.Equal(new[]{"text","first"},results.Select(r=>r.Title));
        Assert.Single(f.Host.SuggestionRequests);
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),cancel.Token));
    }

    [Fact]
    public void ImportIsIndependentOfRunnerSettingsAndDraftDoesNotActivateUntilSave()
    {
        using var f=new FlowHostFixture(Cmd());
        var path=Path.Combine(f.Folder.FullName,"legacy.json");
        var legacy=Config(Source());legacy.Enabled=false;legacy.EnableSuggestion=true;legacy.Suggestion="Bing";
        File.WriteAllText(path,JsonSerializer.Serialize(legacy));
        var original=File.ReadAllText(path);
        var engine=f.Runner.WebSearch;
        var draft=engine.Import(path);
        Assert.True(draft.Enabled);
        Assert.False(engine.Enabled);
        engine.Save(draft);
        Assert.True(engine.Enabled);
        Assert.Equal(original,File.ReadAllText(path));
        Assert.Single(f.Host.Settings.Commands);
        Assert.False(File.Exists(Path.Combine(f.Folder.FullName,"Settings.json")));
        var reopened=new WebSearchEngine(f.Context);
        Assert.Equal("Bing",reopened.Draft().Suggestion);
        Assert.True(reopened.Draft().EnableSuggestion);
        draft.SearchSources[0].Enabled=false;
        Assert.True(reopened.Draft().SearchSources[0].Enabled);
        Assert.True(engine.Draft().SearchSources[0].Enabled);
    }

    [Theory]
    [InlineData("https://{q}.example.com/",false)]
    [InlineData("https://example.com:{q}/",false)]
    [InlineData("https://user@example.com/?q={q}",false)]
    [InlineData("https://example.com/path/{q}",true)]
    public void TemplateCannotChangeOrigin(string template,bool valid)
    {
        Assert.Equal(valid,WebSearchEngine.ValidUrl(template));
        Assert.Equal(valid,WebSearchEngine.TryExpand(template,"a & b",out _));
    }

    [Fact]
    public void MalformedUnicodeCannotBeExpanded()
    {
        Assert.False(WebSearchEngine.TryExpand("https://example.com/?q={q}","\ud800",out _));
    }

    [Theory]
    [InlineData("{\"SearchSources\":[],\"SearchSources\":[]}")]
    [InlineData("{\"SearchSources\":[],\"searchsources\":[]}")]
    [InlineData("{\"SearchSources\":[],\"unknown\":\"\\uD800\"}")]
    public void AmbiguousOrMalformedJsonCannotBeImported(string json)
    {
        using var f=new FlowHostFixture();
        var path=Path.Combine(f.Folder.FullName,"import.json");
        File.WriteAllText(path,json);
        var exception=Record.Exception(()=>f.Runner.WebSearch.Import(path));
        Assert.NotNull(exception);
        Assert.True(exception is InvalidDataException or JsonException or InvalidOperationException);
        Assert.False(f.Runner.WebSearch.Enabled);
    }

    [Fact]
    public void StaleEditorAndStaleEngineCannotOverwriteConfirmedSettings()
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;
        engine.Save(Config(Source()));
        var otherEngine=new WebSearchEngine(f.Context);
        var first=engine.Draft();var second=engine.Draft();
        first.MaxSuggestions=2;engine.Save(first);
        second.MaxSuggestions=3;
        Assert.Throws<InvalidOperationException>(()=>engine.Save(second));
        var external=otherEngine.Draft();external.MaxSuggestions=4;
        Assert.Throws<InvalidOperationException>(()=>otherEngine.Save(external));
        Assert.Equal(2,new WebSearchEngine(f.Context).Draft().MaxSuggestions);
    }

    [Fact]
    public async Task SettingsChangeCancelsOutstandingAutocomplete()
    {
        using var f=new FlowHostFixture();
        var settings=Config(Source());settings.EnableSuggestion=true;
        f.Runner.WebSearch.Save(settings);
        var started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Host.WebResponse=async (_,token)=>{
            started.TrySetResult(true);
            try { await Task.Delay(Timeout.Infinite,token);return "[]"; }
            finally { stopped.TrySetResult(token.IsCancellationRequested); }
        };
        var running=f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var disabled=f.Runner.WebSearch.Draft();disabled.Enabled=false;
        f.Runner.WebSearch.Save(disabled);
        Assert.True(await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(await running.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private sealed class EndlessResponseStream : Stream
    {
        internal long ReadBytes;
        internal bool Disposed;
        public override bool CanRead=>true;
        public override bool CanSeek=>false;
        public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position {get=>ReadBytes;set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count) { Array.Fill(buffer,(byte)'x',offset,count);ReadBytes+=count;return count; }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();buffer.Span.Fill((byte)'x');ReadBytes+=buffer.Length;return ValueTask.FromResult(buffer.Length);}
        public override void Flush()=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        protected override void Dispose(bool disposing){Disposed=true;base.Dispose(disposing);}
    }

    [Fact]
    public async Task BoundedReaderStopsAndDisposesAnUnendingResponse()
    {
        using var f=new FlowHostFixture();
        var config=Config(Source());config.EnableSuggestion=true;f.Runner.WebSearch.Save(config);
        var stream=new EndlessResponseStream();
        f.Host.WebStreamResponse=(_,_)=>Task.FromResult<Stream>(stream);
        var result=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("text",Assert.Single(result).Title);
        Assert.InRange(stream.ReadBytes,8L*1024*1024+1,8L*1024*1024+8192);
        Assert.True(stream.Disposed);
    }

    [Fact]
    public void IndependentUnsavedEditorsKeepTheirOwnDrafts()
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;
        var a=engine.EditDraft();var b=engine.EditDraft();
        Assert.NotEqual(a.EditorId,b.EditorId);
        a.PendingLimit="first";b.PendingLimit="second";
        engine.RememberDraft(a);engine.RememberDraft(b);
        Assert.Equal("second",engine.EditDraft().PendingLimit);
        Assert.Equal("first",engine.EditDraft().PendingLimit);
    }

    [Fact]
    public async Task OversizedOrMalformedSuggestionsDoNotRemoveThePrimaryResult()
    {
        using var f=new FlowHostFixture();
        var settings=Config(Source());settings.EnableSuggestion=true;
        f.Runner.WebSearch.Save(settings);
        foreach(var payload in new[]{new string('x',8*1024*1024+1),"not json"})
        {
            f.Host.WebResponse=(_,_)=>Task.FromResult(payload);
            var results=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None);
            Assert.Equal("text",Assert.Single(results).Title);
        }
    }

    [Fact]
    public void OversizedSettingsCanBeRecoveredWithoutLosingOriginalBytes()
    {
        using var f=new FlowHostFixture();
        var path=Path.Combine(f.Folder.FullName,"WebSearch.json");
        var original=new byte[8*1024*1024+1];
        original[0]=42;original[^1]=77;
        File.WriteAllBytes(path,original);
        var engine=new WebSearchEngine(f.Context);
        Assert.True(engine.LoadFailed);
        Assert.False(engine.Enabled);
        var draft=engine.Draft();draft.Enabled=true;
        engine.Save(draft);
        Assert.False(engine.LoadFailed);
        var backup=Assert.Single(Directory.GetFiles(f.Folder.FullName,"WebSearch.json.recovery-*"));
        Assert.Equal(original,File.ReadAllBytes(backup));
        Assert.True(new WebSearchEngine(f.Context).Enabled);
    }

    [Fact]
    public void OversizedFileChangedAfterLoadCannotBeOverwritten()
    {
        using var f=new FlowHostFixture();
        var path=Path.Combine(f.Folder.FullName,"WebSearch.json");
        var original=new byte[8*1024*1024+1];File.WriteAllBytes(path,original);
        var engine=new WebSearchEngine(f.Context);
        Assert.True(engine.LoadFailed);
        original[^1]=123;File.WriteAllBytes(path,original);
        Assert.Throws<InvalidOperationException>(()=>engine.Save(engine.Draft()));
        Assert.Equal(original,File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(f.Folder.FullName,"WebSearch.json.recovery-*"));
    }

    [Theory]
    [InlineData("gOoGLe","Google")]
    [InlineData("bing","Bing")]
    [InlineData("BAIDU","Baidu")]
    [InlineData("duckduckgo","DuckDuckGo")]
    public void ProviderNamesAreCanonicalOnImportAndSave(string input,string expected)
    {
        using var f=new FlowHostFixture();
        var path=Path.Combine(f.Folder.FullName,"legacy.json");
        var legacy=Config(Source());legacy.Suggestion=input;
        File.WriteAllText(path,JsonSerializer.Serialize(legacy));
        var engine=f.Runner.WebSearch;
        var imported=engine.Import(path);
        Assert.Equal(expected,imported.Suggestion);
        imported.Suggestion=input;
        engine.Save(imported);
        Assert.Equal(expected,imported.Suggestion);
        Assert.Equal(expected,new WebSearchEngine(f.Context).Draft().Suggestion);
        Assert.Equal(expected,engine.Draft().Suggestion);
    }

    [Fact]
    public async Task PrimaryWebResultsAreBoundedWithoutDroppingCommandsOrFetchingSuggestions()
    {
        using var f=new FlowHostFixture(Cmd());
        var sources=Enumerable.Range(0,WebSearchEngine.MaxWebResults+10)
            .Select(i=>{var s=Source();s.Title="Source "+i;return s;}).ToArray();
        var settings=Config(sources);settings.EnableSuggestion=true;
        f.Runner.WebSearch.Save(settings);
        var results=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None);
        Assert.Equal(WebSearchEngine.MaxWebResults+1,results.Count);
        Assert.Contains(results,r=>r.Title=="Open page → text");
        Assert.Contains(results,r=>r.SubTitle=="Search Source 0");
        Assert.DoesNotContain(results,r=>r.SubTitle=="Search Source "+WebSearchEngine.MaxWebResults);
        Assert.Empty(f.Host.SuggestionRequests);
    }

    [Fact]
    public async Task SuggestionsShareOneBudgetAndPrimaryResultsTakePrecedence()
    {
        using var f=new FlowHostFixture(Cmd());
        var settings=Config(Source(),Source("*"));settings.EnableSuggestion=true;settings.MaxSuggestions=1000;
        f.Runner.WebSearch.Save(settings);
        f.Host.WebResponse=(_,_)=>Task.FromResult(JsonSerializer.Serialize(new object[]{"text",Enumerable.Range(0,1000).Select(i=>"suggestion "+i).ToArray()}));
        var results=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None);
        Assert.Equal(WebSearchEngine.MaxWebResults+1,results.Count);
        Assert.Contains(results,r=>r.Title=="Open page → text");
        Assert.Contains(results,r=>r.Title=="text");
        Assert.Contains(results,r=>r.Title=="a text");
        Assert.Equal(WebSearchEngine.MaxWebResults-2,results.Count(r=>r.Title.StartsWith("suggestion ")));
        Assert.Single(f.Host.SuggestionRequests);
    }

    [Fact]
    public async Task CurrentCopyMenuSurvivesUnrelatedSettingsChanges()
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;engine.Save(Config(Source()));
        var result=Assert.Single(await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None));
        var menu=Assert.Single(f.Runner.LoadContextMenus(result));
        var draft=engine.Draft();draft.MaxSuggestions=2;engine.Save(draft);
        Assert.Single(f.Runner.LoadContextMenus(result));
        Assert.True(menu.Action(null!));
        Assert.Equal("https://example.com/?q=text",Assert.Single(f.Host.CopiedUrls));
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("disable")]
    [InlineData("url")]
    [InlineData("privacy")]
    [InlineData("module")]
    public async Task StaleCopyMenuCannotCopyAfterSourceChanges(string change)
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;engine.Save(Config(Source()));
        var result=Assert.Single(await f.Runner.QueryAsync(FlowHostFixture.QueryFor("a text",""),CancellationToken.None));
        var menu=Assert.Single(f.Runner.LoadContextMenus(result));
        Assert.True(menu.Action(null!));
        Assert.Single(f.Host.CopiedUrls);
        f.Host.CopiedUrls.Clear();
        var draft=engine.Draft();
        switch(change)
        {
            case "delete": draft.SearchSources.Clear();break;
            case "disable": draft.SearchSources[0].Enabled=false;break;
            case "url": draft.SearchSources[0].Url="https://example.net/?q={q}";break;
            case "privacy": draft.SearchSources[0].IsPrivateMode=true;break;
            case "module": draft.Enabled=false;break;
        }
        engine.Save(draft);
        Assert.Empty(f.Runner.LoadContextMenus(result));
        Assert.False(menu.Action(null!));
        Assert.Empty(f.Host.CopiedUrls);
    }

    [Fact]
    public void UrlExpansionIsBoundedBeforeRepeatedSubstitution()
    {
        Assert.False(WebSearchEngine.TryExpand("https://example.org/"+string.Concat(Enumerable.Repeat("{q}",200)),new string('x',1000),out var result));
        Assert.Empty(result);
        Assert.False(WebSearchEngine.TryExpand("https://example.org/{q}",new string('é',10000),out _));
        Assert.True(WebSearchEngine.TryExpand("https://example.org/{q}","a & b",out var valid));
        Assert.Equal("https://example.org/a%20%26%20b",valid);
    }

    [Fact]
    public async Task PrivateGlobalSourceSuppressesAllNetworkSuggestions()
    {
        using var f=new FlowHostFixture();
        var settings=Config(Source("*"),Source("*",privacy:true));
        settings.EnableSuggestion=true;f.Runner.WebSearch.Save(settings);
        var results=await f.Runner.QueryAsync(FlowHostFixture.QueryFor("private text",""),CancellationToken.None);
        Assert.Equal(2,results.Count);
        Assert.Empty(f.Host.SuggestionRequests);
    }

    [Fact]
    public async Task CancelledIconWorkDoesNotStartQueuedImport()
    {
        using var entered=new System.Threading.ManualResetEventSlim();
        using var release=new System.Threading.ManualResetEventSlim();
        var first=WebSearchEngine.RunIconWorkAsync(()=>{entered.Set();if(!release.Wait(TimeSpan.FromSeconds(5)))throw new TimeoutException();return 1;},CancellationToken.None);
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            using var cancel=new CancellationTokenSource();
            var queued=WebSearchEngine.RunIconWorkAsync<int>(()=>throw new InvalidOperationException(),cancel.Token);
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>queued);
        }
        finally {release.Set();await first;}
    }

    [Fact]
    public void SettingsSnapshotHashesAndParsesOneLockedFile()
    {
        using var f=new FlowHostFixture();
        var path=Path.Combine(f.Folder.FullName,"snapshot.json");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(Config(Source()));
        File.WriteAllBytes(path,bytes);
        var loaded=WebSearchEngine.ReadSnapshot(path,out var fingerprint,()=>{
            Assert.Throws<IOException>(()=>File.WriteAllText(path,"{}"));
        });
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),fingerprint);
        Assert.True(loaded.Enabled);
        Assert.Single(loaded.SearchSources);
    }

    [Fact]
    public async Task RunningIconImportCanBeCancelledWithoutReleasingWorkerCapacityEarly()
    {
        using var entered=new ManualResetEventSlim();
        using var release=new ManualResetEventSlim();
        using var cancel=new CancellationTokenSource();
        var running=WebSearchEngine.RunIconWorkAsync(()=>{entered.Set();release.Wait(TimeSpan.FromSeconds(5));return 1;},cancel.Token);
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>running.WaitAsync(TimeSpan.FromSeconds(2)));
            var next=WebSearchEngine.RunIconWorkAsync(()=>2,CancellationToken.None);
            Assert.False(next.IsCompleted);
            release.Set();
            Assert.Equal(2,await next.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally {release.Set();}
    }

    [Fact]
    public void RecoveredDraftGetsNewOwnerAndOldOwnerCannotEraseIt()
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;
        var old=engine.EditDraft();old.PendingLimit="7";engine.RememberDraft(old);
        var recovered=engine.EditDraft();
        Assert.NotEqual(old.EditorId,recovered.EditorId);
        recovered.PendingLimit="9";engine.RememberDraft(recovered);
        engine.ForgetDraft(old.EditorId);
        var next=engine.EditDraft();
        Assert.Equal("9",next.PendingLimit);
        Assert.NotEqual(recovered.EditorId,next.EditorId);
    }

    [Fact]
    public void LateExternalWriteIsPreservedAndDoesNotConfirmDraft()
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;engine.Save(Config(Source()));
        var path=Path.Combine(f.Folder.FullName,"WebSearch.json");
        var draft=engine.Draft();draft.MaxSuggestions=2;
        var external=engine.Draft();external.MaxSuggestions=3;
        var bytes=JsonSerializer.SerializeToUtf8Bytes(external);
        Assert.Throws<InvalidOperationException>(()=>engine.Save(draft,()=>File.WriteAllBytes(path,bytes)));
        Assert.Equal(1,engine.Draft().MaxSuggestions);
        Assert.Equal(bytes,File.ReadAllBytes(Assert.Single(Directory.GetFiles(f.Folder.FullName,"WebSearch.json.transaction-*"))));
        Assert.Throws<InvalidOperationException>(()=>engine.Save(draft));
    }

    [Fact]
    public void ConcurrentFirstWriterCannotBeOverwritten()
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;
        var path=Path.Combine(f.Folder.FullName,"WebSearch.json");
        Assert.Throws<IOException>(()=>engine.Save(Config(Source()),()=>File.WriteAllText(path,"external")));
        Assert.Equal("external",File.ReadAllText(path));
        Assert.False(engine.Enabled);
    }

    [Fact]
    public void InvalidSaveCannotReplaceActiveSettings()
    {
        using var f=new FlowHostFixture();
        var engine=f.Runner.WebSearch;
        engine.Save(Config(Source()));
        var path=Path.Combine(f.Folder.FullName,"WebSearch.json");
        var original=File.ReadAllText(path);
        var draft=engine.Draft();draft.SearchSources[0].Url="file:///C:/fixture";
        Assert.Throws<InvalidDataException>(()=>engine.Save(draft));
        Assert.Equal(original,File.ReadAllText(path));
        Assert.Equal("https://example.com/?q={q}",engine.Draft().SearchSources[0].Url);
    }
}
