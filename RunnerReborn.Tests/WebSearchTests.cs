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
        var result=Assert.Single(search);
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
