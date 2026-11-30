using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using Wox.Plugin.Runner.Services;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Flow.Launcher.Plugin;
using JetBrains.Annotations;
using Wox.Plugin.Runner.Infrastructure;

namespace Wox.Plugin.Runner.ViewModel;

public sealed class RunnerSettingsViewModel : INotifyPropertyChanged
{
    private readonly PluginInitContext? _context;
    private ObservableCollection<CommandViewModel>? _commands;
    private bool _hasUnsavedChanges;
    private string _searchText = string.Empty;
    private CommandViewModel? _selectedCommand;
    public IReadOnlyList<DisplayChoice> Displays => WindowPlacementService.Displays();
    public void RefreshDisplays() => OnPropertyChanged(nameof(Displays));

    public RunnerSettingsViewModel(PluginInitContext context)
    {
        _context = context;
        SaveCommand = new RelayCommand(ExecuteSave, CanExecuteSave);
    }

    [UsedImplicitly] public ICommand SaveCommand { get; }

    public ObservableCollection<CommandViewModel>? Commands
    {
        get => _commands;
        private set
        {
            if (_commands == value) return;
            if (_commands != null)
            {
                _commands.CollectionChanged -= Commands_CollectionChanged;
                foreach (var cmd in _commands) cmd.PropertyChanged -= Command_PropertyChanged;
            }
            _commands = value;
            if (_commands != null)
            {
                _commands.CollectionChanged += Commands_CollectionChanged;
                foreach (var cmd in _commands) cmd.PropertyChanged += Command_PropertyChanged;
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(FilteredCommands));
        }
    }

    public ObservableCollection<CommandViewModel> FilteredCommands
    {
        get
        {
            if (Commands == null || string.IsNullOrWhiteSpace(SearchText))
                return Commands ?? new ObservableCollection<CommandViewModel>();

            var filtered = Commands.Where(c =>
                c.Description.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                c.Shortcut.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                c.Path.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            ).ToList();

            return new ObservableCollection<CommandViewModel>(filtered);
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FilteredCommands));
        }
    }

    public CommandViewModel? SelectedCommand
    {
        get => _selectedCommand;
        set
        {
            if (_selectedCommand == value) return;
            _selectedCommand = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CommandIsSelected));
        }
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
        Commands = new ObservableCollection<CommandViewModel>(
            Runner.Settings.Commands.Where(c => c != null).Select(c => new CommandViewModel(c)));

        SelectedCommand = null;
        RefreshDisplays();
        HasUnsavedChanges = false;
    }

    private void Commands_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        HasUnsavedChanges = true;
        if (e.Action == NotifyCollectionChangedAction.Move)
        {
            OnPropertyChanged(nameof(FilteredCommands));
            return;
        }
        // Subscribe to new items
        if (e.NewItems != null)
            foreach (CommandViewModel cmd in e.NewItems)
                cmd.PropertyChanged += Command_PropertyChanged;

        // Unsubscribe from removed items
        if (e.OldItems != null)
            foreach (CommandViewModel cmd in e.OldItems)
                cmd.PropertyChanged -= Command_PropertyChanged;
        OnPropertyChanged(nameof(FilteredCommands));
    }

    private void Command_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Only mark as unsaved if the change resulted in a dirty command
        if (sender is CommandViewModel { IsDirty: true }) HasUnsavedChanges = true;
    }

    private bool CanExecuteSave()
    {
        return HasUnsavedChanges;
    }

    private void ExecuteSave()
    {
        if (CanExecuteSave()) SaveChanges();
    }

    public void Add()
    {
        SearchText = "";
        var cmd = new CommandViewModel(new Command());
        Commands!.Add(cmd);
        SelectedCommand = cmd;
        HasUnsavedChanges = true;
    }

    public void SaveChanges()
    {
        if (Commands == null) return;
        if (Commands.Any(c => string.IsNullOrWhiteSpace(c.Shortcut) ||
            c.Shortcut.Any(char.IsWhiteSpace) || c.Shortcut.Contains('"') ||
            !ExecutablePathResolver.CanResolve(c.Path)))
        {
            _context!.API.ShowMsg("Invalid command", "Each command needs a single-word shortcut and a valid path or URL.");
            return;
        }
        foreach (var cmd in Commands)
        {
            try { CommandArguments.Format(cmd.ArgumentsFormat, Array.Empty<string>()); }
            catch (FormatException ex)
            {
                _context!.API.ShowMsg("Invalid arguments for " + cmd.Shortcut, ex.Message);
                return;
            }
            if (cmd.IconMode == CommandIconMode.Custom && CommandIconService.ResolveCustom(cmd.CustomIconPath) == null)
            {
                _context!.API.ShowMsg("Invalid icon for " + cmd.Shortcut, "Choose an existing PNG, ICO or EXE file.");
                return;
            }
        }
        var prior = Runner.Settings.Commands;
        var replacement = new ObservableCollection<Command>(Commands.Select(c => c.GetCommand()));
        Runner.Settings.Commands = replacement;
        try { _context!.API.SaveSettingJsonStorage<Settings>(); }
        catch (Exception ex)
        {
            Runner.Settings.Commands = prior;
            _context!.API.ShowMsg("Could not save settings", ex.Message);
            return;
        }

        // Reset dirty flags
        if (Commands != null)
            foreach (var cmd in Commands)
                cmd.AcceptChanges();

        HasUnsavedChanges = false;

        _context.API.ShowMsg("Your changes have been saved!");
    }

    public void Delete(CommandViewModel cmdToDelete)
    {
        Commands!.Remove(cmdToDelete);
        SelectedCommand = null;
        HasUnsavedChanges = true;
    }

    public void MoveCommand(int oldIndex, int newIndex)
    {
        if (Commands == null || oldIndex < 0 || newIndex < 0 ||
            oldIndex >= Commands.Count || newIndex >= Commands.Count || oldIndex == newIndex)
            return;

        Commands.Move(oldIndex, newIndex);
        HasUnsavedChanges = true;
    }

    public int ImportCommands(string path)
    {
        if (Commands == null) return 0;
        if (new FileInfo(path).Length > 8 * 1024 * 1024) throw new InvalidDataException("Settings file is too large.");
        var json = File.ReadAllText(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        using var document = JsonDocument.Parse(json);
        var imported = document.RootElement.ValueKind == JsonValueKind.Array
            ? JsonSerializer.Deserialize<List<Command>>(json, options)
            : JsonSerializer.Deserialize<Settings>(json, options)?.Commands?.ToList();
        if (imported == null) throw new InvalidDataException("No commands found.");
        var count = 0;
        foreach (var command in imported)
        {
            if (command == null || string.IsNullOrWhiteSpace(command.Shortcut) ||
                string.IsNullOrWhiteSpace(command.Path)) continue;
            if (Commands.Any(c => string.Equals(c.Shortcut, command.Shortcut, StringComparison.OrdinalIgnoreCase)
                && c.Path == command.Path && c.ArgumentsFormat == command.ArgumentsFormat
                && c.RunAsAdministrator == command.RunAsAdministrator && c.WorkingDirectory == command.WorkingDirectory)) continue;
            Commands.Add(new CommandViewModel(command));
            count++;
        }
        return count;
    }

    public void DiscardChanges()
    {
        LoadCommands();
    }
}