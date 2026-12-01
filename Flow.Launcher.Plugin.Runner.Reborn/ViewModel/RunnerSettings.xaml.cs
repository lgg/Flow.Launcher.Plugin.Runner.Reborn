using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using MessageBox = System.Windows.Forms.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using DragEventArgs = System.Windows.DragEventArgs;
using DragDropEffects = System.Windows.DragDropEffects;
using ListBox = System.Windows.Controls.ListBox;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;

namespace Flow.Launcher.Plugin.Runner.Reborn.ViewModel;

/// <summary>
///     Interaction logic for RunnerSettings.xaml
/// </summary>
public partial class RunnerSettings
{
    private readonly RunnerSettingsViewModel _viewModel;
    private Point? _dragStartPoint;
    private CommandViewModel? _dragCommand;

    // Keep modal dialogs and the OS drag operation outside deterministic UI fixtures.
    internal Func<OpenFileDialog,string?> ChooseFile {get;set;} = dialog=>SelectFileCore(dialog,d=>d.ShowDialog());
    internal Func<string?> ChooseFolder {get;set;} = SelectFolder;
    internal Func<bool> ConfirmUnsavedSave {get;set;} = ()=>MessageBox.Show(
        "You have unsaved changes. Do you want to save them?", "Unsaved Changes",
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning)==DialogResult.Yes;
    internal Action<string,string> Notify {get;set;} = (message,title)=>MessageBox.Show(message,title);

    internal static string? SelectFileCore(OpenFileDialog dialog,Func<OpenFileDialog,bool?> show) =>
        show(dialog)==true ? dialog.FileName : null;

    private static string? SelectFolder() => SelectFolderCore(dialog=>dialog.ShowDialog());

    internal static string? SelectFolderCore(Func<FolderBrowserDialog,DialogResult> show)
    {
        using var dialog = new FolderBrowserDialog { Description = "Select working directory" };
        return show(dialog)==DialogResult.OK ? dialog.SelectedPath : null;
    }

    public RunnerSettings(RunnerSettingsViewModel viewModel)
    {
        InitializeComponent();

        this._viewModel = viewModel;

        // Populate before attaching bindings so selectors never observe an
        // uninitialized collection and feed a transient selection back.
        if (!this._viewModel.HasUnsavedChanges) this._viewModel.LoadCommands();
        DataContext = this._viewModel;

        // Enable drag-drop
        LbxCommands.AllowDrop = true;
        LbxCommands.PreviewMouseLeftButtonDown += LbxCommands_PreviewMouseLeftButtonDown;
        LbxCommands.MouseMove += LbxCommands_MouseMove;
        LbxCommands.Drop += LbxCommands_Drop;

        // Handle unsaved changes warning
        Unloaded += RunnerSettings_Unloaded;
    }

