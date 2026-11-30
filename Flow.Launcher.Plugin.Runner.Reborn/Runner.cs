using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;

namespace Flow.Launcher.Plugin.Runner.Reborn;

public class Runner : IPlugin, ISettingProvider
{
    internal static PluginInitContext Context = null!;
    internal static Settings Settings = null!;
    private RunnerSettingsViewModel? _viewModel;

    public void Init(PluginInitContext context)
    {
        Context = context;
        Settings = context.API.LoadSettingJsonStorage<Settings>();
        CommandIconService.ConfigureStorage(context.CurrentPluginMetadata.PluginSettingsDirectoryPath);
        Settings.Commands ??= new System.Collections.ObjectModel.ObservableCollection<Command>();
        _viewModel = new RunnerSettingsViewModel(Context);
    }

    public List<Result> Query(Query query)
    {
        List<Result> results;

        var search = query.Search;
        var splittedSearch = CommandArguments.Parse(search);

        // triggers when an action keyword is set
        // shows all possible plugin commands
        if (splittedSearch.Length == 0)
        {
            results = Settings.Commands.Where(c => c != null)
                .Select(c =>
                    new Result
                    {
                        Score = 50,
                        Title = string.IsNullOrWhiteSpace(c.Description) ? c.Shortcut : c.Description,
                        SubTitle = $"[{c.Shortcut}] {GetPathPreview(c.Path)}",
                        AutoCompleteText = GetAutoCompleteText(query.ActionKeyword, c.Shortcut, !string.IsNullOrEmpty(c.ArgumentsFormat)),
                        AsyncAction = _ => RunCommandAsync(c),
                        IcoPath = CommandIconService.Resolve(c)
                    })
                .ToList();
        }
        // triggers when no action keyword is set
        else
        {
            var shortcut = splittedSearch[0];

            var terms = splittedSearch[1..];

            // exact match found and shows to the user command is being run with arguments
            // score gets a boost based on how close the number of terms match. For example, if you have 3
            // identical keywords, each with a different number of parameters then they will be sorted based on
            // closeness to the number of parameters the user has typed.
            //
            // for example if the user types `pt hello there`, then a {0} and {1} version will have the lowest ranking
            // while the version with {2} will have the highest, followed by {3}, {4}...{*}.
            results = Settings.Commands.Where(c => c != null && string.Equals(c.Shortcut, shortcut, StringComparison.OrdinalIgnoreCase))
                .Select(c => new Result
                {
                    Score = CommandArguments.Rank(c.ArgumentsFormat, terms.Length),
                    Title = terms.Length > 0
                        ? $"{(string.IsNullOrWhiteSpace(c.Description) ? c.Shortcut : c.Description)} → {string.Join(" ", terms)}"
                        : (string.IsNullOrWhiteSpace(c.Description) ? c.Shortcut : c.Description),
                    SubTitle = terms.Length > 0
                        ? $"[{c.Shortcut}] Run with arguments: {string.Join(" ", terms)}"
                        : $"[{c.Shortcut}] {GetPathPreview(c.Path)}",
                    AutoCompleteText = GetAutoCompleteText(query.ActionKeyword, c.Shortcut, !string.IsNullOrEmpty(c.ArgumentsFormat)),
                    AsyncAction = _ => RunCommandAsync(c, terms),
                    IcoPath = CommandIconService.Resolve(c)
                })
                .ToList();

            // no exact match found, tries to find a fuzzy match against existing plugin commands
            if (!results.Any()) results = FuzzySearchCommand(shortcut, terms, query.ActionKeyword);
        }

        return results;
    }

    public Control CreateSettingPanel()
    {
        return new RunnerSettings(_viewModel!);
    }

