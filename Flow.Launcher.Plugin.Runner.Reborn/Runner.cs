using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Controls;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Flow.Launcher.Plugin.Runner.Reborn.WebSearch;

namespace Flow.Launcher.Plugin.Runner.Reborn;

public class Runner : IPlugin, ISettingProvider, IContextMenu, IResultUpdated
{
    internal static PluginInitContext Context = null!;
    internal static Settings Settings = null!;
    private RunnerSettingsViewModel? _viewModel;
    private WebSearchEngine? _webSearch;
    internal WebSearchEngine WebSearch => _webSearch!;
    public event ResultUpdatedEventHandler? ResultsUpdated;
    private sealed record ActiveConfiguration(Command[] Commands,bool IncludeKeywordMatch,bool PrioritizeExactShortcuts);
    private static ActiveConfiguration _activeConfiguration = new(Array.Empty<Command>(),true,true);

    // Per-instance OS boundaries. Flow's public constructor retains the real
    // implementations; integration fixtures can inspect requests without
    // starting external applications, displaying UAC or moving foreign windows.
    internal Func<ProcessStartInfo,Process?> StartProcess {get;set;} = Process.Start;
    internal Func<Command,WindowPlacementService.Target?> CaptureTarget {get;set;} = WindowPlacementService.Capture;
    internal Func<WindowPlacementService.Target?> CaptureVisibleFlowTarget {get;set;} = WindowPlacementService.CaptureVisibleFlowTarget;
    internal Func<WindowPlacementService.Target,WindowPlacementService.LaunchSnapshot> CaptureSnapshot {get;set;} = WindowPlacementService.BeforeLaunch;
    internal Func<WindowPlacementService.LaunchSnapshot,Process?,string,bool,Action<string>,PlacementCoordinator.Lease?,Task> RelocateWindow {get;set;} = WindowPlacementService.PlaceAsync;
    internal Func<Task<string?>> ExplorerDirectory {get;set;} = ExplorerPathsService.GetForemostPathAsync;
    internal Func<string,bool> HelperExists {get;set;} = File.Exists;
    internal Func<string,string?,string,string,string?,bool,bool,IReadOnlyDictionary<string,string>?,ProcessStartInfo>
        BuildHelperStart {get;set;} = LaunchOptions.BuildHelper;

    internal static void PublishCommands(IEnumerable<Command> commands) =>
        Volatile.Write(ref _activeConfiguration,new ActiveConfiguration(commands.ToArray(),
            Settings?.IncludeKeywordMatch ?? true,Settings?.PrioritizeExactShortcuts ?? true));

    public void Init(PluginInitContext context)
    {
        Context = context;
        Settings = context.API.LoadSettingJsonStorage<Settings>();
        CommandIconService.ConfigureStorage(context.CurrentPluginMetadata.PluginSettingsDirectoryPath);
        Settings.Commands ??= new System.Collections.ObjectModel.ObservableCollection<Command>();
        for (int i = Settings.Commands.Count - 1; i >= 0; i--)
        {
            if (Settings.Commands[i] == null) Settings.Commands.RemoveAt(i);
            else SettingsMigration.Normalize(Settings.Commands[i]);
        }
        PublishCommands(Settings.Commands);
        _viewModel = new RunnerSettingsViewModel(Context);
        _webSearch = new WebSearchEngine(context);
    }

    public List<Result> Query(Query query) => QueryCommands(query,false);

    internal Func<Command,CancellationToken,Task<string>> ResolveQueryIcon {get;set;}=CommandIconService.ResolveForQueryAsync;

