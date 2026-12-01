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
    internal Func<string?> ChooseFolder {get;set;}
    internal Func<FolderBrowserDialog,DialogResult> ShowFolderDialog {get;set;} = dialog=>dialog.ShowDialog();
    internal Func<MouseEventArgs,Point> ReadDragPosition {get;set;} = e=>e.GetPosition(null);
    internal Func<MouseEventArgs,bool> IsDragPressed {get;set;} = e=>e.LeftButton==MouseButtonState.Pressed;
    internal Action<DependencyObject,CommandViewModel> StartNativeDrag {get;set;} =
        (source,command)=>DragDrop.DoDragDrop(source,command,DragDropEffects.Move);
    internal Func<bool> ConfirmUnsavedSave {get;set;} = ()=>MessageBox.Show(
        "You have unsaved changes. Do you want to save them?", "Unsaved Changes",
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning)==DialogResult.Yes;
    internal Action<string,string> Notify {get;set;} = (message,title)=>MessageBox.Show(message,title);

    internal static string? SelectFileCore(OpenFileDialog dialog,Func<OpenFileDialog,bool?> show) =>
        show(dialog)==true ? dialog.FileName : null;

    private string? SelectFolder() => SelectFolderCore(ShowFolderDialog);

    internal static string? SelectFolderCore(Func<FolderBrowserDialog,DialogResult> show)
    {
        using var dialog = new FolderBrowserDialog { Description = "Select working directory" };
        return show(dialog)==DialogResult.OK ? dialog.SelectedPath : null;
    }

    public RunnerSettings(RunnerSettingsViewModel viewModel)
    {
        ChooseFolder=SelectFolder;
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
        BeginDrag(e.OriginalSource as DependencyObject,()=>ReadDragPosition(e));

    internal void BeginDrag(DependencyObject? source,Func<Point> position)
    {
        _dragStartPoint=null;
        _dragCommand=null;
        try
        {
            var item=FindAncestor<ListBoxItem>(source);
            var command=item?.DataContext as CommandViewModel;
            if (command==null || _viewModel.Commands?.Contains(command)!=true) return;
            _dragStartPoint=position();
            _dragCommand=command;
        }
        catch (Exception ex) when (IsDragBoundaryFailure(ex))
        { NotifySafely(ex.Message,"Drag unavailable"); }
    }

    private void LbxCommands_MouseMove(object sender, MouseEventArgs e) =>
        MoveDrag(IsDragPressed(e),()=>ReadDragPosition(e),
            command=>StartNativeDrag(LbxCommands,command));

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
        Vector diff;
        try { diff=_dragStartPoint.Value-position(); }
        catch (Exception ex)
        {
            // A failed pointer observation invalidates the gesture even
            // when the exception is unexpected and must propagate.
            _dragStartPoint=null;
            _dragCommand=null;
            if (!IsDragBoundaryFailure(ex)) throw;
            NotifySafely(ex.Message,"Drag unavailable");
            return;
        }
        if (Math.Abs(diff.X) <= SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) <= SystemParameters.MinimumVerticalDragDistance) return;
        var command = _dragCommand;
        _dragStartPoint = null;
        _dragCommand = null;
        try { drag(command); }
        catch (Exception ex) when (IsDragBoundaryFailure(ex))
        { NotifySafely(ex.Message,"Drag unavailable"); }
    }

    private static bool IsDragBoundaryFailure(Exception ex) =>
        ex is ArgumentException or InvalidOperationException or NotSupportedException or
            System.Runtime.InteropServices.ExternalException or System.Security.SecurityException;

    private void LbxCommands_Drop(object sender, DragEventArgs e)
    {
        // WPF initializes Effects to AllowedEffects. Returning without
        // clearing it can report a successful move/copy to the drag source
        // even though this reorder-only list did not accept the payload.
        bool moved=(e.AllowedEffects & DragDropEffects.Move)!=0 &&
            TryDrop(e.Data,e.OriginalSource as DependencyObject,
                target=>LbxCommands.ItemContainerGenerator.ItemFromContainer(target) as CommandViewModel);
        e.Effects=moved?DragDropEffects.Move:DragDropEffects.None;
        e.Handled=true;
    }

    internal bool TryDrop(System.Windows.IDataObject data,DependencyObject? source,Func<ListBoxItem,CommandViewModel?> resolveTarget) =>
        TryDropCore(()=>data.GetDataPresent(typeof(CommandViewModel)),
            ()=>data.GetData(typeof(CommandViewModel)),source,resolveTarget);

    internal bool TryDropCore(Func<bool> hasFormat,Func<object?> read,DependencyObject? source,
        Func<ListBoxItem,CommandViewModel?> resolveTarget)
    {
        CommandViewModel? dropped,targetData;
        try
        {
            if (!hasFormat()) return false;
            dropped=read() as CommandViewModel;
            if (dropped==null || _viewModel.Commands?.Contains(dropped)!=true) return false;
            var target=FindAncestor<ListBoxItem>(source);
            if (target==null) return false;
            targetData=resolveTarget(target);
        }
        // External drag providers and stale generated containers can fail.
        // Reject the payload without editing settings or running another drag.
        catch (Exception ex) when (IsDragBoundaryFailure(ex)) { return false; }
        return TryReorderCommand(dropped,targetData);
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