    private List<Result> FuzzySearchCommand(string shortcut, string[] terms, string actionKeyword)
    {
        return Settings.Commands.Where(c => c != null && !string.IsNullOrWhiteSpace(c.Shortcut)).Select(c => new Result
            {
                Score = Context.API.FuzzySearch(shortcut, c.Shortcut).Score,
                Title = string.IsNullOrWhiteSpace(c.Description) ? c.Shortcut : c.Description,
                SubTitle = $"[{c.Shortcut}] {GetPathPreview(c.Path)}",
                AutoCompleteText = GetAutoCompleteText(actionKeyword, c.Shortcut, !string.IsNullOrEmpty(c.ArgumentsFormat)),
                AsyncAction = _ => RunCommandAsync(c, terms),
                IcoPath = CommandIconService.Resolve(c)
            }).Where(r => r.Score > 0)
            .ToList();
    }

    private static string GetAutoCompleteText(string actionKeyword, string shortcut, bool hasArguements) 
        => string.IsNullOrWhiteSpace(actionKeyword)
            ? $"{shortcut}{(hasArguements ? " " : string.Empty)}"
            : $"{actionKeyword} {shortcut}{(hasArguements ? " " : string.Empty)}";

    private static string GetPathPreview(string? path)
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

    private async ValueTask<bool> RunCommandAsync(Command command, IEnumerable<string>? terms = null)
    {
        // Capture the launcher monitor before any await or UAC prompt can hide/move it.
        try
        {
            var target = WindowPlacementService.Capture(command);
            string? explorer = string.Equals(ExecutablePathResolver.Normalize(command.WorkingDirectory), "{explorer}", StringComparison.OrdinalIgnoreCase)
                ? ExplorerPathsService.GetOpenExplorerPaths().FirstOrDefault() : null;
            return await Task.Run(() => RunCommand(command, GetProcessArguments(command, terms, explorer), target));
        }
        catch (FormatException ex)
        {
            Context.API.ShowMsg("Error: Invalid Arguments Format", ex.Message);
            return false;
        }
        catch (Exception ex)
        {
            Context.API.LogException(nameof(Runner), "Could not prepare command", ex);
            Context.API.ShowMsg("Error: Cannot Prepare Command", ex.Message);
            return false;
        }
    }

