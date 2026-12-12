using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Data;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;

namespace Flow.Launcher.Plugin.Runner.Reborn.ViewModel;

public sealed class RunnerSettingsViewModel : INotifyPropertyChanged
{
    private readonly PluginInitContext? _context;
    private ObservableCollection<CommandViewModel>? _commands;
    private ListCollectionView? _filtered;
    private CommandViewModel? _editedFilteredCommand;
    private readonly HashSet<CommandViewModel> _subscribed=new();
    private bool _hasUnsavedChanges;
    private bool _saving;
    private bool _reloadAfterSave;
    private IReadOnlyList<Command>? _confirmedBeforeSave;
    private (bool Include,bool Prioritize)? _confirmedOptionsBeforeSave;
    private bool _includeKeywordMatch=true;
    private bool _prioritizeExactShortcuts=true;

    public bool IncludeKeywordMatch
    {
        get => _includeKeywordMatch;
        set
        {
            if (_includeKeywordMatch==value) return;
            _includeKeywordMatch=value;
            OnPropertyChanged();
            if (_commands!=null) RefreshDirtyState();
        }
    }

    public bool PrioritizeExactShortcuts
    {
        get => _prioritizeExactShortcuts;
        set
        {
            if (_prioritizeExactShortcuts==value) return;
            _prioritizeExactShortcuts=value;
            OnPropertyChanged();
            if (_commands!=null) RefreshDirtyState();
        }
    }
    private string _searchText = string.Empty;
    private CommandViewModel? _selectedCommand;
    private IReadOnlyList<DisplayChoice> _nativeDisplays = Array.Empty<DisplayChoice>();
    private IReadOnlyList<DisplayChoice> _displays = Array.Empty<DisplayChoice>();
    public IReadOnlyList<DisplayChoice> Displays => _displays;
    internal Func<IReadOnlyList<DisplayChoice>> DisplayProvider {get;set;} = WindowPlacementService.Displays;

    public void RefreshDisplays()
    {
        try
        {
            var observed=DisplayProvider()?.ToArray()
                ?? throw new InvalidOperationException("Display provider returned no collection.");
            if (observed.Any(d=>d==null || string.IsNullOrWhiteSpace(d.Id) ||
                d.Id.IndexOf('\0')>=0 || string.IsNullOrWhiteSpace(d.Label) || d.Label.IndexOf('\0')>=0))
                throw new InvalidOperationException("Display provider returned an invalid display.");
            _nativeDisplays=observed;
        }
        catch (Exception ex) { Warn("Could not enumerate displays: "+ex.Message); }
        RebuildDisplayChoices();
    }

    private void RebuildDisplayChoices()
    {
        var displays=MergeDisplayChoices(_nativeDisplays,Commands?.Select(c=>c.MonitorDevice) ?? Enumerable.Empty<string>());
        // Avoid replacing ItemsSource for every selected command or keystroke.
        if (_displays.SequenceEqual(displays)) return;
        _displays=displays;
        OnPropertyChanged(nameof(Displays));
    }

    // WPF SelectedValue uses case-sensitive string equality. Windows display
    // lookup does not. Keep exact persisted spellings selectable without
    // incorrectly labelling case-only variants as disconnected.
    internal static IReadOnlyList<DisplayChoice> MergeDisplayChoices(IEnumerable<DisplayChoice> nativeDisplays,IEnumerable<string> savedIds)
    {
        // One native identity can appear more than once in an enumeration.
        // Keep the first observation, then add exact saved case variants below.
        var nativeChoices=nativeDisplays.DistinctBy(d=>d.Id,StringComparer.OrdinalIgnoreCase).ToList();
        var displays=nativeChoices.ToList();
        displays.Insert(0,new DisplayChoice("","No display selected — primary fallback"));
        foreach (var id in savedIds.Where(id=>!string.IsNullOrWhiteSpace(id) && id.IndexOf('\0')<0).Distinct(StringComparer.Ordinal))
        {
            if (displays.Any(d=>string.Equals(d.Id,id,StringComparison.Ordinal))) continue;
            var native=nativeChoices.FirstOrDefault(d=>string.Equals(d.Id,id,StringComparison.OrdinalIgnoreCase));
            displays.Add(new DisplayChoice(id,native==null ? "Saved display unavailable — "+id : native.Label+" (saved ID)"));
        }
        return displays;
    }

