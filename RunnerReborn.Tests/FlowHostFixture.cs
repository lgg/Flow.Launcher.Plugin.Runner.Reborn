using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.SharedModels;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;

namespace RunnerReborn.Tests;

// No real Flow instance, UI notification, process or elevation is required.
// Unknown API calls fail rather than quietly manufacturing successful results.
public class FakeFlowApi : DispatchProxy
{
    internal Settings Settings {get;set;} = new();
    internal string DirectoryPath {get;set;} = "";
    internal List<(string Title,string Detail)> Messages {get;} = new();
    internal List<string> Warnings {get;} = new();
    internal List<Exception> Exceptions {get;} = new();
    internal Func<string,string,int> Fuzzy {get;set;} = (_,_)=>0;
    internal List<(string Url,bool? Private)> WebLaunches {get;} = new();
    internal List<string> CopiedUrls {get;} = new();
    internal List<string> ChangedQueries {get;} = new();
    internal List<string> SuggestionRequests {get;} = new();
    internal Func<string,System.Threading.CancellationToken,System.Threading.Tasks.Task<string>> WebResponse {get;set;} = (_,_)=>System.Threading.Tasks.Task.FromResult("[]");
    internal Func<string,System.Threading.CancellationToken,System.Threading.Tasks.Task<Stream>>? WebStreamResponse {get;set;}
    internal bool SkipSave {get;set;}
    internal bool FailSave {get;set;}
    internal Action? BeforeSave {get;set;}
    internal Func<string,string>? TransformSavedPayload {get;set;}
    internal bool FailRequery {get;set;}
    internal bool FailMessages {get;set;}
    internal bool FailWarnings {get;set;}
    internal bool FailExceptionLogging {get;set;}
    internal int SaveCalls {get;private set;}
    internal int RequeryCalls {get;private set;}
    internal int FuzzyCalls {get;private set;}
    internal List<Exception> CallbackAssertionFailures {get;} = new();
    internal List<string> UnexpectedCalls {get;} = new();

    protected override object? Invoke(MethodInfo? method,object?[]? args)
    {
        if (method==null) throw new ArgumentNullException(nameof(method));
        try
        {
        switch (method.Name)
        {
            case "LoadSettingJsonStorage": return Settings;
            case "SaveSettingJsonStorage":
                SaveCalls++;
                if (FailSave) throw new IOException("fixture storage failed");
                BeforeSave?.Invoke();
                if (!SkipSave)
                {
                    var payload=JsonSerializer.Serialize(Settings);
                    File.WriteAllText(Path.Combine(DirectoryPath,"Settings.json"),TransformSavedPayload?.Invoke(payload) ?? payload);
                }
                return null;
            case "ShowMsg":
                Messages.Add(((string)args![0]!,(string)args[1]!));
                if(FailMessages)throw new IOException("fixture message failed");
                return null;
            case "LogWarn":
                Warnings.Add((string)args![1]!);
                if(FailWarnings)throw new IOException("fixture warning failed");
                return null;
            case "LogException":
                Exceptions.Add((Exception)args![2]!);
                if(FailExceptionLogging)throw new IOException("fixture exception logging failed");
                return null;
            case "ReQuery":
                RequeryCalls++;
                if (FailRequery) throw new InvalidOperationException("fixture requery failed");
                return null;
            case "OpenWebUrl":
                WebLaunches.Add((args![0]!.ToString()!, (bool?)args[1]));
                return null;
            case "CopyToClipboard":
                CopiedUrls.Add((string)args![0]!);return null;
            case "ChangeQuery":
                ChangedQueries.Add((string)args![0]!);return null;
            case "HttpGetStreamAsync":
                var request=(string)args![0]!;
                SuggestionRequests.Add(request);
                var cancellation=(System.Threading.CancellationToken)args[1]!;
                return WebStreamResponse!=null?WebStreamResponse(request,cancellation):ToStream(WebResponse(request,cancellation));
            case "FuzzySearch":
                FuzzyCalls++;
                return new MatchResult(true,SearchPrecisionScore.None){RawScore=Fuzzy((string)args![0]!,(string)args[1]!)};
            default:
                UnexpectedCalls.Add(method.Name);
                throw new NotSupportedException("Unexpected host call: "+method.Name);
        }
        }
        catch (Xunit.Sdk.XunitException ex)
        {
            // Production deliberately contains host API exceptions. Preserve
            // test assertion failures for verification after the call returns.
            CallbackAssertionFailures.Add(ex);
            throw;
        }
    }