    private bool RunCommand(Command command, ProcessArguments args, WindowPlacementService.Target? target)
    {
        try
        {
            
            // Validate that the file exists
            if (string.IsNullOrEmpty(args.FileName))
            {
                Context.API.ShowMsg("Error: Command Path Missing",
                    $"The command '{command.Description}' does not have a valid path configured.\n\n" +
                    "Please edit the command in the settings and specify the executable path.");
                return false;
            }

            if (!args.IsResolved)
            {
                Context.API.ShowMsg("Error: File Not Found",
                    $"The file does not exist:\n{args.FileName}\n\n" +
                    $"Command: {command.Description}\n" +
                    $"Please verify the path in the plugin settings.");
                Context.API.LogWarn(nameof(Runner), $"File not found: {args.FileName}");
                return false;
            }

            string? directory = Directory.Exists(args.WorkingDirectory) ? args.WorkingDirectory : null;
            if (directory == null && !string.IsNullOrWhiteSpace(args.WorkingDirectory))
            {
                Context.API.ShowMsg("Error: Working Directory Not Found",
                    $"The working directory does not exist:\n{args.WorkingDirectory}\n\nUsing the executable's directory when available.");
                Context.API.LogWarn(nameof(Runner), $"Working directory not found: {args.WorkingDirectory}");
                if (!ExecutablePathResolver.IsUrl(args.FileName))
                {
                    var fallback = Path.GetDirectoryName(args.FileName);
                    if (Directory.Exists(fallback)) directory = fallback;
                }
            }
            bool hiddenBatch = command.HideConsoleWindow && LaunchOptions.IsBatch(args.FileName);
            string arguments = WindowPlacementService.PrepareArguments(args.FileName, args.Arguments, target);
            // An explicit new Terminal window must never relocate an existing terminal window.
            bool moveExisting = command.MoveExistingWindow &&
                !(WindowPlacementService.IsTerminalAlias(args.FileName) && TerminalArguments.RequestsNewWindow(args.Arguments));
            if (command.RunAsAdministrator && (target != null || hiddenBatch) && !ExecutablePathResolver.IsUrl(args.FileName))
            {
                // One explicit UAC prompt; the helper launches only the configured target.
                var helper = Path.Combine(Path.GetDirectoryName(typeof(Runner).Assembly.Location)!,
                    "PlacementHelper", "RunnerReborn.PlacementHelper.exe");
                if (File.Exists(helper))
                {
                    var helperStart = LaunchOptions.BuildHelper(helper, target?.Device, args.FileName,
                        arguments, directory, moveExisting, command.HideConsoleWindow);
                    Process.Start(helperStart)?.Dispose();
                    return true;
                }
                Context.API.LogWarn(nameof(Runner), "Elevated placement helper missing; using direct elevated launch.");
                Context.API.ShowMsg("Plugin Runner Reborn", "Elevated helper missing. The application will launch normally; placement or hidden-console behavior may be unavailable.");
            }
            var startInfo = LaunchOptions.Build(args.FileName, arguments, directory,
                command.RunAsAdministrator, command.HideConsoleWindow);
            var snapshot = target == null ? null : WindowPlacementService.BeforeLaunch(target);
            var launched = Process.Start(startInfo);
            if (snapshot != null)
                _ = WindowPlacementService.PlaceAsync(snapshot, launched, args.FileName,
                    moveExisting, message => Context.API.LogWarn(nameof(Runner), message));
            else launched?.Dispose();
        }
        catch (Win32Exception w32Ex)
        {
            // If a command needs elevation and the user hits "No" on the UAC dialog
            if (w32Ex.NativeErrorCode == 1223)
                return false;

            // File not found or other Win32 errors
            if (w32Ex.NativeErrorCode == 2) // ERROR_FILE_NOT_FOUND
            {
                Context.API.ShowMsg("Error: Cannot Start Process",
                    $"Windows cannot find the specified file:\n{command.Path}\n\n" +
                    $"Error: {w32Ex.Message}\n\n" +
                    "If you're trying to run a shell command (like 'echo' or 'dir'), " +
                    "you need to run it through cmd.exe or powershell.exe.\n\n" +
                    "Example: C:\\Windows\\System32\\cmd.exe\n" +
                    "Arguments: /c echo \"Test\"");
            }
            else
            {
                Context.API.ShowMsg("Error: Failed to Start Process",
                    $"An error occurred while trying to start:\n{command.Path}\n\n" +
                    $"Error Code: {w32Ex.NativeErrorCode}\n" +
                    $"Message: {w32Ex.Message}");
            }
            
            Context.API.LogException(nameof(Runner), "Failed to start process", w32Ex);
            return false;
        }
        catch (FormatException ex)
        {
            Context.API.ShowMsg("Error: Invalid Arguments Format",
                $"The arguments format for command '{command.Description}' is invalid.\n\n" +
                "Please check the Arguments field in the plugin settings.\n\n" +
                "Use {0}, {1}, {2}... for positional arguments or {*} for all arguments.");
            Context.API.LogException(nameof(Runner), "Argument format was invalid", ex);
            return false;
        }
        catch (Exception ex)
        {
            Context.API.ShowMsg("Error: Unexpected Error",
                $"An unexpected error occurred while running:\n{command.Description}\n\n" +
                $"Error: {ex.Message}\n\n" +
                "Check the Flow Launcher logs for more details.");
            Context.API.LogException(nameof(Runner), "Unexpected error running command", ex);
            return false;
        }

        return true;
    }

    private ProcessArguments GetProcessArguments(Command c, IEnumerable<string>? terms, string? explorer)
    {
        var resolved = ExecutablePathResolver.Resolve(c.Path);
        var executable = resolved ?? ExecutablePathResolver.Normalize(c.Path);
        return new ProcessArguments
        {
            FileName = executable,
            IsResolved = resolved != null,
            Arguments = CommandArguments.Format(c.ArgumentsFormat, terms),
            WorkingDirectory = ExecutablePathResolver.WorkingDirectory(c.WorkingDirectory, executable,
                () => explorer)
        };
    }

    private sealed class ProcessArguments
    {
        public string FileName { get; init; } = "";
        public bool IsResolved { get; init; }
        public string Arguments { get; init; } = "";
        public string? WorkingDirectory { get; init; }
    }
}