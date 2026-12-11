using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace Flow.Launcher.Plugin.Runner.Reborn.WebSearch;

public partial class WebSettingsPanel : UserControl
{
    private readonly WebSearchEngine _engine;
    private WebSettings _draft;
    internal WebSettingsPanel(WebSearchEngine engine)
    {
        _engine=engine;
        _draft=engine.Draft();
        InitializeComponent();
        Provider.ItemsSource=WebSearchEngine.Providers;
        SetDraft(_draft);
        if(engine.LoadFailed) Status.Text="Saved settings could not be read. Saving creates a recovery copy of the previous file.";
    }

    private void SetDraft(WebSettings settings)
    {
        _draft=settings;DataContext=settings;
        if(settings.SearchSources.Count>0) Sources.SelectedIndex=0;
    }

    private void Add_Click(object sender,RoutedEventArgs e)
    {
        var source=new SearchSource{Title="New search",ActionKeyword="search",Url="https://example.com/?q={q}"};
        _draft.SearchSources.Add(source);Sources.SelectedItem=source;Sources.ScrollIntoView(source);
    }

    private void Delete_Click(object sender,RoutedEventArgs e)
    { if(Sources.SelectedItem is SearchSource s) _draft.SearchSources.Remove(s); }
    private void Up_Click(object sender,RoutedEventArgs e)=>Move(-1);
    private void Down_Click(object sender,RoutedEventArgs e)=>Move(1);
    private void Move(int delta)
    {
        if(Sources.SelectedItem is not SearchSource s) return;
        var index=_draft.SearchSources.IndexOf(s);
        if(index+delta<0 || index+delta>=_draft.SearchSources.Count) return;
        _draft.SearchSources.Move(index,index+delta);Sources.SelectedItem=s;
    }

    private void Import_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var dialog=new OpenFileDialog{Filter="Web search settings|*.json"};
            if(_engine.BuiltInSettings is string path) {dialog.InitialDirectory=Path.GetDirectoryName(path);dialog.FileName=Path.GetFileName(path);}
            if(dialog.ShowDialog()!=true)return;
            SetDraft(_engine.Import(dialog.FileName));
            Status.Text="Imported settings into the draft. Save to enable them; the original file was not modified.";
        }
        catch(Exception ex){Status.Text="Import failed: "+ex.Message;}
    }

    private void Defaults_Click(object sender,RoutedEventArgs e)
    { SetDraft(new WebSettings{Enabled=_draft.Enabled});Status.Text="Defaults loaded into the draft. Save to apply."; }
    private void Discard_Click(object sender,RoutedEventArgs e)
    { SetDraft(_engine.Draft());Status.Text="Unsaved changes discarded."; }
    private void Icon_Click(object sender,RoutedEventArgs e)
    {
        if(Sources.SelectedItem is not SearchSource s)return;
        try
        {
            var dialog=new OpenFileDialog{Filter="Icons and executables|*.png;*.ico;*.exe"};
            if(dialog.ShowDialog()!=true || !ReferenceEquals(Sources.SelectedItem,s))return;
            s.Icon=Path.GetFileName(CommandIconService.StoreIcon(dialog.FileName));s.CustomIcon=true;RefreshSelection(s);
        }
        catch(Exception ex){Status.Text="Icon import failed: "+ex.Message;}
    }
    private void ResetIcon_Click(object sender,RoutedEventArgs e)
    { if(Sources.SelectedItem is SearchSource s){s.Icon="web_search.png";s.CustomIcon=false;RefreshSelection(s);} }
    private void RefreshSelection(SearchSource s)
    { Sources.SelectedItem=null;Sources.SelectedItem=s; }

    private void Save_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            if(!Sources.CommitEdit(DataGridEditingUnit.Cell,true) || !Sources.CommitEdit(DataGridEditingUnit.Row,true) || Validation.GetHasError(Limit))
                throw new InvalidDataException("Correct the invalid settings before saving.");
            _engine.Save(_draft);
            Status.Text="Web search settings saved.";
        }
        catch(Exception ex){Status.Text="Could not save: "+ex.Message;}
    }
}