    internal void RunnerSettings_Unloaded(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.HasUnsavedChanges) return;
        bool save;
        try { save=ConfirmUnsavedSave(); }
        catch (Exception ex)
        {
            // A failed prompt is not a decision to discard unsaved changes.
            NotifySafely(ex.Message,"Unsaved changes");
            return;
        }
        if (save) btnSaveChanges_Click(this, new RoutedEventArgs());
        else _viewModel.DiscardChanges();
    }

    // Dialog creation, the modal selection itself and path conversion can all
    // fail. Never write into a different command if modal reentrancy changed
    // the selection while the dialog was open.
    private void ApplySelection(Func<string?> choose,Action<CommandViewModel,string> apply,string errorTitle)
    {
        var command=_viewModel.SelectedCommand;
        if (command==null) return;
        try
        {
            var selected=choose();
            if (selected!=null && ReferenceEquals(command,_viewModel.SelectedCommand) &&
                _viewModel.Commands?.Contains(command)==true)
                apply(command,selected);
        }
        catch (Exception ex) { NotifySafely(ex.Message,errorTitle); }
    }

    internal void btnBrowsePath_Click(object sender, RoutedEventArgs e) =>
        ApplySelection(()=>ChooseFile(new OpenFileDialog{DereferenceLinks=false}),
            (command,selected)=>command.Path=ExecutablePathResolver.FormatSelectedPath(selected),"Path selection failed");

    internal void btnBrowseWorkDir_Click(object sender, RoutedEventArgs e) =>
        ApplySelection(ChooseFolder,
            (command,selected)=>command.WorkingDirectory=ExecutablePathResolver.FormatSelectedPath(selected),"Working directory selection failed");

    internal void btnSaveChanges_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SaveChanges();
    }

    internal void RefreshDisplays_Click(object sender, RoutedEventArgs e) => _viewModel.RefreshDisplays();

    internal void BrowseIcon_Click(object sender, RoutedEventArgs e) =>
        ApplySelection(()=>ChooseFile(new OpenFileDialog{Filter="Icons and executables|*.png;*.ico;*.exe"}),
            (command,selected)=>command.CustomIconPath=CommandIconService.StoreIcon(selected),"Icon import failed");

    internal void Import_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog { Filter = "Runner settings|*.json" };
            var legacy = _viewModel.LegacySettingsFile;
            if (!string.IsNullOrEmpty(legacy))
            {
                dialog.InitialDirectory = System.IO.Path.GetDirectoryName(legacy);
                dialog.FileName = System.IO.Path.GetFileName(legacy);
            }
            var selected=ChooseFile(dialog);
            if (selected==null) return;
            var summary = _viewModel.ImportCommands(selected);
            NotifySafely($"Imported {summary.Imported} commands; skipped {summary.Duplicates} identical and {summary.Invalid} invalid entries. {summary.UnavailableIcons} imported custom icons are unavailable locally. Review all imported commands and save to apply.", "Plugin Runner Reborn");
        }
        catch (Exception ex) { NotifySafely(ex.Message, "Import failed"); }
    }

    private void NotifySafely(string message,string title)
    {
        try { Notify(message,title); }
        catch (Exception) { /* Dialog failure must not change an import or editor outcome. */ }
    }

    internal void btnAdd_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.Add();
        // Do not replace the two-way SelectedItem binding with a local value.
        LbxCommands.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
            _viewModel.SelectedCommand);
    }

    internal void BntDelete(object sender, RoutedEventArgs e)
    {
        if (LbxCommands.SelectedItem is CommandViewModel selectedCommand)
            _viewModel.Delete(selectedCommand);
    }

    #region Drag and Drop

    private void LbxCommands_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        BeginDrag(e.OriginalSource as DependencyObject,()=>e.GetPosition(null));

    internal void BeginDrag(DependencyObject? source,Func<Point> position)
    {
        var item = FindAncestor<ListBoxItem>(source);
        _dragCommand = item?.DataContext as CommandViewModel;
        if (_dragCommand!=null && _viewModel.Commands?.Contains(_dragCommand)!=true)
            _dragCommand=null;
        _dragStartPoint = _dragCommand == null ? null : position();
    }

    private void LbxCommands_MouseMove(object sender, MouseEventArgs e) =>
        MoveDrag(e.LeftButton==MouseButtonState.Pressed,()=>e.GetPosition(null),
            command=>DragDrop.DoDragDrop(LbxCommands,command,DragDropEffects.Move));

    internal void MoveDrag(bool pressed,Func<Point> position,Action<CommandViewModel> drag)
    {
        if (!pressed)
        {
            _dragStartPoint = null;
            _dragCommand = null;
            return;
        }
        if (!_dragStartPoint.HasValue || _dragCommand == null) return;
        // A refresh, removal or import may have replaced the item since mouse down.
        if (_viewModel.Commands?.Contains(_dragCommand)!=true)
        {
            _dragStartPoint=null;
            _dragCommand=null;
            return;
        }
        var diff = _dragStartPoint.Value - position();
        if (Math.Abs(diff.X) <= SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) <= SystemParameters.MinimumVerticalDragDistance) return;
        var command = _dragCommand;
        _dragStartPoint = null;
        _dragCommand = null;
        drag(command);
    }

    private void LbxCommands_Drop(object sender, DragEventArgs e)
    {
        if (!TryDrop(e.Data,e.OriginalSource as DependencyObject,
            target=>LbxCommands.ItemContainerGenerator.ItemFromContainer(target) as CommandViewModel)) return;
        e.Handled=true;
        e.Effects=DragDropEffects.Move;
    }

    internal bool TryDrop(System.Windows.IDataObject data,DependencyObject? source,Func<ListBoxItem,CommandViewModel?> resolveTarget)
    {
        if (!data.GetDataPresent(typeof(CommandViewModel))) return false;
        var dropped=data.GetData(typeof(CommandViewModel)) as CommandViewModel;
        if (dropped==null || _viewModel.Commands?.Contains(dropped)!=true) return false;
        var target=FindAncestor<ListBoxItem>(source);
        return target!=null && TryReorderCommand(dropped,resolveTarget(target));
    }

    internal bool TryReorderCommand(CommandViewModel? droppedData,CommandViewModel? targetData)
    {
        if (droppedData==null || targetData==null || _viewModel.Commands==null) return false;
        var oldIndex = _viewModel.Commands.IndexOf(droppedData);
        var newIndex = _viewModel.Commands.IndexOf(targetData);

        // A drop from another settings panel or a removed item has no valid
        // source index. Never select a command outside this panel's collection.
        if (oldIndex<0 || newIndex<0 || oldIndex==newIndex) return false;
        _viewModel.MoveCommand(oldIndex,newIndex);
        _viewModel.SelectedCommand=droppedData;
        return true;
    }

    internal static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        do
        {
            if (current is T t) return t;
            if (current == null) return null;
            current = current switch
            {
                Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current),
                FrameworkContentElement element => element.Parent,
                ContentElement content => ContentOperations.GetParent(content),
                _ => LogicalTreeHelper.GetParent(current)
            };
        } while (current != null);

        return null;
    }

    #endregion
}