    private static async System.Threading.Tasks.Task<Stream> ToStream(System.Threading.Tasks.Task<string> response) => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(await response));

    internal void VerifyCallbacks()
    {
        Assert.Empty(UnexpectedCalls);
        Assert.Empty(CallbackAssertionFailures);
    }
}

internal sealed class FlowHostFixture : IDisposable
{
    private readonly Settings? _previousSettings=Flow.Launcher.Plugin.Runner.Reborn.Runner.Settings;
    private readonly PluginInitContext? _previousContext=Flow.Launcher.Plugin.Runner.Reborn.Runner.Context;
    internal DirectoryInfo Folder {get;}=Directory.CreateTempSubdirectory("reborn-host-");
    internal FakeFlowApi Host {get;}
    internal PluginInitContext Context {get;}
    internal Runner Runner {get;}
    internal List<System.Diagnostics.ProcessStartInfo> Starts {get;}=new();

    internal FlowHostFixture(params Command[] commands)
    {
        var api=DispatchProxy.Create<IPublicAPI,FakeFlowApi>();
        Host=(FakeFlowApi)(object)api;
        Host.DirectoryPath=Folder.FullName;
        foreach (var command in commands) Host.Settings.Commands.Add(command);
        var metadata=new PluginMetadata();
        typeof(PluginMetadata).GetProperty(nameof(PluginMetadata.PluginSettingsDirectoryPath))!.SetValue(metadata,Folder.FullName);
        Context=new PluginInitContext(metadata,api);
        Runner=new Runner
        {
            StartProcess=start=>{Starts.Add(start);return null;},
            CaptureTarget=_=>null,
            CaptureVisibleFlowTarget=()=>null,
            HelperExists=_=>false,
            ExplorerDirectory=()=>System.Threading.Tasks.Task.FromResult<string?>(null)
        };
        Runner.Init(Context);
    }

    internal Flow.Launcher.Plugin.Runner.Reborn.ViewModel.RunnerSettings CreateCommandsPanel()
    {
        var root=Assert.IsType<System.Windows.Controls.UserControl>(Runner.CreateSettingPanel());
        var grid=Assert.IsType<System.Windows.Controls.Grid>(root.Content);
        var commands=Assert.Single(grid.Children.OfType<Flow.Launcher.Plugin.Runner.Reborn.ViewModel.RunnerSettings>());
        Assert.Equal(System.Windows.Visibility.Visible,commands.Visibility);
        grid.Children.Remove(commands);
        return commands;
    }

    internal static Query QueryFor(string search,string keyword="r")
    {
        var query=new Query{ActionKeyword=keyword,SearchTerms=search.Split(' ',StringSplitOptions.RemoveEmptyEntries)};
        // These are host-owned setters in Flow's SDK. Exercise the real
        // Query/Result types rather than a parallel query implementation.
        typeof(Query).GetProperty(nameof(Query.Search))!.SetValue(query,search);
        return query;
    }

    internal string FileTarget(string name)
    {
        string path=Path.Combine(Folder.FullName,name);
        File.WriteAllText(path,"fixture only; never execute");
        return path;
    }

    internal void Publish(params Command[] commands)
    {
        Flow.Launcher.Plugin.Runner.Reborn.Runner.Settings.Commands=new System.Collections.ObjectModel.ObservableCollection<Command>(commands);
        Flow.Launcher.Plugin.Runner.Reborn.Runner.PublishCommands(commands);
    }

    public void Dispose()
    {
        Flow.Launcher.Plugin.Runner.Reborn.Runner.Settings=_previousSettings!;
        Flow.Launcher.Plugin.Runner.Reborn.Runner.Context=_previousContext!;
        Flow.Launcher.Plugin.Runner.Reborn.Runner.PublishCommands(_previousSettings?.Commands?.Where(c=>c!=null) ?? Enumerable.Empty<Command>());
        CommandIconService.ConfigureStorage(_previousContext?.CurrentPluginMetadata?.PluginSettingsDirectoryPath);
        Folder.Delete(true);
        Host.VerifyCallbacks();
    }

    internal static void Sta(Action action) => StaFixture.Run(action);
}
