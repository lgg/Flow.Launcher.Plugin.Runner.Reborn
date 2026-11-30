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

    public RunnerSettings(RunnerSettingsViewModel viewModel)
    {
        InitializeComponent();

        this._viewModel = viewModel;

        // Set the DataContext to the viewModel
        DataContext = this._viewModel;

        if (!this._viewModel.HasUnsavedChanges) this._viewModel.LoadCommands();

        // Enable drag-drop
        LbxCommands.AllowDrop = true;
        LbxCommands.PreviewMouseLeftButtonDown += LbxCommands_PreviewMouseLeftButtonDown;
        LbxCommands.MouseMove += LbxCommands_MouseMove;
        LbxCommands.Drop += LbxCommands_Drop;

        // Handle unsaved changes warning
        Unloaded += RunnerSettings_Unloaded;
    }

    private void RunnerSettings_Unloaded(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.HasUnsavedChanges) return;
        var result = MessageBox.Show(
            "You have unsaved changes. Do you want to save them?",
            "Unsaved Changes",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (result == DialogResult.Yes) btnSaveChanges_Click(this, new RoutedEventArgs());
        else _viewModel.DiscardChanges();
    }

    private void btnBrowsePath_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            DereferenceLinks = false
        };
        var result = dialog.ShowDialog();
        if (result == true && _viewModel.SelectedCommand != null)
        {
            try { _viewModel.SelectedCommand.Path=ExecutablePathResolver.FormatSelectedPath(dialog.FileName); }
            catch (Exception ex) { MessageBox.Show(ex.Message,"Path selection failed"); }
        }
    }

    private void btnBrowseWorkDir_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new FolderBrowserDialog();
        dialog.Description = "Select working directory";
        if (dialog.ShowDialog() == DialogResult.OK && _viewModel.SelectedCommand != null)
        {
            try { _viewModel.SelectedCommand.WorkingDirectory=ExecutablePathResolver.FormatSelectedPath(dialog.SelectedPath); }
            catch (Exception ex) { MessageBox.Show(ex.Message,"Working directory selection failed"); }
        }
    }

    private void btnSaveChanges_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SaveChanges();
    }

    private void RefreshDisplays_Click(object sender, RoutedEventArgs e) => _viewModel.RefreshDisplays();

    private void BrowseIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Icons and executables|*.png;*.ico;*.exe" };
        if (dialog.ShowDialog() == true && _viewModel.SelectedCommand != null)
        {
            try { _viewModel.SelectedCommand.CustomIconPath = CommandIconService.StoreIcon(dialog.FileName); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Icon import failed"); }
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Runner settings|*.json" };
        var legacy = _viewModel.LegacySettingsFile;
        if (!string.IsNullOrEmpty(legacy))
        {
            dialog.InitialDirectory = System.IO.Path.GetDirectoryName(legacy);
            dialog.FileName = System.IO.Path.GetFileName(legacy);
        }
        if (dialog.ShowDialog() != true) return;
        try
        {
            var summary = _viewModel.ImportCommands(dialog.FileName);
            MessageBox.Show($"Imported {summary.Imported} commands; skipped {summary.Duplicates} identical and {summary.Invalid} invalid entries. {summary.UnavailableIcons} imported custom icons are unavailable locally. Review all imported commands and save to apply.", "Plugin Runner Reborn");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Import failed"); }
    }

    private void btnAdd_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.Add();
        LbxCommands.SelectedItem = _viewModel.SelectedCommand;
    }

    private void BntDelete(object sender, RoutedEventArgs e)
    {
        if (LbxCommands.SelectedItem is CommandViewModel selectedCommand)
            _viewModel.Delete(selectedCommand);
    }

    #region Drag and Drop

    private void LbxCommands_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        _dragCommand = item?.DataContext as CommandViewModel;
        _dragStartPoint = _dragCommand == null ? null : e.GetPosition(null);
    }

    private void LbxCommands_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragStartPoint = null;
            _dragCommand = null;
            return;
        }
        if (!_dragStartPoint.HasValue || _dragCommand == null) return;
        var diff = _dragStartPoint.Value - e.GetPosition(null);
        if (Math.Abs(diff.X) <= SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) <= SystemParameters.MinimumVerticalDragDistance) return;
        var command = _dragCommand;
        _dragStartPoint = null;
        _dragCommand = null;
        DragDrop.DoDragDrop(LbxCommands,command,DragDropEffects.Move);
    }

    private void LbxCommands_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(CommandViewModel))) return;
        var droppedData = e.Data.GetData(typeof(CommandViewModel)) as CommandViewModel;
        var target = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);

        if (droppedData == null || target == null || _viewModel.Commands == null) return;
        var targetData = LbxCommands.ItemContainerGenerator.ItemFromContainer(target) as CommandViewModel;
        if (targetData == null) return;
        var oldIndex = _viewModel.Commands.IndexOf(droppedData);
        var newIndex = _viewModel.Commands.IndexOf(targetData);

        // A drop from another settings panel or a removed item has no valid
        // source index. Never select a command outside this panel's collection.
        if (oldIndex<0 || newIndex<0 || oldIndex==newIndex) return;
        _viewModel.MoveCommand(oldIndex,newIndex);
        _viewModel.SelectedCommand=droppedData;
        e.Handled=true;
        e.Effects=DragDropEffects.Move;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        do
        {
            if (current is T t) return t;
            if (current == null) return null;
            current = current switch
            {
                Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(current),
                FrameworkContentElement element => element.Parent,
                ContentElement content => ContentOperations.GetParent(content),
                _ => LogicalTreeHelper.GetParent(current)
            };
        } while (current != null);

        return null;
    }

    #endregion
}