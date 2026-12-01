using System;
using System.Collections.Generic;
using System.Windows.Media;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Flow.Launcher.Plugin.Runner.Reborn.ViewModel;

public sealed class CommandViewModel : INotifyPropertyChanged
{
    private string _argumentsFormat;

    private string _description;

    private bool _isDirty;

    private string _path;

    private bool _runAsAdministrator;

    private bool _hideConsoleWindow;
    private PlacementMode _windowPlacement;
    private string _monitorDevice;
    private bool _moveExistingWindow;
    private CommandIconMode _iconMode;
    private string _customIconPath;

    private string _shortcut;

    private string _workingDirectory;

    public CommandViewModel(Command command)
    {
        _description = command.Description ?? "";
        _shortcut = command.Shortcut ?? "";
        _path = command.Path ?? "";
        _workingDirectory = command.WorkingDirectory ?? "";
        _argumentsFormat = command.ArgumentsFormat ?? "";
        _runAsAdministrator = command.RunAsAdministrator;
        _hideConsoleWindow = command.HideConsoleWindow;
        _windowPlacement = Enum.IsDefined(command.WindowPlacement) ? command.WindowPlacement : PlacementMode.SystemDefault;
        _monitorDevice = command.MonitorDevice ?? "";
        _moveExistingWindow = command.MoveExistingWindow;
        _iconMode = Enum.IsDefined(command.IconMode) ? command.IconMode : CommandIconMode.Automatic;
        _customIconPath = command.CustomIconPath ?? "";
        Command = GetCommand();
    }

    private Command Command { get; set; }

    public string Description
    {
        get => _description;
        set => SetField(ref _description, value ?? "");
    }

    public string Shortcut
    {
        get => _shortcut;
        set => SetField(ref _shortcut, value ?? "");
    }

    public string Path
    {
        get => _path;
        set => SetField(ref _path, value ?? "");
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set => SetField(ref _workingDirectory, value ?? "");
    }

    public string ArgumentsFormat
    {
        get => _argumentsFormat;
        set => SetField(ref _argumentsFormat, value ?? "");
    }

    public bool RunAsAdministrator
    {
        get => _runAsAdministrator;
        set => SetField(ref _runAsAdministrator, value);
    }

    public bool HideConsoleWindow
    {
        get => _hideConsoleWindow;
        set => SetField(ref _hideConsoleWindow, value);
    }

    public PlacementMode WindowPlacement
    {
        get => _windowPlacement;
        set => SetField(ref _windowPlacement, value);
    }

    public string MonitorDevice
    {
        get => _monitorDevice;
        set { if (value != null) SetField(ref _monitorDevice, value); }
    }

    public bool MoveExistingWindow
    {
        get => _moveExistingWindow;
        set => SetField(ref _moveExistingWindow, value);
    }

    public CommandIconMode IconMode
    {
        get => _iconMode;
        set => SetField(ref _iconMode, value);
    }

    public string CustomIconPath
    {
        get => _customIconPath;
        set => SetField(ref _customIconPath, value ?? "");
    }

    public sealed record PlacementChoice(PlacementMode Value, string Label);
    public PlacementChoice[] PlacementModes { get; } = new PlacementChoice[]
    {
        new(PlacementMode.SystemDefault, "System default"),
        new(PlacementMode.FlowLauncher, "Same monitor as Flow Launcher"),
        new(PlacementMode.MouseCursor, "Monitor with mouse cursor"),
        new(PlacementMode.PrimaryMonitor, "Primary monitor"),
        new(PlacementMode.SpecificMonitor, "Specific monitor")
    };
    public CommandIconMode[] IconModes => Enum.GetValues<CommandIconMode>();
    public bool CanMoveExisting => WindowPlacement != PlacementMode.SystemDefault;
    public bool CanPickMonitor => WindowPlacement == PlacementMode.SpecificMonitor;
    public bool CanPickIcon => IconMode == CommandIconMode.Custom;
    public ImageSource? IconPreview => CommandIconService.Preview(GetCommand());
    public void AcceptChanges() => AcceptChanges(GetCommand());

    // A host save can re-enter the editor. Accept only the values that were
    // actually confirmed on disk, not any subsequent edit to this draft.
    internal void AcceptChanges(Command confirmed)
    {
        Command=confirmed.Snapshot();
        CheckDirty();
    }

    public bool IsDirty
    {
        get => _isDirty;
        set
        {
            if (_isDirty == value) return;
            _isDirty = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DirtyIndicator));
            OnPropertyChanged(nameof(DisplayText));
        }
    }

    public string DirtyIndicator => IsDirty ? "● " : "";

    public string DisplayText => DirtyIndicator + (!string.IsNullOrWhiteSpace(Description) ? Description : !string.IsNullOrWhiteSpace(Shortcut) ? Shortcut : "(New command)");
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(propertyName);
        CheckDirty();
        if (propertyName == nameof(Description) || propertyName == nameof(Shortcut)) OnPropertyChanged(nameof(DisplayText));
        if (propertyName == nameof(WindowPlacement))
        { OnPropertyChanged(nameof(CanMoveExisting)); OnPropertyChanged(nameof(CanPickMonitor)); }
        if (propertyName == nameof(IconMode)) OnPropertyChanged(nameof(CanPickIcon));
        if (propertyName == nameof(IconMode) || propertyName == nameof(CustomIconPath) || propertyName == nameof(Path) || propertyName == nameof(WorkingDirectory))
            OnPropertyChanged(nameof(IconPreview));
    }

    public Command GetCommand()
    {
        return new Command
        {
            Description = Description,
            Shortcut = Shortcut,
            Path = Path,
            WorkingDirectory = WorkingDirectory,
            ArgumentsFormat = ArgumentsFormat,
            RunAsAdministrator = RunAsAdministrator,
            HideConsoleWindow = HideConsoleWindow,
            WindowPlacement = WindowPlacement,
            MonitorDevice = MonitorDevice,
            MoveExistingWindow = MoveExistingWindow,
            IconMode = IconMode,
            CustomIconPath = CustomIconPath
        };
    }

    private void CheckDirty()
    {
        IsDirty =
            Description != Command.Description ||
            Shortcut != Command.Shortcut ||
            Path != Command.Path ||
            WorkingDirectory != Command.WorkingDirectory ||
            ArgumentsFormat != Command.ArgumentsFormat ||
            RunAsAdministrator != Command.RunAsAdministrator ||
            HideConsoleWindow != Command.HideConsoleWindow ||
            WindowPlacement != Command.WindowPlacement ||
            MonitorDevice != Command.MonitorDevice ||
            MoveExistingWindow != Command.MoveExistingWindow ||
            IconMode != Command.IconMode ||
            CustomIconPath != Command.CustomIconPath;
    }
}