using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace Flow.Launcher.Plugin.Runner.Reborn.WebSearch;

public partial class WebSettingsPanel : UserControl
{
    private readonly WebSearchEngine _engine;
    private WebSettings _draft;
    private Point _dragStart;
    private SearchSource? _dragSource;
    private WebSettings _baseline=null!;
    private bool _ready,_saving;
    private WebSettings? _observedDraft;
    private ObservableCollection<SearchSource>? _observedSources;
    private readonly HashSet<SearchSource> _observedItems=new();
    private bool _detached;
    private CancellationTokenSource? _import;
    private void CancelImport_Click(object sender,RoutedEventArgs e)=>_import?.Cancel();
    internal Func<bool> ConfirmReplaceDraft {get;set;}=()=>MessageBox.Show("Replace the current unsaved web search settings?","Web Search",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes;
    internal WebSettingsPanel(WebSearchEngine engine)
    {
        _engine=engine;
        _draft=engine.EditDraft();
        InitializeComponent();
        Provider.ItemsSource=WebSearchEngine.Providers;
        SetBaseline(engine.Draft());
        SetDraft(_draft);
        _ready=true;
        UpdateSaveState();
        if(_draft.Revision!=engine.Draft().Revision)Status.Text="Recovered edits from an older revision. Review and discard or copy them before saving a fresh draft.";
        if(engine.LoadFailed) Status.Text="Saved settings could not be read. Saving creates a recovery copy of the previous file.";
        Unloaded+=OnPanelUnloaded;
        Loaded+=(_,_)=>ResumeDraft();
        WeakEventManager<WebSearchEngine,EventArgs>.AddHandler(_engine,nameof(WebSearchEngine.SettingsChanged),OnEngineChanged);
    }

    private void SetBaseline(WebSettings saved)
    {
        _baseline=saved.Copy();
    }

    private void DetachDraft()
    {
        if(_observedDraft!=null)_observedDraft.PropertyChanged-=DraftChanged;
        _observedDraft=null;
        DetachSources();
    }

    private void DetachSources()
    {
        if(_observedSources!=null)_observedSources.CollectionChanged-=SourcesChanged;
        _observedSources=null;
        foreach(var source in _observedItems)source.PropertyChanged-=SourcePropertyChanged;
        _observedItems.Clear();
    }

    private void ObserveSources()
    {
        DetachSources();
        _observedSources=_draft.SearchSources;
        _observedSources.CollectionChanged+=SourcesChanged;
        foreach(var source in _observedSources)
            if(_observedItems.Add(source))source.PropertyChanged+=SourcePropertyChanged;
    }

    private void SourcesChanged(object? sender,NotifyCollectionChangedEventArgs e)
    {
        // Reset, move, replace and duplicate references all use the same
        // subscription reconciliation; removed items cannot dirty this editor.
        ObserveSources();
        UpdateSaveState();
    }

    private void DraftChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName==nameof(WebSettings.SearchSources))ObserveSources();
        UpdateSaveState();
    }

    private void SourcePropertyChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName!=nameof(SearchSource.PreviewPath))UpdateSaveState();
    }

    private void LimitChanged(object sender,TextChangedEventArgs e)=>UpdateSaveState();

    private bool IsStale=>_draft.Revision!=_engine.Revision;

    private void OnEngineChanged(object? sender,EventArgs e)
    {
        if(!Dispatcher.CheckAccess()) { _=Dispatcher.BeginInvoke(new Action(UpdateSaveState));return; }
        UpdateSaveState();
    }

    private void UpdateSaveState()
    {
        if(!_ready)return;
        var dirty=IsDirty();
        bool stale=IsStale;
        SaveButton.IsEnabled=!_saving && _import==null && !stale && (dirty || _engine.LoadFailed);
        DiscardButton.IsEnabled=!_saving && _import==null && (dirty || stale);
        DiscardButton.ToolTip=stale?"Discard this draft and reload the latest saved settings":"Discard unsaved changes";
        SaveState.Text=_saving?"Saving…":_import!=null?"Importing…":stale?"Settings changed elsewhere — reload":_engine.LoadFailed?"Settings need recovery":dirty?"Unsaved changes":"All changes saved";
        CommandManager.InvalidateRequerySuggested();
    }

    private void SetDraft(WebSettings settings)
    {
        DetachDraft();
        _draft=settings;
        foreach(var source in settings.SearchSources)UpdateIconPath(source);
        DataContext=settings;
        Limit.Text=settings.PendingLimit ?? settings.MaxSuggestions.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if(settings.SearchSources.Count>0) Sources.SelectedIndex=0;
        _observedDraft=settings;settings.PropertyChanged+=DraftChanged;ObserveSources();
        UpdateSaveState();
    }

    private void Add_Click(object sender,RoutedEventArgs e)
    {
        var source=new SearchSource{Title="New search",ActionKeyword="search",Url="https://example.com/?q={q}"};
        UpdateIconPath(source);_draft.SearchSources.Add(source);Sources.SelectedItem=source;Sources.ScrollIntoView(source);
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
        CollectionViewSource.GetDefaultView(_draft.SearchSources).SortDescriptions.Clear();
        _draft.SearchSources.Move(index,index+delta);Sources.SelectedItem=s;
    }

    private async void Import_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var dialog=new OpenFileDialog{Filter="Web search settings|*.json"};
            if(_engine.BuiltInSettings is string path) {dialog.InitialDirectory=Path.GetDirectoryName(path);dialog.FileName=Path.GetFileName(path);}
            if(dialog.ShowDialog()!=true)return;
            if(!ConfirmReplace())return;
            if(_import!=null)return;
            var original=_draft;
            var baseline=JsonSerializer.Serialize(original);
            var originalLimit=Limit.Text;
            using var operation=new CancellationTokenSource();
            _import=operation;CancelImportButton.IsEnabled=true;UpdateSaveState();
            Status.Text="Importing search sources and icons…";
            WebSettings imported;
            try { imported=await _engine.ImportAsync(dialog.FileName,operation.Token); }
            finally {_import=null;CancelImportButton.IsEnabled=false;UpdateSaveState();}
            if(_detached || !ReferenceEquals(_draft,original) || JsonSerializer.Serialize(_draft)!=baseline || Limit.Text!=originalLimit)
            { Status.Text="Import not applied: the editor changed during import.";return; }
            imported.Revision=original.Revision;
            imported.EditorId=original.EditorId;
            SetDraft(imported);
            Status.Text="Imported settings into the draft. Save to enable them; the original file was not modified.";
        }
        catch(OperationCanceledException){Status.Text="Import cancelled.";}
        catch(Exception ex){Status.Text="Import failed: "+ex.Message;}
    }

    private void Defaults_Click(object sender,RoutedEventArgs e)
    { if(!ConfirmReplace())return;SetDraft(new WebSettings{Enabled=_draft.Enabled,Revision=_draft.Revision,EditorId=_draft.EditorId});Status.Text="Defaults loaded into the draft. Save to apply."; }
    private void Discard_Click(object sender,RoutedEventArgs e)
    { if(!ConfirmReplace())return;var id=_draft.EditorId;_engine.ForgetDraft(id);var current=_engine.Draft();current.EditorId=id;SetBaseline(current);SetDraft(current);Status.Text="Unsaved changes discarded."; }
    private async void Icon_Click(object sender,RoutedEventArgs e)
    {
        if(Sources.SelectedItem is not SearchSource s)return;
        try
        {
            var dialog=new OpenFileDialog{Filter="Images and executables|*.png;*.ico;*.exe;*.jpg;*.jpeg;*.gif;*.bmp"};
            if(dialog.ShowDialog()!=true || !ReferenceEquals(Sources.SelectedItem,s) || !_draft.SearchSources.Contains(s))return;
            if(_import!=null)return;
            var oldIcon=s.Icon;var oldCustom=s.CustomIcon;
            using var operation=new CancellationTokenSource();
            _import=operation;CancelImportButton.IsEnabled=true;UpdateSaveState();
            string icon;
            try {icon=await WebSearchEngine.StoreIconAsync(dialog.FileName,operation.Token);}
            finally {_import=null;CancelImportButton.IsEnabled=false;UpdateSaveState();}
            if(_detached || !_draft.SearchSources.Contains(s) || s.Icon!=oldIcon || s.CustomIcon!=oldCustom)return;
            s.Icon=icon;s.CustomIcon=true;RefreshSelection(s);
        }
        catch(OperationCanceledException){Status.Text="Icon import cancelled.";}
        catch(Exception ex){Status.Text="Icon import failed: "+ex.Message;}
    }
    private void ResetIcon_Click(object sender,RoutedEventArgs e)
    { if(Sources.SelectedItem is SearchSource s){s.Icon="web_search.png";s.CustomIcon=false;RefreshSelection(s);} }
    private void RefreshSelection(SearchSource s)
    { UpdateIconPath(s);Sources.SelectedItem=null;Sources.SelectedItem=s; }

    private void UpdateIconPath(SearchSource source)
    {
        var path=_engine.IconFor(source);
        if(!Path.IsPathFullyQualified(path))
            path=Path.Combine(Path.GetDirectoryName(typeof(WebSettingsPanel).Assembly.Location)!,path);
        source.PreviewPath=File.Exists(path)?path:null;
    }

    private bool CommitEditors() => Sources.CommitEdit(DataGridEditingUnit.Cell,true) && Sources.CommitEdit(DataGridEditingUnit.Row,true);
    private bool IsDirty()
    {
        // Compare numeric value, not formatting; keep invalid raw edits dirty.
        if(!int.TryParse(Limit.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int limit) || limit!=_baseline.MaxSuggestions)return true;
        if(_draft.Enabled!=_baseline.Enabled || _draft.EnableSuggestion!=_baseline.EnableSuggestion ||
            _draft.PreferExplicitSearch!=_baseline.PreferExplicitSearch || _draft.Suggestion!=_baseline.Suggestion ||
            _draft.SearchSources.Count!=_baseline.SearchSources.Count)return true;
        for(int i=0;i<_draft.SearchSources.Count;i++)
        {
            var a=_draft.SearchSources[i];var b=_baseline.SearchSources[i];
            if(a.Title!=b.Title || a.ActionKeyword!=b.ActionKeyword || a.Url!=b.Url ||
                a.Icon!=b.Icon || a.CustomIcon!=b.CustomIcon || a.IsPrivateMode!=b.IsPrivateMode || a.Enabled!=b.Enabled)
                return true;
        }
        return false;
    }
    private bool ConfirmReplace()
    {
        CommitEditors();
        return !IsDirty() || ConfirmReplaceDraft();
    }

    private void OnPanelUnloaded(object sender,RoutedEventArgs e)=>PreserveDetachedDraft();

    internal void ResumeDraft()
    {
        _detached=false;
        _engine.ForgetDraft(_draft.EditorId);
        UpdateSaveState();
    }

    // Unloaded is deferred by WPF; the root's presentation-source change
    // also captures the draft before a replacement panel can be constructed.
    internal void PreserveDetachedDraft()
    {
        if(_detached)return;
        _detached=true;
        _import?.Cancel();
        try { CommitEditors(); }
        catch(Exception ex) when(IsDragFailure(ex)) { Status.Text="Editor could not commit: "+ex.Message; }
        if(!IsDirty())return;
        _draft.PendingLimit=Limit.Text;
        _engine.RememberDraft(_draft);
    }

    private void SourceChanged(object sender,SelectionChangedEventArgs e)
    {
        if(IconPreview==null)return;
        IconPreview.Source=null;
        if(Sources.SelectedItem is not SearchSource s)return;
        try
        {
            var path=_engine.IconFor(s);
            if(!Path.IsPathFullyQualified(path))
                path=Path.Combine(Path.GetDirectoryName(typeof(WebSettingsPanel).Assembly.Location)!,path);
            var image=new BitmapImage();
            image.BeginInit();image.UriSource=new Uri(path,UriKind.Absolute);
            image.DecodePixelWidth=64;image.CacheOption=BitmapCacheOption.OnLoad;image.EndInit();
            IconPreview.Source=image;
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException)
        { Status.Text="Icon preview unavailable."; }
    }

    private static DataGridRow? RowAt(object source)
    {
        var current=source as DependencyObject;
        while(current!=null)
        {
            if(current is DataGridRow row)return row;
            if(current is Visual || current is System.Windows.Media.Media3D.Visual3D)current=VisualTreeHelper.GetParent(current);
            else if(current is FrameworkContentElement content)current=content.Parent;
            else break;
        }
        return null;
    }
    private void SourceDragStart(object sender,MouseButtonEventArgs e)
    {
        _dragSource=null;
        if(e.ChangedButton!=MouseButton.Left)return;
        try
        {
            _dragStart=e.GetPosition(Sources);
            var source=RowAt(e.OriginalSource)?.Item as SearchSource;
            if(source!=null && _draft.SearchSources.Contains(source))_dragSource=source;
        }
        catch(Exception ex) when(IsDragFailure(ex)){Status.Text="Drag unavailable: "+ex.Message;}
    }
    private void SourceDragMove(object sender,MouseEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed){_dragSource=null;return;}
        if(_dragSource==null || Sources.CurrentColumn==null)return;
        if(!_draft.SearchSources.Contains(_dragSource)){_dragSource=null;return;}
        try
        {
        if(Sources.CurrentCell.Item is SearchSource && Sources.CurrentColumn.IsReadOnly==false &&
            Sources.CurrentColumn.GetCellContent(Sources.CurrentCell.Item) is TextBox)return;
        var pos=e.GetPosition(Sources);
        if(Math.Abs(pos.X-_dragStart.X)<SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y-_dragStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;
        var source=_dragSource;_dragSource=null;
        DragDrop.DoDragDrop(Sources,source,DragDropEffects.Move);
        }
        catch(Exception ex) when(IsDragFailure(ex)){_dragSource=null;Status.Text="Drag unavailable: "+ex.Message;}
    }
    private void SourceDrop(object sender,DragEventArgs e)
    {
        e.Effects=DragDropEffects.None;e.Handled=true;
        if((e.AllowedEffects & DragDropEffects.Move)==0)return;
        if(TryDropCore(()=>e.Data.GetDataPresent(typeof(SearchSource)),
            ()=>e.Data.GetData(typeof(SearchSource)),()=>RowAt(e.OriginalSource)?.Item as SearchSource))e.Effects=DragDropEffects.Move;
    }

    internal bool TryDropCore(Func<bool> hasFormat,Func<object?> read,Func<SearchSource?> target)
    {
        try
        {
            if(!hasFormat() || read() is not SearchSource from || !_draft.SearchSources.Contains(from) ||
                target() is not SearchSource to)return false;
            return TryReorder(from,to);
        }
        catch(Exception ex) when(IsDragFailure(ex)){Status.Text="Drop unavailable: "+ex.Message;return false;}
    }

    private static bool IsDragFailure(Exception ex)=>ex is ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.ExternalException or System.Security.SecurityException;

    internal bool TryReorder(SearchSource from,SearchSource to)
    {
        int oldIndex=_draft.SearchSources.IndexOf(from),newIndex=_draft.SearchSources.IndexOf(to);
        if(oldIndex<0 || newIndex<0 || oldIndex==newIndex || !CommitEditors())return false;
        CollectionViewSource.GetDefaultView(_draft.SearchSources).SortDescriptions.Clear();
        _draft.SearchSources.Move(oldIndex,newIndex);Sources.SelectedItem=from;return true;
    }

    private void Save_Click(object sender,RoutedEventArgs e)=>TrySave();

    private void CanSaveCommand(object sender,CanExecuteRoutedEventArgs e)
    {
        e.CanExecute=_ready && !_saving && _import==null && !IsStale;
        e.Handled=true;
    }

    private void ExecuteSaveCommand(object sender,ExecutedRoutedEventArgs e)
    {
        e.Handled=true;
        TrySave();
    }

    internal bool SaveFromShortcut()=>TrySave();

    private bool TrySave()
    {
        if(_saving || _import!=null || IsStale)return false;
        _saving=true;UpdateSaveState();
        try
        {
            if(!CommitEditors())throw new InvalidDataException("Correct the invalid settings before saving.");
            if(!IsDirty() && !_engine.LoadFailed)return true;
            if(!int.TryParse(Limit.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out var maximum) || maximum<1 || maximum>1000)
                throw new InvalidDataException("Correct the invalid settings before saving.");
            _draft.MaxSuggestions=maximum;
            _engine.Save(_draft);
            _draft.PendingLimit=null;
            SetBaseline(_engine.Draft());
            Limit.Text=maximum.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Status.Text="";
            return true;
        }
        catch(Exception ex){Status.Text="Could not save: "+ex.Message;return false;}
        finally {_saving=false;UpdateSaveState();}
    }
}