    private List<Result> QueryCommands(Query query,bool exactOnly,List<(Result Result,Command Command)>? pendingIcons=null,CancellationToken token=default)
    {
        var active = Volatile.Read(ref _activeConfiguration);
        var matches = CommandSearch.Find(active.Commands,query.Search,
            (shortcut, alias) => Context.API.FuzzySearch(shortcut, alias).Score,
            query.ActionKeyword,active.IncludeKeywordMatch,active.PrioritizeExactShortcuts,token);
        // Capture once for this result batch while Flow is still visible. A retained
        // result can outlive the window being hidden during action invocation.
        token.ThrowIfCancellationRequested();
        var queryTarget = matches.Any(m=>(!exactOnly || m.Exact) && m.Command.WindowPlacement==PlacementMode.FlowLauncher)
            ? TryCaptureVisibleFlowTarget() : null;
        return matches.Where(m=>!exactOnly || m.Exact).Select(m =>
        {
            token.ThrowIfCancellationRequested();
            var command = m.Command.Snapshot();
            var description = string.IsNullOrWhiteSpace(command.Description) ? command.Shortcut : command.Description;
            var withArguments = m.Terms.Length > 0;
            var result=new Result
            {
                Score = m.Score,
                Title = withArguments ? $"{description} → {string.Join(" ", m.Terms)}" : description,
                SubTitle = withArguments
                    ? $"[{command.Shortcut}] Run with arguments: {string.Join(" ", m.Terms)}"
                    : $"[{command.Shortcut}] {GetPathPreview(command.Path)}",
                AutoCompleteText = CommandSearch.AutoComplete(query.ActionKeyword,command,m.Terms),
                AsyncAction = _ => RunCommandAsync(command, m.Terms, queryTarget),
                IcoPath = pendingIcons==null?CommandIconService.Resolve(command):CommandIconService.DefaultIcon
            };
            pendingIcons?.Add((result,command));
            return result;
        }).ToList();
    }

    Task<List<Result>> IAsyncPlugin.QueryAsync(Query query,CancellationToken token) => QueryAsync(query,token);

    public async Task<List<Result>> QueryAsync(Query query,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var web=_webSearch;
        var snapshot=web?.Snapshot();
        var pendingIcons=new List<(Result Result,Command Command)>();
        var commands=QueryCommands(query,snapshot!=null && WebSearchEngine.IsExplicitSearchWithTerms(snapshot,query),pendingIcons,token);
        await FillQueryIconsAsync(pendingIcons,token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if(web==null || snapshot==null || !snapshot.Enabled) return commands;
        return await web.SearchAsync(snapshot,query,commands,results=>ResultsUpdated?.Invoke(this,
            new ResultUpdatedEventArgs{Results=results,Query=query,Token=token}),token).ConfigureAwait(false);
    }

    internal async Task FillQueryIconsAsync(List<(Result Result,Command Command)> pending,CancellationToken token)
    {
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TimeSpan.FromMilliseconds(200));
        async Task Fill((Result Result,Command Command) item)
        {
            try
            {
                budget.Token.ThrowIfCancellationRequested();
                var icon=await ResolveQueryIcon(item.Command,budget.Token).WaitAsync(budget.Token).ConfigureAwait(false);
                budget.Token.ThrowIfCancellationRequested();
                item.Result.IcoPath=icon;
            }
            catch(OperationCanceledException) when(budget.IsCancellationRequested) { }
            catch(Exception ex) {Warn(Context,"Query icon unavailable: "+ex.GetType().Name);}
        }
        int cursor=-1;
        async Task Worker()
        {
            while(!budget.IsCancellationRequested)
            {
                int next=Interlocked.Increment(ref cursor);
                if(next>=pending.Count)return;
                await Fill(pending[next]).ConfigureAwait(false);
            }
        }
        await Task.WhenAll(Enumerable.Range(0,Math.Min(4,pending.Count)).Select(_=>Worker())).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
    }

    public List<Result> LoadContextMenus(Result selected) => _webSearch?.ContextMenus(selected) ?? new();

