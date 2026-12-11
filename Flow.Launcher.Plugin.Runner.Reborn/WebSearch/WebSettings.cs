using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Flow.Launcher.Plugin.Runner.Reborn.WebSearch;

public sealed class SearchSource : INotifyPropertyChanged
{
    private string? _previewPath;
    [JsonIgnore]
    public string? PreviewPath
    {
        get => _previewPath;
        set { if(_previewPath==value)return;_previewPath=value;PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(PreviewPath))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Title { get; set; } = "";
    public string ActionKeyword { get; set; } = "";
    public string Url { get; set; } = "";
    public string Icon { get; set; } = "web_search.png";
    public bool CustomIcon { get; set; }
    public bool IsPrivateMode { get; set; }
    public bool Enabled { get; set; } = true;
    internal SearchSource Copy() => new(){Title=Title,ActionKeyword=ActionKeyword,Url=Url,Icon=Icon,CustomIcon=CustomIcon,IsPrivateMode=IsPrivateMode,Enabled=Enabled};
}

public sealed class WebSettings
{
    [JsonIgnore] internal long? Revision { get; set; }
    [JsonIgnore] internal string? PendingLimit { get; set; }
    [JsonIgnore] internal Guid EditorId { get; set; }
    public bool Enabled { get; set; }
    public bool EnableSuggestion { get; set; }
    public bool PreferExplicitSearch { get; set; } = true;
    public int MaxSuggestions { get; set; } = 1;
    public string Suggestion { get; set; } = "Google";
    public ObservableCollection<SearchSource> SearchSources { get; set; } = new()
    {
            new SearchSource
            {
                Title = "Google",
                ActionKeyword = "*",
                Icon = "google.png",
                Url = "https://www.google.com/search?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Google Scholar",
                ActionKeyword = "sc",
                Icon = "google.png",
                Url = "https://scholar.google.com/scholar?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Wikipedia",
                ActionKeyword = "wiki",
                Icon = "wiki.png",
                Url = "https://en.wikipedia.org/wiki/{q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "FindIcon",
                ActionKeyword = "findicon",
                Icon = "pictures.png",
                Url = "http://findicons.com/search/{q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Facebook",
                ActionKeyword = "facebook",
                Icon = "facebook.png",
                Url = "https://www.facebook.com/search/?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Twitter",
                ActionKeyword = "twitter",
                Icon = "twitter.png",
                Url = "https://twitter.com/search?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Google Maps",
                ActionKeyword = "maps",
                Icon = "google_maps.png",
                Url = "https://maps.google.com/maps?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Google Translate",
                ActionKeyword = "translate",
                Icon = "google_translate.png",
                Url = "https://translate.google.com/#auto|en|{q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "DuckDuckGo",
                ActionKeyword = "duckduckgo",
                Icon = "duckduckgo.png",
                Url = "https://duckduckgo.com/?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "GitHub",
                ActionKeyword = "github",
                Icon = "github.png",
                Url = "https://github.com/search?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "GitHub Gist",
                ActionKeyword = "gist",
                Icon = "gist.png",
                Url = "https://gist.github.com/search?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Gmail",
                ActionKeyword = "gmail",
                Icon = "gmail.png",
                Url = "https://mail.google.com/mail/ca/u/0/#apps/{q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Google Drive",
                ActionKeyword = "drive",
                Icon = "google_drive.png",
                Url = "https://drive.google.com/?hl=en&tab=bo#search/{q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "WolframAlpha",
                ActionKeyword = "wolframalpha",
                Icon = "wolframalpha.png",
                Url = "https://www.wolframalpha.com/input/?i={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Stack Overflow",
                ActionKeyword = "stackoverflow",
                Icon = "stackoverflow.png",
                Url = "https://stackoverflow.com/search?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "I'm Feeling Lucky",
                ActionKeyword = "lucky",
                Icon = "google.png",
                Url = "https://google.com/search?q={q}&btnI=I",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Google Images",
                ActionKeyword = "image",
                Icon = "google.png",
                Url = "https://www.google.com/search?q={q}&tbm=isch",
                Enabled = true
            },
            new SearchSource
            {
                Title = "YouTube",
                ActionKeyword = "youtube",
                Icon = "youtube.png",
                Url = "https://www.youtube.com/results?search_query={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Bing",
                ActionKeyword = "bing",
                Icon = "bing.png",
                Url = "https://www.bing.com/search?q={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Yahoo",
                ActionKeyword = "yahoo",
                Icon = "yahoo.png",
                Url = "https://www.search.yahoo.com/search?p={q}",
                Enabled = true
            },
            new SearchSource
            {
                Title = "Baidu",
                ActionKeyword = "bd",
                Icon = "baidu.png",
                Url = "https://www.baidu.com/#ie=UTF-8&wd={q}",
                Enabled = true
            }
    };

    internal WebSettings Copy() => new()
    {
        Revision=Revision, PendingLimit=PendingLimit, EditorId=EditorId, Enabled=Enabled, EnableSuggestion=EnableSuggestion, PreferExplicitSearch=PreferExplicitSearch, MaxSuggestions=MaxSuggestions,
        Suggestion=Suggestion, SearchSources=new ObservableCollection<SearchSource>(SearchSources.Select(s=>s.Copy()))
    };
}