    public RunnerSettingsViewModel(PluginInitContext? context)
    {
        _context = context;
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
    }

    public ICommand SaveCommand { get; }

    public ObservableCollection<CommandViewModel>? Commands => _commands;

    // The editor is initially unloaded. Once installed, the draft and its
    // view are replaced together, never reset to null. Callers always create
    // a new collection (load/discard/import); there is no same-instance setter.
    private void ReplaceCommands(ObservableCollection<CommandViewModel> value)
    {
        if (_commands != null)
        {
            _commands.CollectionChanged -= Commands_CollectionChanged;
            foreach (var cmd in _subscribed) cmd.PropertyChanged -= Command_PropertyChanged;
            _subscribed.Clear();
        }
        _commands = value;
        // Import retains existing command instances. Keep a pinned edit
        // visible unless the replacement actually removes that command.
        if (_editedFilteredCommand!=null && !value.Contains(_editedFilteredCommand))
            _editedFilteredCommand=null;
        _filtered=new ListCollectionView(value) {Filter=MatchesFilter};
        value.CollectionChanged += Commands_CollectionChanged;
        ReconcileSubscriptions(value);
        ClearDetachedSelection(value);
        OnPropertyChanged(nameof(Commands));
        OnPropertyChanged(nameof(FilteredCommands));
    }

    // One membership boundary also handles callbacks arriving before Load.
    internal bool ContainsDraft(CommandViewModel command) =>
        _commands?.Contains(command)==true;

    public ICollectionView? FilteredCommands => _filtered;

