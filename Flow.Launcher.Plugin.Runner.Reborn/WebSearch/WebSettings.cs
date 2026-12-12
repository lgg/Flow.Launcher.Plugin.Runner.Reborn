using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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
    private string _title="",_actionKeyword="",_url="",_icon="web_search.png";
    private bool _customIcon,_isPrivateMode,_enabled=true;
    private void Set<T>(ref T field,T value,[CallerMemberName] string? name=null)
    {
        if(EqualityComparer<T>.Default.Equals(field,value))return;
        field=value;PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
    }
    public string Title {get=>_title;set=>Set(ref _title,value);}
    public string ActionKeyword {get=>_actionKeyword;set=>Set(ref _actionKeyword,value);}
    public string Url {get=>_url;set=>Set(ref _url,value);}
    public string Icon {get=>_icon;set=>Set(ref _icon,value);}
    public bool CustomIcon {get=>_customIcon;set=>Set(ref _customIcon,value);}
    public bool IsPrivateMode {get=>_isPrivateMode;set=>Set(ref _isPrivateMode,value);}
    public bool Enabled {get=>_enabled;set=>Set(ref _enabled,value);}
    internal SearchSource Copy() => new(){Title=Title,ActionKeyword=ActionKeyword,Url=Url,Icon=Icon,CustomIcon=CustomIcon,IsPrivateMode=IsPrivateMode,Enabled=Enabled};
}

public sealed class WebSettings : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field,T value,[CallerMemberName] string? name=null)
    {
        if(EqualityComparer<T>.Default.Equals(field,value))return;
        field=value;PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
    }
    [JsonIgnore] internal long? Revision { get; set; }
    [JsonIgnore] internal string? PendingLimit { get; set; }
    [JsonIgnore] internal Guid EditorId { get; set; }
    private bool _enabled,_enableSuggestion,_preferExplicitSearch=true;
    private int _maxSuggestions=1;
    private string _suggestion="Google";
    public bool Enabled {get=>_enabled;set=>Set(ref _enabled,value);}
    public bool EnableSuggestion {get=>_enableSuggestion;set=>Set(ref _enableSuggestion,value);}
    public bool PreferExplicitSearch {get=>_preferExplicitSearch;set=>Set(ref _preferExplicitSearch,value);}
    public int MaxSuggestions {get=>_maxSuggestions;set=>Set(ref _maxSuggestions,value);}
    public string Suggestion {get=>_suggestion;set=>Set(ref _suggestion,value);}
    public ObservableCollection<SearchSource> SearchSources {get=>_searchSources;set=>Set(ref _searchSources,value);}
    private ObservableCollection<SearchSource> _searchSources = new()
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