    public Control CreateSettingPanel()
    {
        var panel=new UserControl{HorizontalContentAlignment=System.Windows.HorizontalAlignment.Stretch,VerticalContentAlignment=System.Windows.VerticalAlignment.Stretch,ClipToBounds=true};
        panel.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary{Source=new Uri("pack://application:,,,/Flow.Launcher.Plugin.Runner.Reborn;component/Resources/FluentStyles.xaml")});
        var grid=new Grid{ClipToBounds=true};
        grid.RowDefinitions.Add(new RowDefinition{Height=System.Windows.GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition());
        var tabs=new TabControl{Height=44,MinHeight=44,HorizontalAlignment=System.Windows.HorizontalAlignment.Stretch,
            Style=(System.Windows.Style)panel.Resources["RebornSettingsNavigation"]};
        var tabStyle=(System.Windows.Style)panel.Resources["RebornSettingsNavigationItem"];
        tabs.Items.Add(new TabItem{Header="Commands",Style=tabStyle});
        tabs.Items.Add(new TabItem{Header="Web Search",Style=tabStyle});
        var commands=new RunnerSettings(_viewModel!);
        var web=new WebSettingsPanel(_webSearch!);
        System.Windows.PresentationSource.AddSourceChangedHandler(panel,(_,args)=>
        {
            if(args.OldSource!=null && args.NewSource==null)web.PreserveDetachedDraft();
            else if(args.NewSource!=null)web.ResumeDraft();
        });
        Grid.SetRow(commands,1);Grid.SetRow(web,1);
        System.Windows.Controls.Panel.SetZIndex(tabs,10);
        commands.ClipToBounds=true;web.ClipToBounds=true;
        grid.Children.Add(tabs);grid.Children.Add(commands);grid.Children.Add(web);
        void Select()
        {
            commands.Visibility=tabs.SelectedIndex==1?System.Windows.Visibility.Collapsed:System.Windows.Visibility.Visible;
            web.Visibility=tabs.SelectedIndex==1?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
        }
        tabs.SelectionChanged+=(sender,args)=>{if(ReferenceEquals(args.Source,tabs))Select();};
        tabs.SelectedIndex=0;Select();
        panel.Content=grid;
        return panel;
    }

    internal static string GetPathPreview(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return "No path specified";

        const int maxLength = 60;
        if (path.Length <= maxLength)
            return path;

        // Show start and end of path with ellipsis in middle
        var partLength = (maxLength - 3) / 2;
        return path.Substring(0, partLength) + "..." + path.Substring(path.Length - partLength);
    }

    private static bool EnsureCurrent(Command command)
    {
        if (CommandSearch.IsCurrent(Volatile.Read(ref _activeConfiguration).Commands,command)) return true;
        ShowMessage(Context,"Command changed","This command was changed or removed. Search again to run its current configuration.");
        return false;
    }

    private WindowPlacementService.Target? TryCaptureVisibleFlowTarget()
    {
        try { return CaptureVisibleFlowTarget(); }
        catch (Exception ex) { Warn(Context,"Visible Flow monitor capture failed: "+ex.Message); return null; }
    }

    private async ValueTask<bool> RunCommandAsync(Command command, IEnumerable<string>? terms, WindowPlacementService.Target? queryTarget)
    {
        // Register invocation order and capture the monitor before any async preparation.
        if (!EnsureCurrent(command)) return false;
        if (!SettingsMigration.IsValidCommand(command))
        {
            ShowMessage(Context,"Invalid command","Review the command path, shortcut and launch fields in settings.");
            return false;
        }
        using var ticket=PlacementCoordinator.Register();
        try
        {
            WindowPlacementService.Target? target=null;
            try
            {
                // Prefer the actual visible window at selection time (including a
                // monitor change after query creation), then this result batch's
                // snapshot. Never apply the Flow snapshot to another mode.
                target=command.WindowPlacement==PlacementMode.FlowLauncher
                    ? TryCaptureVisibleFlowTarget() ?? queryTarget ?? CaptureTarget(command)
                    : CaptureTarget(command);
                if (command.WindowPlacement==PlacementMode.FlowLauncher && target==null)
                    Warn(Context,"Flow monitor unavailable; using system placement.");
            }
            catch (Exception ex) { Warn(Context,"Monitor capture failed; launching with system placement: "+ex.Message); }
            // Capture the directory template once. In particular, do not
            // expand it again after asynchronous Explorer discovery, where a
            // changed environment variable could redirect an explicit relative target.
            string executable=ExecutablePathResolver.Normalize(command.Path);
            string directory=ExecutablePathResolver.NormalizeDirectory(command.WorkingDirectory);
            if (string.Equals(directory,"{explorer}",StringComparison.OrdinalIgnoreCase))
                directory=await ExplorerDirectory() ?? "";
            return await Task.Run(() => RunCommand(command, GetProcessArguments(command, terms, executable, directory), target,ticket));
        }
        catch (FormatException ex)
        {
            ShowMessage(Context,"Error: Invalid Arguments Format", ex.Message);
            return false;
        }
        catch (Exception ex)
        {
            LogFailure(Context, "Could not prepare command", ex);
            ShowMessage(Context,"Error: Cannot Prepare Command", ex.Message);
            return false;
        }
    }