    private bool MatchesFilter(object item)
    {
        if (item is not CommandViewModel command) return false;
        if (ReferenceEquals(command,_editedFilteredCommand) || string.IsNullOrWhiteSpace(SearchText)) return true;
        return command.Description.Contains(SearchText,StringComparison.OrdinalIgnoreCase) ||
            command.Shortcut.Contains(SearchText,StringComparison.OrdinalIgnoreCase) ||
            command.Path.Contains(SearchText,StringComparison.OrdinalIgnoreCase);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            // Null from a cleared binding is the same search as an empty
            // string. Do not refresh/reset the edit pin unnecessarily.
            value ??= "";
            if (_searchText == value) return;
            _searchText = value;
            _editedFilteredCommand=null;
            OnPropertyChanged();
            _filtered?.Refresh();
        }
    }

    public CommandViewModel? SelectedCommand
    {
        get => _selectedCommand;
        set
        {
            // A delayed WPF notification must never restore a detached draft.
            if (value!=null && !ContainsDraft(value)) return;
            if (_selectedCommand == value) return;
            _selectedCommand = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CommandIsSelected));
        }
    }

    private void ClearDetachedSelection(ObservableCollection<CommandViewModel> current)
    {
        if (SelectedCommand!=null && !current.Contains(SelectedCommand))
            SelectedCommand=null;
    }

    public bool HasUnsavedChanges
    {
        get => _hasUnsavedChanges;
        private set
        {
            if (_hasUnsavedChanges == value) return;
            _hasUnsavedChanges = value;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CommandIsSelected => SelectedCommand != null;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public void LoadCommands()
    {
        // The host temporarily holds the pending payload during Save. Reload
        // only after it has either been confirmed or restored, including
        // when an editor requests Discard while a save is in progress.
        if (_saving) { _reloadAfterSave=true; return; }
        ReplaceCommands(new ObservableCollection<CommandViewModel>(
            Runner.Settings.Commands.Where(c => c != null).Select(c => new CommandViewModel(c))));

        _includeKeywordMatch=Runner.Settings.IncludeKeywordMatch;
        _prioritizeExactShortcuts=Runner.Settings.PrioritizeExactShortcuts;
        OnPropertyChanged(nameof(IncludeKeywordMatch));
        OnPropertyChanged(nameof(PrioritizeExactShortcuts));
        SelectedCommand = null;
        RefreshDisplays();
        HasUnsavedChanges = false;
    }

    private void ReconcileSubscriptions(ObservableCollection<CommandViewModel> commands)
    {
        var current=new HashSet<CommandViewModel>(commands);
        foreach (var removed in _subscribed.Except(current).ToArray())
        {
            removed.PropertyChanged-=Command_PropertyChanged;
            _subscribed.Remove(removed);
        }
        foreach (var added in current.Except(_subscribed))
        {
            added.PropertyChanged+=Command_PropertyChanged;
            _subscribed.Add(added);
        }
    }

    private void Commands_CollectionChanged(object? sender,NotifyCollectionChangedEventArgs e)
    {
        // A collection-change callback is attached only after installation.
        // Even a reentrant replacement leaves a current non-null draft.
        ReconcileSubscriptions(_commands!);
        ClearDetachedSelection(_commands!);
        RefreshDirtyState();
        if (_editedFilteredCommand!=null && !_commands!.Contains(_editedFilteredCommand)) _editedFilteredCommand=null;
        if (e.Action!=NotifyCollectionChangedAction.Move) RebuildDisplayChoices();
    }

    private void Command_PropertyChanged(object? sender,PropertyChangedEventArgs e)
    {
        // Derived display/dirty/preview notifications do not change persisted settings.
        if (e.PropertyName is nameof(CommandViewModel.IsDirty) or nameof(CommandViewModel.DirtyIndicator) or
            nameof(CommandViewModel.DisplayText) or nameof(CommandViewModel.IconPreview) or
            nameof(CommandViewModel.CanMoveExisting) or nameof(CommandViewModel.CanPickMonitor) or nameof(CommandViewModel.CanPickIcon))
            return;
        RefreshDirtyState();
        if (e.PropertyName==nameof(CommandViewModel.MonitorDevice)) RebuildDisplayChoices();
        if (!string.IsNullOrWhiteSpace(SearchText) && e.PropertyName is
            (nameof(CommandViewModel.Description) or nameof(CommandViewModel.Shortcut) or nameof(CommandViewModel.Path)))
        {
            // Keep the command being edited visible even if its text no longer
            // matches the active filter. Clear this edit pin on a new search.
            if (ReferenceEquals(sender,SelectedCommand)) _editedFilteredCommand=SelectedCommand;
            // Command notifications are subscribed only after the view is
            // installed; pre-load SearchText still has its own null guard.
            _filtered!.Refresh();
        }
    }

    // Only installed-draft callbacks, import and save invoke this method.
    private void RefreshDirtyState()
    {
        // Flow's storage API reads the temporary pending collection during
        // a write. Dirty state must still compare against confirmed values.
        var saved = _confirmedBeforeSave ?? Runner.Settings.Commands;
        var current=_commands!;
        var savedOptions = _confirmedOptionsBeforeSave ?? (Runner.Settings.IncludeKeywordMatch,Runner.Settings.PrioritizeExactShortcuts);
        HasUnsavedChanges = (IncludeKeywordMatch,PrioritizeExactShortcuts)!=savedOptions || current.Count != saved.Count ||
            !current.Select(c => c.GetCommand()).Zip(saved, SettingsMigration.SameCommand).All(equal => equal);
    }

    private bool CanExecuteSave()
    {
        return HasUnsavedChanges && !_saving;
    }

    private void ExecuteSave()
    {
        if (CanExecuteSave()) SaveChanges();
    }

    public void Add()
    {
        if (Commands==null) return;
        SearchText = "";
        var cmd = new CommandViewModel(new Command());
        Commands!.Add(cmd);
        SelectedCommand = cmd;
        HasUnsavedChanges = true;
    }

    public void SaveChanges()
    {
        // Host callbacks and WPF notifications can reenter this command.
        // Never start a nested write while the first transaction is pending.
        var commands=Commands;
        if (_saving || commands==null) return;
        _saving=true;
        try { SaveChangesCore(commands); }
        finally
        {
            _confirmedBeforeSave=null;
            _confirmedOptionsBeforeSave=null;
            _saving=false;
            if (_reloadAfterSave)
            {
                _reloadAfterSave=false;
                LoadCommands();
            }
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void SaveChangesCore(ObservableCollection<CommandViewModel> commands)
    {
        var invalid=commands.FirstOrDefault(c => !SettingsMigration.IsValidCommand(c.GetCommand()) ||
            !Enum.IsDefined(c.WindowPlacement) || !Enum.IsDefined(c.IconMode));
        if (invalid!=null)
        {
            SearchText="";
            SelectedCommand=invalid;
            ShowMessage("Invalid command", "Each command needs a single-word shortcut, a non-empty path or URL, and valid launch fields and modes (no embedded NUL characters).");
            return;
        }
        foreach (var cmd in commands)
        {
            try
            {
                LaunchOptions.ValidateConfiguredTemplate(cmd.Path,cmd.WorkingDirectory,cmd.ArgumentsFormat);
            }
            catch (FormatException ex)
            {
                SearchText="";
                SelectedCommand=cmd;
                ShowMessage("Invalid arguments for " + cmd.Shortcut, ex.Message);
                return;
            }
            // Missing files are preserved for portable/offline configurations; execution and icons fall back safely.
        }
        var prior = Runner.Settings.Commands;
        var priorOptions=(Runner.Settings.IncludeKeywordMatch,Runner.Settings.PrioritizeExactShortcuts);
        var requestedOptions=(IncludeKeywordMatch,PrioritizeExactShortcuts);
        var drafts=commands.ToArray();
        var replacement = new ObservableCollection<Command>(drafts.Select(c => c.GetCommand()));
        string? recovery=null;
        try
        {
            SettingsMigration.ValidateSavePayload(new Settings{Commands=replacement,IncludeKeywordMatch=requestedOptions.IncludeKeywordMatch,PrioritizeExactShortcuts=requestedOptions.PrioritizeExactShortcuts});
            // Capture and validate the host's destination before entering the
            // storage API. A changed or malformed profile path must not make
            // an unrelated cwd-relative Settings.json appear to confirm a save.
            var directory=_context?.CurrentPluginMetadata.PluginSettingsDirectoryPath;
            if (string.IsNullOrWhiteSpace(directory) || directory.IndexOf('\0')>=0 ||
                !Path.IsPathFullyQualified(directory))
                throw new IOException("Flow Launcher did not provide an absolute settings directory.");
            var savedPath=Path.Combine(directory,"Settings.json");
            // Flow 2.1.4 writes atomically with a .bak, but its storage API suppresses errors.
            // Preserve a separate exact pre-write copy until independent verification succeeds.
            recovery=SettingsRecovery.Capture(savedPath);
            var expected=replacement.Select(c=>c.Snapshot()).ToArray();
            _confirmedBeforeSave=prior.Select(c=>c.Snapshot()).ToArray();
            _confirmedOptionsBeforeSave=priorOptions;
            Runner.Settings.Commands=replacement;
            Runner.Settings.IncludeKeywordMatch=requestedOptions.IncludeKeywordMatch;
            Runner.Settings.PrioritizeExactShortcuts=requestedOptions.PrioritizeExactShortcuts;
            _context!.API.SaveSettingJsonStorage<Settings>();
            if (!string.Equals(directory,_context.CurrentPluginMetadata.PluginSettingsDirectoryPath,StringComparison.OrdinalIgnoreCase) ||
                !ReferenceEquals(Runner.Settings.Commands,replacement) ||
                replacement.Count!=expected.Length ||
                !replacement.Zip(expected,SettingsMigration.SameCommand).All(equal=>equal) ||
                Runner.Settings.IncludeKeywordMatch!=requestedOptions.IncludeKeywordMatch ||
                Runner.Settings.PrioritizeExactShortcuts!=requestedOptions.PrioritizeExactShortcuts ||
                !SettingsMigration.VerifySaved(savedPath,expected,requestedOptions.IncludeKeywordMatch,requestedOptions.PrioritizeExactShortcuts))
                throw new IOException("Flow Launcher did not confirm the saved settings file. Your draft is retained and the active configuration restored. Check the Flow logs and folder permissions before retrying.");
        }
        catch (Exception ex)
        {
            Runner.Settings.Commands = prior;
            Runner.Settings.IncludeKeywordMatch=priorOptions.IncludeKeywordMatch;
            Runner.Settings.PrioritizeExactShortcuts=priorOptions.PrioritizeExactShortcuts;
            _confirmedBeforeSave=null;
            _confirmedOptionsBeforeSave=null;
            RefreshDirtyState();
            ShowMessage("Could not save settings", ex.Message+(recovery==null?"":"\nPrevious settings are preserved at: "+recovery+"\nClose Flow Launcher before restoring. Recovery does not overwrite the current disk file."));
            return;
        }

        // Queries see only the last confirmed settings, even if a save fails while a query is running.
        Runner.PublishCommands(replacement);
        if(recovery!=null)
        {
            try {File.Delete(recovery);} catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {Warn("Could not remove temporary recovery copy: "+ex.Message);}
        }
        _confirmedBeforeSave=null;
        _confirmedOptionsBeforeSave=null;
        // A reentrant host callback may have edited/reordered/replaced the
        // draft collection. Only the exact saved values become the baseline.
        for (int i=0;i<drafts.Length;i++)
            if (_commands!.Contains(drafts[i])) drafts[i].AcceptChanges(replacement[i]);

        RefreshDirtyState();
        try { _context!.API.ReQuery(); }
        catch (Exception ex) { Warn("Saved settings, but could not refresh search: "+ex.Message); }

        int unresolved = replacement.Count(c => ExecutablePathResolver.Resolve(c.Path,c.WorkingDirectory,allowRemote:false)==null);
        int missingIcons = replacement.Count(c => c.IconMode == CommandIconMode.Custom && CommandIconService.ResolveCustom(c.CustomIconPath) == null);
        ShowMessage("Your changes have been saved!",
            unresolved + missingIcons == 0 ? "" : $"{unresolved} command paths not verified locally and {missingIcons} unavailable icons were preserved.");
    }

    private void ShowMessage(string title,string message)
    {
        try { _context?.API.ShowMsg(title,message); }
        catch (Exception) { /* Notification does not change persistence status. */ }
    }

    private void Warn(string message)
    {
        try { _context?.API.LogWarn(nameof(RunnerSettingsViewModel),message); }
        catch (Exception) { /* The host may be shutting down. */ }
    }

    public void Delete(CommandViewModel cmdToDelete)
    {
        Commands?.Remove(cmdToDelete);
        // The collection-change handler clears a detached selection; removing
        // an unrelated item must not close the active command editor.
    }

    public void MoveCommand(int oldIndex, int newIndex)
    {
        if (Commands == null || oldIndex < 0 || newIndex < 0 ||
            oldIndex >= Commands.Count || newIndex >= Commands.Count || oldIndex == newIndex)
            return;

        Commands.Move(oldIndex, newIndex);
    }

    public string? LegacySettingsFile => SettingsMigration.FindLegacyFile(_context?.CurrentPluginMetadata.PluginSettingsDirectoryPath);

    public sealed record ImportSummary(int Imported,int Duplicates,int Invalid,int UnavailableIcons);

    public ImportSummary ImportCommands(string path)
    {
        if (Commands == null) return new(0,0,0,0);
        var imported = SettingsMigration.ReadForImport(path);
        var existing=new HashSet<Command>(Commands.Select(c=>c.GetCommand()),SettingsMigration.ImportComparer);
        var additions=new List<CommandViewModel>();
        int duplicates=0,unavailableIcons=0;
        foreach (var command in imported.Commands)
        {
            bool iconAvailable=CommandIconService.ImportRelativeIcon(command,path);
            if (!existing.Add(command)) { duplicates++;continue; }
            if (!iconAvailable) unavailableIcons++;
            additions.Add(new CommandViewModel(command));
        }
        if (additions.Count!=0)
        {
            // One collection replacement rather than quadratic dirty-state and WPF
            // refresh work on every item of a potentially large import.
            var selection=SelectedCommand;
            ReplaceCommands(new ObservableCollection<CommandViewModel>(Commands.Concat(additions)));
            SelectedCommand=selection!=null && _filtered!.Contains(selection) ? selection : null;
            RebuildDisplayChoices();
            RefreshDirtyState();
        }
        return new(additions.Count,duplicates,imported.SkippedInvalid,unavailableIcons);
    }

    public void DiscardChanges()
    {
        LoadCommands();
    }
}