    private bool RunCommand(Command command, ProcessArguments args, WindowPlacementService.Target? target,PlacementCoordinator.Ticket ticket)
    {
        PlacementCoordinator.Lease? placementLease=null;
        try
        {
            // Path resolution and Explorer discovery can take time. Recheck before
            // launching so an invalidated result cannot start an old target.
            if (!EnsureCurrent(command)) return false;

            // Validate that the file exists
            if (string.IsNullOrWhiteSpace(args.FileName))
            {
                ShowMessage(Context,"Error: Command Path Missing",
                    $"The command '{command.Description}' does not have a valid path configured.\n\n" +
                    "Please edit the command in the settings and specify the executable path.");
                return false;
            }

            if (!args.IsResolved)
            {
                ShowMessage(Context,"Error: File Not Found",
                    $"The file does not exist:\n{args.FileName}\n\n" +
                    $"Command: {command.Description}\n" +
                    $"Please verify the path in the plugin settings.");
                Warn(Context, $"File not found: {args.FileName}");
                return false;
            }

            string? directory=LaunchOptions.SelectWorkingDirectory(args.FileName,args.WorkingDirectory,
                Directory.Exists,out bool directoryUnavailable);
            if (directoryUnavailable)
            {
                ShowMessage(Context,"Working Directory Unavailable",
                    $"The working directory is unavailable or unsupported by the command:\n{args.WorkingDirectory}\n\n"+
                    (directory!=null ? $"Using: {directory}" : "Windows will use its default working directory."));
                Warn(Context,$"Working directory unavailable or unsupported: {args.WorkingDirectory}");
            }
            var placementKey=WindowPlacementService.PlacementKey(args.FileName);
            bool batch=LaunchOptions.IsBatch(args.FileName);
            // Establish invocation order before adding any native placement hint.
            // A stale request still launches the program but must not place its window.
            bool elevatedHelperRequested=command.RunAsAdministrator && (target!=null || batch) &&
                !ExecutablePathResolver.IsUrl(args.FileName);
            bool latest;
            if (elevatedHelperRequested)
            {
                latest=PlacementCoordinator.Supersede(placementKey,ticket);
                if(!latest)target=null;
            }
            else if (target!=null)
            {
                placementLease=PlacementCoordinator.Begin(placementKey,ticket);
                latest=placementLease!=null;
                if(!latest)target=null;
            }
            else latest=PlacementCoordinator.Supersede(placementKey,ticket);
            string? remoteToken=null;
            if(latest && !RemotePlacementCoordinator.Shared.Advance(placementKey,ticket.Sequence,
                elevatedHelperRequested && target!=null,out remoteToken))
            {
                target=null;placementLease?.Dispose();placementLease=null;
                Warn(Context,"Remote placement coordination unavailable; launching without relocation.");
            }
            // The helper receives original arguments; each launch process may
            // add a native hint only after capturing its own valid baseline.
            // An explicit new Terminal window must never relocate an existing terminal window.
            bool moveExisting=WindowPlacementService.AllowsExistingWindowMove(
                args.FileName,args.Arguments,command.MoveExistingWindow);
            if (elevatedHelperRequested && (target!=null || batch))
            {
                // One explicit UAC prompt; the helper launches only the configured target.
                var helper = Path.Combine(Path.GetDirectoryName(typeof(Runner).Assembly.Location)!,
                    "PlacementHelper", "RunnerReborn.PlacementHelper.exe");
                if (HelperExists(helper))
                {
                    var helperStart = BuildHelperStart(helper, target?.Device, args.FileName,
                        args.Arguments, directory, moveExisting, command.HideConsoleWindow,args.BatchValues);
                    if (!EnsureCurrent(command)) return false;
                    // File discovery and helper request serialization may have
                    // taken time. A newer invocation must not be superseded by
                    // this older request while it is still in our process.
                    if (target!=null && !PlacementCoordinator.Supersede(placementKey,ticket))
                    {
                        helperStart=BuildHelperStart(helper,null,args.FileName,
                            args.Arguments,directory,false,command.HideConsoleWindow,args.BatchValues);
                        if (!EnsureCurrent(command)) return false;
                    }
                    if(target!=null && remoteToken!=null && helperStart.ArgumentList.Count>=6 && !string.IsNullOrEmpty(helperStart.ArgumentList[0]))
                    {
                        var tokenArgument="placement:"+remoteToken;
                        long length=CommandArguments.Quote(helperStart.FileName).Length+2L+
                            helperStart.ArgumentList.Sum(value=>(long)CommandArguments.Quote(value).Length+1)+CommandArguments.Quote(tokenArgument).Length+1L;
                        if(length>CommandArguments.MaximumCommandLineLength)
                        {
                            helperStart=BuildHelperStart(helper,null,args.FileName,args.Arguments,directory,false,command.HideConsoleWindow,args.BatchValues);
                            Warn(Context,"Placement request too long; launching without relocation.");
                        }
                        else helperStart.ArgumentList.Add(tokenArgument);
                    }
                    DisposeStartedProcess(StartProcess(helperStart),Context);
                    return true;
                }
                if (args.BatchValues is {Count:>0})
                {
                    ShowMessage(Context,"Cannot launch elevated batch command","The placement helper is missing. Reinstall Reborn to safely pass batch arguments.");
                    return false;
                }
                Warn(Context, "Elevated placement helper missing; using direct elevated launch.");
                ShowMessage(Context,"Plugin Runner Reborn", "Elevated helper missing. The application will launch normally; placement or hidden-console behavior may be unavailable.");
                // The fallback is a direct elevated launch, not an elevated placement worker.
                target=null;
            }
            var startInfo = LaunchOptions.Build(args.FileName, args.Arguments, directory,
                command.RunAsAdministrator, command.HideConsoleWindow,args.BatchValues);
            WindowPlacementService.LaunchSnapshot? snapshot=null;
            if (target!=null && placementLease!=null)
            {
                try { snapshot=CaptureSnapshot(target); }
                catch (Exception ex)
                {
                    Warn(Context,"Window snapshot unavailable; launching without relocation: "+ex.Message);
                    placementLease?.Dispose();
                    placementLease=null;
                }
            }
            if (placementLease?.Token.IsCancellationRequested==false)
                WindowPlacementService.ApplyNativePositionHint(startInfo,snapshot,
                    message=>Warn(Context,message));
            if (placementLease?.Token.IsCancellationRequested==true)
            {
                // A later invocation may supersede this one during snapshot
                // creation. Do not retain our injected native position hint.
                startInfo=LaunchOptions.Build(args.FileName,args.Arguments,directory,
                    command.RunAsAdministrator,command.HideConsoleWindow,args.BatchValues);
                snapshot=null;
                placementLease.Dispose();
                placementLease=null;
            }
            if (!EnsureCurrent(command)) return false;
            var launched = StartProcess(startInfo);
            if (snapshot != null)
            {
                // A successfully started application remains a successful launch
                // even if the optional relocation worker fails to start.
                var context=Context;
                try
                {
                    var relocation=RelocateWindow(snapshot, launched, args.FileName,
                        moveExisting, message =>
                        {
                            Warn(context,message);
                            if (!command.RunAsAdministrator &&
                                !ExecutablePathResolver.IsUrl(args.FileName) &&
                                Path.GetFileName(args.FileName).Equals("taskmgr.exe",StringComparison.OrdinalIgnoreCase))
                                ShowMessage(context,"Task Manager placement", "If Task Manager is already running, enable Move existing window. If Windows self-elevated it, use an explicitly configured administrator command.");
                        },placementLease);
                    placementLease=null; // Returned task owns lease and process handle.
                    _ = ObserveRelocationAsync(relocation,context);
                }
                catch (Exception ex)
                {
                    // A synchronous throw before returning a task leaves ownership
                    // with this caller; the outer finally releases the lease.
                    DisposeStartedProcess(launched,context);
                    Warn(context,"Window placement could not start: "+ex.Message);
                }
            }
            else DisposeStartedProcess(launched,Context);
        }
        catch (Win32Exception w32Ex)
        {
            // If a command needs elevation and the user hits "No" on the UAC dialog
            if (w32Ex.NativeErrorCode == 1223)
                return false;

            // File not found or other Win32 errors
            if (w32Ex.NativeErrorCode == 2) // ERROR_FILE_NOT_FOUND
            {
                ShowMessage(Context,"Error: Cannot Start Process",
                    $"Windows cannot find the specified file:\n{command.Path}\n\n" +
                    $"Error: {w32Ex.Message}\n\n" +
                    "If you're trying to run a shell command (like 'echo' or 'dir'), " +
                    "you need to run it through cmd.exe or powershell.exe.\n\n" +
                    "Example: C:\\Windows\\System32\\cmd.exe\n" +
                    "Arguments: /c echo \"Test\"");
            }
            else
            {
                ShowMessage(Context,"Error: Failed to Start Process",
                    $"An error occurred while trying to start:\n{command.Path}\n\n" +
                    $"Error Code: {w32Ex.NativeErrorCode}\n" +
                    $"Message: {w32Ex.Message}");
            }
            
            LogFailure(Context, "Failed to start process", w32Ex);
            return false;
        }
        catch (FormatException ex)
        {
            ShowMessage(Context,"Error: Invalid Arguments Format",
                $"The arguments format for command '{command.Description}' is invalid.\n\n" +
                ex.Message+"\n\nPlease check the Arguments field in the plugin settings.\n\n" +
                "Use {0}, {1}, {2}... for positional arguments or {*} for all arguments.");
            LogFailure(Context, "Argument format was invalid", ex);
            return false;
        }
        catch (Exception ex)
        {
            ShowMessage(Context,"Error: Unexpected Error",
                $"An unexpected error occurred while running:\n{command.Description}\n\n" +
                $"Error: {ex.Message}\n\n" +
                "Check the Flow Launcher logs for more details.");
            LogFailure(Context, "Unexpected error running command", ex);
            return false;
        }

        finally { placementLease?.Dispose(); }

        return true;
    }

    private static void Warn(PluginInitContext context,string message)
    {
        try { context.API.LogWarn(nameof(Runner),message); }
        catch (Exception) { /* Logging is best effort, never part of launch success. */ }
    }

    private static void ShowMessage(PluginInitContext context,string title,string message)
    {
        try { context.API.ShowMsg(title,message); }
        catch (Exception) { /* A host notification failure must not change the launch outcome. */ }
    }

    private static void LogFailure(PluginInitContext context,string message,Exception exception)
    {
        try { context.API.LogException(nameof(Runner),message,exception); }
        catch (Exception) { /* Preserve the original launch failure. */ }
    }

    private static void DisposeStartedProcess(Process? process,PluginInitContext context)
    {
        try { process?.Dispose(); }
        catch (Exception ex) { Warn(context,"Could not release launched process handle: "+ex.Message); }
    }

    private static async Task ObserveRelocationAsync(Task relocation,PluginInitContext context)
    {
        try { await relocation.ConfigureAwait(false); }
        catch (Exception ex)
        {
            // The returned worker owns cleanup. Observe unexpected task faults
            // without treating the already-started application as a failed launch.
            Warn(context,"Window placement worker failed: "+ex.Message);
        }
    }

    private ProcessArguments GetProcessArguments(Command c, IEnumerable<string>? terms, string capturedExecutable,string directory)
    {
        var resolved=ExecutablePathResolver.ResolveCaptured(capturedExecutable,directory);
        var executable = resolved ?? capturedExecutable;
        var batch=resolved!=null && LaunchOptions.IsBatch(resolved) ? CommandArguments.FormatBatch(c.ArgumentsFormat,terms) : null;
        return new ProcessArguments
        {
            FileName = executable,
            IsResolved = resolved != null,
            Arguments = batch?.Arguments ?? CommandArguments.Format(c.ArgumentsFormat,terms),
            BatchValues = batch?.Environment,
            WorkingDirectory = ExecutablePathResolver.WorkingDirectoryFromLiteral(directory,executable,Path.GetFullPath)
        };
    }

    private sealed class ProcessArguments
    {
        public string FileName { get; init; } = "";
        public bool IsResolved { get; init; }
        public string Arguments { get; init; } = "";
        public IReadOnlyDictionary<string,string>? BatchValues { get; init; }
        public string? WorkingDirectory { get; init; }
    }
}