using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Xunit;

namespace RunnerReborn.Tests;

public class SettingsUiIntegrationTests
{
    private static Command Cmd(string alias="t")=>new(){Shortcut=alias,Path="https://example.com",IconMode=CommandIconMode.Default};

    [Fact] public void SaveCommandUpdatesConfirmedQueriesAndClearsDirtyState()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            Assert.False(vm.SaveCommand.CanExecute(null));
            vm.SaveCommand.Execute(null);
            Assert.Equal(0,f.Host.SaveCalls);
            var entry=Assert.Single(vm.Commands!);
            entry.Description="Changed";
            Assert.True(vm.SaveCommand.CanExecute(null));
            Assert.Equal("t",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t"))).Title);
            vm.SaveCommand.Execute(null);
            Assert.Equal(1,f.Host.SaveCalls);
            Assert.Equal(1,f.Host.RequeryCalls);
            Assert.False(vm.HasUnsavedChanges);
            Assert.False(entry.IsDirty);
            Assert.Equal("Changed",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t"))).Title);
            Assert.True(File.Exists(Path.Combine(f.Folder.FullName,"Settings.json")));
            Assert.Contains(f.Host.Messages,m=>m.Title=="Your changes have been saved!");
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedHostSavePreservesActiveConfigurationAndDraft(bool throws)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var prior=f.Host.Settings.Commands;
            var entry=Assert.Single(vm.Commands!);
            entry.Description="Unsaved";
            f.Host.SkipSave=!throws;
            f.Host.FailSave=throws;
            vm.SaveChanges();
            Assert.Same(prior,f.Host.Settings.Commands);
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(entry.IsDirty);
            Assert.Equal("t",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t"))).Title);
            Assert.Contains(f.Host.Messages,m=>m.Title=="Could not save settings");
            Assert.Equal(0,f.Host.RequeryCalls);
        });
    }

    [Theory]
    [InlineData("", "", "Invalid command")]
    [InlineData("bad alias", "", "Invalid command")]
    [InlineData("t", "{0", "Invalid arguments for t")]
    public void InvalidDraftSelectsOffendingEntryWithoutWriting(string alias,string template,string title)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var c=Assert.Single(vm.Commands!);
            c.Shortcut=alias;
            c.ArgumentsFormat=template;
            vm.SearchText="not visible";
            vm.SaveChanges();
            Assert.Equal(0,f.Host.SaveCalls);
            Assert.Equal("",vm.SearchText);
            Assert.Same(c,vm.SelectedCommand);
            Assert.Equal(title,Assert.Single(f.Host.Messages).Title);
        });
    }

    [Fact] public void InvalidUnicodeSaveIsRejectedBeforeHostWrite()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            Assert.Single(vm.Commands!).Description="bad"+(char)0xD800;
            vm.SaveChanges();
            Assert.Equal(0,f.Host.SaveCalls);
            Assert.True(vm.HasUnsavedChanges);
            Assert.Contains(f.Host.Messages,m=>m.Title=="Could not save settings" && m.Detail.Contains("Description"));
        });
    }

    [Fact] public void RequeryFailureDoesNotUndoSuccessfulSave()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            Assert.Single(vm.Commands!).Description="Saved";
            f.Host.FailRequery=true;
            vm.SaveChanges();
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal("Saved",Assert.Single(f.Host.Settings.Commands).Description);
            Assert.Contains(f.Host.Warnings,w=>w.Contains("could not refresh search"));
        });
    }

    [Fact] public void AddDeleteReorderDiscardAndDetachedSubscriptions()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            Assert.False(vm.CommandIsSelected);
            var original=vm.Commands![0];
            vm.MoveCommand(-1,0);vm.MoveCommand(0,5);vm.MoveCommand(0,0);
            Assert.False(vm.HasUnsavedChanges);
            vm.MoveCommand(0,1);
            Assert.Equal("b",vm.Commands[0].Shortcut);
            Assert.True(vm.HasUnsavedChanges);
            vm.MoveCommand(1,0);
            Assert.False(vm.HasUnsavedChanges);
            vm.SearchText="a";
            vm.Add();
            var added=vm.SelectedCommand!;
            Assert.True(vm.CommandIsSelected);
            Assert.Equal("",vm.SearchText);
            Assert.Equal(3,vm.Commands.Count);
            vm.Delete(added);
            Assert.False(vm.CommandIsSelected);
            Assert.False(vm.HasUnsavedChanges);
            added.Description="detached";
            Assert.False(vm.HasUnsavedChanges);
            vm.DiscardChanges();
            original.Description="old collection";
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal("a",vm.Commands[0].Shortcut);
        });
    }

    [Fact] public void ImportCountsDuplicatesInvalidAndUnavailableIcons()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            var path=Path.Combine(f.Folder.FullName,"import.json");
            File.WriteAllText(path,"""[{"Shortcut":"t","Path":"https://example.com","IconMode":2},{"Shortcut":"bad alias","Path":"x.exe"},{"Shortcut":"new","Path":"https://example.com","IconMode":1,"CustomIconPath":"missing.png"}]""");
            Assert.Equal(new RunnerSettingsViewModel.ImportSummary(0,0,0,0),vm.ImportCommands(path));
            vm.LoadCommands();
            var result=vm.ImportCommands(path);
            Assert.Equal(new RunnerSettingsViewModel.ImportSummary(1,1,1,1),result);
            Assert.True(vm.HasUnsavedChanges);
            Assert.Equal(2,vm.Commands!.Count);
            Assert.Equal(new RunnerSettingsViewModel.ImportSummary(0,2,1,0),vm.ImportCommands(path));
        });
    }

    [Fact] public void SaveReportsUnresolvedPathsAndIconsWithoutDroppingThem()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var c=Assert.Single(vm.Commands!);
            c.Path=Path.Combine(f.Folder.FullName,"missing.exe");
            c.IconMode=CommandIconMode.Custom;
            c.CustomIconPath="missing.png";
            vm.SaveChanges();
            Assert.False(vm.HasUnsavedChanges);
            Assert.Contains(f.Host.Messages,m=>m.Detail.Contains("1 command paths") && m.Detail.Contains("1 unavailable icons"));
            Assert.Equal(c.Path,Assert.Single(f.Host.Settings.Commands).Path);
        });
    }

    [Fact] public void SettingsPanelLoadsXamlAndRetainsDraftAcrossRecreation()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            Assert.True(list.AllowDrop);
            Assert.Single(vm.Commands!);
            vm.Add();
            Assert.True(vm.HasUnsavedChanges);
            var second=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            Assert.Same(vm,second.DataContext);
            Assert.Equal(2,vm.Commands!.Count);
            Assert.Contains(second.InputBindings.Cast<InputBinding>(),b=>b is KeyBinding k && k.Key==Key.S && k.Modifiers==ModifierKeys.Control);
            vm.DiscardChanges(); // avoid any unsaved modal warning
        });
    }

    [Fact] public void UnloadedViewModelDoesNotSaveOrMoveCommands()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            Assert.Null(vm.Commands);
            Assert.Null(vm.FilteredCommands);
            vm.SaveChanges();vm.MoveCommand(0,1);vm.Add();
            Assert.Null(vm.Commands);
            vm.Delete(new CommandViewModel(Cmd("foreign")));
            var unavailable=vm.ImportCommands(Path.Combine(f.Folder.FullName,"must-not-exist.json"));
            Assert.Equal(new RunnerSettingsViewModel.ImportSummary(0,0,0,0),unavailable);
            Assert.Equal(0,f.Host.SaveCalls);
            Assert.False(vm.HasUnsavedChanges);
            vm.DisplayProvider=()=>Array.Empty<Flow.Launcher.Plugin.Runner.Reborn.Services.DisplayChoice>();
            vm.RefreshDisplays();
            Assert.Single(vm.Displays);
        });
    }

    [Theory]
    [InlineData("first","a")]
    [InlineData("B","b")]
    [InlineData("EXAMPLE.ORG","c")]
    [InlineData("absent",null)]
    public void FilterMatchesDescriptionShortcutAndPathCaseInsensitively(string search,string? expected)
    {
        FlowHostFixture.Sta(()=>
        {
            var a=Cmd("a");a.Description="First";
            var b=Cmd("b");b.Description="Second";
            var c=Cmd("c");c.Path="https://example.org";
            using var f=new FlowHostFixture(a,b,c);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            vm.SearchText=search;
            var filtered=vm.FilteredCommands!.Cast<CommandViewModel>().ToArray();
            if(expected==null)Assert.Empty(filtered);
            else Assert.Equal(expected,Assert.Single(filtered).Shortcut);
            Assert.False(vm.HasUnsavedChanges);
            vm.SearchText=null!;
            Assert.Equal(3,vm.FilteredCommands.Cast<CommandViewModel>().Count());
            Assert.Equal("",vm.SearchText);
        });
    }

    [Fact] public void UnselectedEditRefreshesFilterWhileSelectedEditIsPinnedUntilNextSearch()
    {
        FlowHostFixture.Sta(()=>
        {
            var a=Cmd("a");a.Description="first match";
            var b=Cmd("b");b.Description="second match";
            using var f=new FlowHostFixture(a,b);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            vm.SearchText="match";
            var selected=vm.Commands![0];var other=vm.Commands[1];
            vm.SelectedCommand=selected;
            other.Description="unrelated";
            Assert.Same(selected,Assert.Single(vm.FilteredCommands!.Cast<CommandViewModel>()));
            selected.Description="changed";
            Assert.Same(selected,Assert.Single(vm.FilteredCommands.Cast<CommandViewModel>()));
            vm.SearchText="MATCH";
            Assert.Empty(vm.FilteredCommands.Cast<CommandViewModel>());
            vm.SearchText="changed";
            Assert.Same(selected,Assert.Single(vm.FilteredCommands.Cast<CommandViewModel>()));
            Assert.True(vm.HasUnsavedChanges);
        });
    }

    [Fact] public void DeletingPinnedCommandCannotLeaveGhostInFilteredView()
    {
        FlowHostFixture.Sta(()=>
        {
            var a=Cmd("a");a.Description="match";
            using var f=new FlowHostFixture(a,Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            vm.SearchText="match";
            var selected=vm.Commands![0];
            vm.SelectedCommand=selected;
            selected.Description="renamed";
            Assert.Same(selected,Assert.Single(vm.FilteredCommands!.Cast<CommandViewModel>()));
            vm.Delete(selected);
            Assert.Empty(vm.FilteredCommands.Cast<CommandViewModel>());
            Assert.Null(vm.SelectedCommand);
            vm.SearchText="";
            Assert.Equal("b",Assert.Single(vm.FilteredCommands.Cast<CommandViewModel>()).Shortcut);
        });
    }

    [Fact] public void ReplacingCollectionByResetDetachesRemovedCommandsAndTracksNewOnes()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var old=vm.Commands![0];
            vm.Commands.Clear();
            Assert.True(vm.HasUnsavedChanges);
            vm.Commands.Add(new CommandViewModel(Cmd("a")));
            vm.Commands.Add(new CommandViewModel(Cmd("b")));
            Assert.False(vm.HasUnsavedChanges);
            old.Description="detached";
            Assert.False(vm.HasUnsavedChanges);
            vm.Commands[0].Description="changed";
            Assert.True(vm.HasUnsavedChanges);
        });
    }

    [Fact] public void DisplayChoicesDoNotNotifyForIdenticalRefreshButTrackSavedIdsAfterDeletion()
    {
        FlowHostFixture.Sta(()=>
        {
            var command=Cmd();command.MonitorDevice="offline";
            using var f=new FlowHostFixture(command);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.DisplayProvider=()=>new[]{new Flow.Launcher.Plugin.Runner.Reborn.Services.DisplayChoice("connected","Connected")};
            vm.LoadCommands();
            int changes=0;
            vm.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(vm.Displays))changes++;};
            var prior=vm.Displays;
            vm.RefreshDisplays();
            Assert.Same(prior,vm.Displays);
            Assert.Equal(0,changes);
            Assert.Contains(vm.Displays,d=>d.Id=="offline");
            vm.Delete(Assert.Single(vm.Commands!));
            Assert.DoesNotContain(vm.Displays,d=>d.Id=="offline");
            Assert.Equal(1,changes);
        });
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("corrupt")]
    [InlineData("old")]
    [InlineData("extra")]
    [InlineData("success")]
    public void UnconfirmedSettingsAreNeverPublishedDuringHostSave(string outcome)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var prior=f.Host.Settings.Commands;
            var oldPayload=System.Text.Json.JsonSerializer.Serialize(f.Host.Settings);
            var entry=Assert.Single(vm.Commands!);
            entry.Description="replacement";
            int observations=0;
            string[]? observedDraft=null,observedResults=null;
            f.Host.BeforeSave=()=>
            {
                observations++;
                observedDraft=f.Host.Settings.Commands.Select(c=>c.Description).ToArray();
                observedResults=f.Runner.Query(FlowHostFixture.QueryFor("t")).Select(result=>result.Title).ToArray();
            };
            f.Host.SkipSave=outcome=="missing";
            f.Host.TransformSavedPayload=payload=>outcome switch
            {
                "corrupt"=>"{",
                "old"=>oldPayload,
                "extra"=>payload.Replace("\"Commands\":[","\"Commands\":[null,"),
                _=>payload
            };
            vm.SaveChanges();
            Assert.Equal(1,observations);
            Assert.Equal(new[]{"replacement"},observedDraft);
            Assert.Equal(new[]{"t"},observedResults);
            Assert.Equal(1,f.Host.SaveCalls);
            bool succeeded=outcome=="success";
            Assert.Equal(succeeded?"replacement":"t",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t"))).Title);
            Assert.Equal(!succeeded,vm.HasUnsavedChanges);
            Assert.Equal(!succeeded,entry.IsDirty);
            if(!succeeded)Assert.Same(prior,f.Host.Settings.Commands);
            Assert.Equal(succeeded?1:0,f.Host.RequeryCalls);
            Assert.Contains(f.Host.Messages,m=>m.Title==(succeeded?"Your changes have been saved!":"Could not save settings"));
        });
    }

    [Fact] public void FailedSaveCanBeRetriedWithoutDiscardingDraftOrPublishingOldCommands()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var entry=Assert.Single(vm.Commands!);
            entry.Shortcut="new";
            f.Host.TransformSavedPayload=_=>"{}";
            vm.SaveChanges();
            Assert.True(vm.HasUnsavedChanges);
            Assert.Empty(f.Runner.Query(FlowHostFixture.QueryFor("new")));
            Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t")));
            f.Host.TransformSavedPayload=null;
            vm.SaveChanges();
            Assert.False(vm.HasUnsavedChanges);
            Assert.False(entry.IsDirty);
            Assert.Empty(f.Runner.Query(FlowHostFixture.QueryFor("t")));
            Assert.Equal("new",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("new"))).Title);
            Assert.Equal(2,f.Host.SaveCalls);
            Assert.Equal(1,f.Host.RequeryCalls);
        });
    }

    [Fact] public void EmptyCollectionCanBePersistedAndRemovesAllActiveResults()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            foreach(var command in vm.Commands!.ToArray())vm.Delete(command);
            Assert.True(vm.HasUnsavedChanges);
            vm.SaveCommand.Execute(null);
            Assert.Empty(f.Host.Settings.Commands);
            Assert.Empty(f.Runner.Query(FlowHostFixture.QueryFor("")));
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal(1,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData("offline","connected")]
    [InlineData("offline","")]
    [InlineData("CONNECTED","connected")]
    [InlineData("CONNECTED","")]
    [InlineData("connected","offline")]
    [InlineData("","offline")]
    public void MonitorSelectionEditsRefreshSavedChoicesWithoutLosingCurrentValue(string prior,string next)
    {
        FlowHostFixture.Sta(()=>
        {
            var command=Cmd();command.MonitorDevice=prior;command.WindowPlacement=PlacementMode.SpecificMonitor;
            using var f=new FlowHostFixture(command);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.DisplayProvider=()=>new[]{new Flow.Launcher.Plugin.Runner.Reborn.Services.DisplayChoice("connected","Connected")};
            vm.LoadCommands();
            var model=Assert.Single(vm.Commands!);
            vm.SelectedCommand=model;
            int changes=0;
            vm.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(vm.Displays))changes++;};
            model.MonitorDevice=next;
            Assert.Equal(next,model.MonitorDevice);
            Assert.True(vm.HasUnsavedChanges);
            Assert.Contains(vm.Displays,d=>d.Id==next);
            Assert.Contains(vm.Displays,d=>d.Id=="connected");
            Assert.Contains(vm.Displays,d=>d.Id=="");
            if(prior!=""&&prior!="connected")Assert.DoesNotContain(vm.Displays,d=>d.Id==prior);
            Assert.Equal(1,changes);
            model.MonitorDevice=next;
            Assert.Equal(1,changes);
            vm.DiscardChanges();
            Assert.Equal(prior,Assert.Single(vm.Commands!).MonitorDevice);
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    [Fact]
    public void SharedDisconnectedMonitorChoiceSurvivesUntilLastReferencingDraftChanges()
    {
        FlowHostFixture.Sta(()=>
        {
            var a=Cmd("a");a.MonitorDevice="offline";
            var b=Cmd("b");b.MonitorDevice="offline";
            using var f=new FlowHostFixture(a,b);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.DisplayProvider=()=>new[]{new Flow.Launcher.Plugin.Runner.Reborn.Services.DisplayChoice("connected","Connected")};
            vm.LoadCommands();
            int changes=0;
            vm.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(vm.Displays))changes++;};
            var prior=vm.Displays;
            vm.Commands![0].MonitorDevice="connected";
            Assert.Same(prior,vm.Displays);
            Assert.Equal(0,changes);
            vm.Commands[1].MonitorDevice="connected";
            Assert.DoesNotContain(vm.Displays,d=>d.Id=="offline");
            Assert.Equal(1,changes);
            vm.Commands[1].MonitorDevice="offline";
            Assert.Contains(vm.Displays,d=>d.Id=="offline");
            Assert.Equal(2,changes);
        });
    }

    [Theory]
    [InlineData("edit",false)]
    [InlineData("edit",true)]
    [InlineData("revert",false)]
    [InlineData("revert",true)]
    [InlineData("delete",false)]
    [InlineData("delete",true)]
    [InlineData("add",false)]
    [InlineData("add",true)]
    [InlineData("reorder",false)]
    [InlineData("reorder",true)]
    [InlineData("replace",false)]
    [InlineData("replace",true)]
    [InlineData("discard",false)]
    [InlineData("discard",true)]
    public void ReentrantDraftChangesAreNotMistakenForConfirmedSettings(string mode,bool fail)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var first=vm.Commands![0];
            first.Description="Saved snapshot";
            f.Host.BeforeSave=()=>
            {
                switch(mode)
                {
                    case "edit":first.Description="Later edit";break;
                    case "revert":first.Description="";break;
                    case "delete":vm.Delete(first);break;
                    case "add":
                        vm.Add();
                        vm.SelectedCommand!.Shortcut="c";
                        vm.SelectedCommand.Path="https://example.com";
                        vm.SelectedCommand.IconMode=CommandIconMode.Default;
                        break;
                    case "reorder":vm.MoveCommand(0,1);break;
                    case "replace":
                        vm.Commands[0]=new CommandViewModel(Cmd("c"));
                        break;
                    case "discard":vm.DiscardChanges();break;
                    default:throw new ArgumentOutOfRangeException(nameof(mode));
                }
            };
            if(fail)f.Host.TransformSavedPayload=_=>"{}";
            vm.SaveChanges();
            Assert.Equal(1,f.Host.SaveCalls);
            Assert.Equal(fail?0:1,f.Host.RequeryCalls);
            Assert.Equal(fail?"":"Saved snapshot",f.Host.Settings.Commands[0].Description);
            Assert.Equal(fail?"a":"Saved snapshot",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("a"))).Title);
            Assert.Equal(fail?"Could not save settings":"Your changes have been saved!",Assert.Single(f.Host.Messages).Title);
            bool matchesConfirmed=mode=="discard" || fail && mode=="revert";
            Assert.Equal(!matchesConfirmed,vm.HasUnsavedChanges);
            if(mode=="edit")
            {
                Assert.Equal("Later edit",first.Description);
                Assert.True(first.IsDirty);
            }
            if(mode=="revert")Assert.Equal(!fail,first.IsDirty);
            if(!matchesConfirmed)
            {
                f.Host.BeforeSave=null;
                f.Host.TransformSavedPayload=null;
                vm.SaveChanges();
                Assert.False(vm.HasUnsavedChanges);
                Assert.Equal(vm.Commands.Select(c=>c.Shortcut),f.Host.Settings.Commands.Select(c=>c.Shortcut));
                Assert.Equal(vm.Commands.Select(c=>c.Description),f.Host.Settings.Commands.Select(c=>c.Description));
                Assert.All(vm.Commands,c=>Assert.False(c.IsDirty));
            }
        });
    }

    [Theory]
    [InlineData("direct",false,false)]
    [InlineData("direct",false,true)]
    [InlineData("direct",true,false)]
    [InlineData("direct",true,true)]
    [InlineData("command",false,false)]
    [InlineData("command",false,true)]
    [InlineData("command",true,false)]
    [InlineData("command",true,true)]
    [InlineData("both",false,false)]
    [InlineData("both",false,true)]
    [InlineData("both",true,false)]
    [InlineData("both",true,true)]
    public void NestedSaveDuringHostWriteIsIgnoredAndGuardIsReleasedAfterEitherOutcome(string entry,bool fail,bool edit)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var model=Assert.Single(vm.Commands!);
            model.Description="First snapshot";
            int callbacks=0;
            var canExecuteDuringSave=new List<bool>();
            f.Host.BeforeSave=()=>
            {
                callbacks++;
                // Bound a broken implementation so this fixture reports
                // failure rather than recursing until stack overflow.
                if(callbacks!=1)return;
                if(edit)model.Description="Later draft";
                canExecuteDuringSave.Add(vm.SaveCommand.CanExecute(null));
                if(entry=="direct"||entry=="both")vm.SaveChanges();
                if(entry=="command"||entry=="both")vm.SaveCommand.Execute(null);
            };
            if(fail)f.Host.TransformSavedPayload=_=>"{}";
            vm.SaveChanges();
            Assert.False(Assert.Single(canExecuteDuringSave));
            Assert.Equal(1,callbacks);
            Assert.Equal(1,f.Host.SaveCalls);
            Assert.Equal(fail?0:1,f.Host.RequeryCalls);
            Assert.Equal(fail?"":"First snapshot",Assert.Single(f.Host.Settings.Commands).Description);
            Assert.Equal(fail||edit,vm.HasUnsavedChanges);
            Assert.Equal(fail||edit,vm.SaveCommand.CanExecute(null));
            f.Host.BeforeSave=null;
            f.Host.TransformSavedPayload=null;
            if(vm.HasUnsavedChanges)vm.SaveCommand.Execute(null);
            Assert.False(vm.HasUnsavedChanges);
            Assert.False(model.IsDirty);
            Assert.Equal(edit?"Later draft":"First snapshot",Assert.Single(f.Host.Settings.Commands).Description);
            Assert.Equal(fail||edit?2:1,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData("reload","success")]
    [InlineData("reload","corrupt")]
    [InlineData("reload","throw")]
    [InlineData("discard","success")]
    [InlineData("discard","corrupt")]
    [InlineData("discard","throw")]
    [InlineData("both","success")]
    [InlineData("both","corrupt")]
    [InlineData("both","throw")]
    public void ReloadOrDiscardDuringSaveUsesOnlyFinalConfirmedSettings(string action,string outcome)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var model=Assert.Single(vm.Commands!);
            model.Description="Pending";
            vm.SelectedCommand=model;
            bool retainedDuringWrite=false;
            f.Host.BeforeSave=()=>
            {
                if(action=="reload"||action=="both")vm.LoadCommands();
                if(action=="discard"||action=="both")vm.DiscardChanges();
                retainedDuringWrite=ReferenceEquals(model,vm.Commands![0]);
                if(outcome=="throw")throw new IOException("fixture storage failure");
            };
            if(outcome=="corrupt")f.Host.TransformSavedPayload=_=>"{}";
            vm.SaveChanges();
            Assert.True(retainedDuringWrite);
            var active=Assert.Single(vm.Commands!);
            Assert.NotSame(model,active);
            Assert.Equal(outcome=="success"?"Pending":"",active.Description);
            Assert.Equal(active.Description,Assert.Single(f.Host.Settings.Commands).Description);
            Assert.False(active.IsDirty);
            Assert.False(vm.HasUnsavedChanges);
            Assert.Null(vm.SelectedCommand);
            Assert.False(vm.SaveCommand.CanExecute(null));
            Assert.Equal(1,f.Host.SaveCalls);
            Assert.Equal(outcome=="success"?1:0,f.Host.RequeryCalls);
        });
    }

    [Theory]
    [InlineData("success",0)]
    [InlineData("success",1)]
    [InlineData("success",2)]
    [InlineData("success",3)]
    [InlineData("requery",0)]
    [InlineData("requery",1)]
    [InlineData("requery",2)]
    [InlineData("requery",3)]
    [InlineData("invalid",0)]
    [InlineData("invalid",1)]
    [InlineData("invalid",2)]
    [InlineData("invalid",3)]
    [InlineData("template",0)]
    [InlineData("template",1)]
    [InlineData("template",2)]
    [InlineData("template",3)]
    [InlineData("failed-save",0)]
    [InlineData("failed-save",1)]
    [InlineData("failed-save",2)]
    [InlineData("failed-save",3)]
    [InlineData("display-refresh",0)]
    [InlineData("display-refresh",1)]
    [InlineData("display-refresh",2)]
    [InlineData("display-refresh",3)]
    public void HostNotificationAndLoggingFailuresDoNotCorruptSettingsState(string mode,int flags)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.DisplayProvider=()=>new[]{new Flow.Launcher.Plugin.Runner.Reborn.Services.DisplayChoice("display","Display")};
            vm.LoadCommands();
            f.Host.FailMessages=(flags&1)!=0;
            f.Host.FailWarnings=(flags&2)!=0;
            var model=Assert.Single(vm.Commands!);
            if(mode=="display-refresh")
            {
                var old=vm.Displays;
                vm.DisplayProvider=()=>throw new IOException("fixture display failure");
                vm.RefreshDisplays();
                Assert.Same(old,vm.Displays);
                Assert.False(vm.HasUnsavedChanges);
                Assert.Single(f.Host.Warnings);
                Assert.Empty(f.Host.Messages);
                Assert.Equal(0,f.Host.SaveCalls);
                return;
            }
            model.Description="New";
            if(mode=="invalid")model.Shortcut="bad alias";
            if(mode=="template")model.ArgumentsFormat="{0";
            f.Host.FailRequery=mode=="requery";
            f.Host.FailSave=mode=="failed-save";
            vm.SaveChanges();
            bool success=mode=="success"||mode=="requery";
            Assert.Equal(success?"New":"",Assert.Single(f.Host.Settings.Commands).Description);
            Assert.Equal(success?"New":"t",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t"))).Title);
            Assert.Equal(!success,vm.HasUnsavedChanges);
            Assert.Equal(!success,model.IsDirty);
            Assert.Equal(!success,vm.SaveCommand.CanExecute(null));
            Assert.Equal(mode is "invalid" or "template"?0:1,f.Host.SaveCalls);
            Assert.Equal(success?1:0,f.Host.RequeryCalls);
            Assert.Equal(mode=="requery"?1:0,f.Host.Warnings.Count);
            Assert.Equal(mode switch
            {
                "invalid"=>"Invalid command",
                "template"=>"Invalid arguments for t",
                "failed-save"=>"Could not save settings",
                _=>"Your changes have been saved!"
            },Assert.Single(f.Host.Messages).Title);
        });
    }

    [Theory]
    [InlineData("remove",false)]
    [InlineData("remove",true)]
    [InlineData("delete",false)]
    [InlineData("delete",true)]
    [InlineData("replace",false)]
    [InlineData("replace",true)]
    [InlineData("clear",false)]
    [InlineData("clear",true)]
    [InlineData("reload",false)]
    [InlineData("reload",true)]
    [InlineData("discard",false)]
    [InlineData("discard",true)]
    public void RemovedOrReplacedDraftCannotBeRestoredByDelayedSelection(string mode,bool selectSurvivor)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var old=vm.Commands![0];
            vm.SelectedCommand=old;
            var changes=new List<string?>();
            vm.PropertyChanged+=(_,e)=>changes.Add(e.PropertyName);
            switch(mode)
            {
                case "remove":vm.Commands.Remove(old);break;
                case "delete":vm.Delete(old);break;
                case "replace":vm.Commands[0]=new CommandViewModel(Cmd("a"));break;
                case "clear":vm.Commands.Clear();break;
                case "reload":vm.LoadCommands();break;
                case "discard":vm.DiscardChanges();break;
            }
            Assert.Null(vm.SelectedCommand);
            Assert.False(vm.CommandIsSelected);
            Assert.Contains(nameof(vm.SelectedCommand),changes);
            Assert.Contains(nameof(vm.CommandIsSelected),changes);
            var survivor=selectSurvivor?vm.Commands.FirstOrDefault():null;
            vm.SelectedCommand=survivor;
            changes.Clear();
            vm.SelectedCommand=old;
            vm.SelectedCommand=new CommandViewModel(Cmd("foreign"));
            Assert.Same(survivor,vm.SelectedCommand);
            Assert.Equal(survivor!=null,vm.CommandIsSelected);
            Assert.Empty(changes);
            bool dirty=vm.HasUnsavedChanges;
            old.Description="Detached edit";
            Assert.Equal(dirty,vm.HasUnsavedChanges);
            Assert.Empty(changes);
        });
    }

    [Theory]
    [InlineData("unrelated")]
    [InlineData("foreign")]
    [InlineData("already-removed")]
    public void DeletingOtherOrAbsentDraftDoesNotCloseCurrentEditor(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var active=vm.Commands![0];var other=vm.Commands[1];
            vm.SelectedCommand=active;
            if(mode=="already-removed")vm.Commands.Remove(other);
            vm.Delete(mode=="foreign"?new CommandViewModel(Cmd("foreign")):other);
            Assert.Same(active,vm.SelectedCommand);
            Assert.True(vm.CommandIsSelected);
            Assert.Equal(mode!="foreign",vm.HasUnsavedChanges);
        });
    }

    [Theory]
    [InlineData("revert",false)]
    [InlineData("revert",true)]
    [InlineData("pending",false)]
    [InlineData("pending",true)]
    [InlineData("edit",false)]
    [InlineData("edit",true)]
    public void DirtyStateDuringHostWriteUsesConfirmedNotPendingBaseline(string mode,bool fail)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var draft=vm.Commands![0];
            draft.Description="Pending";
            bool? observedDirty=null;
            bool? observedCommandDirty=null;
            string? observedTitle=null;
            f.Host.BeforeSave=()=>
            {
                // Force collection-level recomputation while the host sees the pending payload.
                vm.MoveCommand(0,1);vm.MoveCommand(1,0);
                if(mode=="revert")draft.Description="";
                else if(mode=="edit")draft.Description="Later";
                observedDirty=vm.HasUnsavedChanges;
                observedCommandDirty=draft.IsDirty;
                observedTitle=Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("a"))).Title;
            };
            if(fail)f.Host.TransformSavedPayload=_=>"{}";
            vm.SaveChanges();
            Assert.Equal(mode!="revert",observedDirty);
            Assert.Equal(mode!="revert",observedCommandDirty);
            Assert.Equal("a",observedTitle);
            Assert.Equal(fail?"":"Pending",f.Host.Settings.Commands[0].Description);
            bool dirty=fail?mode!="revert":mode!="pending";
            Assert.Equal(dirty,vm.HasUnsavedChanges);
            Assert.Equal(dirty,draft.IsDirty);
        });
    }

    [Theory]
    [InlineData("throw")]
    [InlineData("null-list")]
    [InlineData("null-item")]
    [InlineData("empty-id")]
    [InlineData("blank-id")]
    [InlineData("nul-id")]
    [InlineData("empty-label")]
    [InlineData("nul-label")]
    public void FailedDisplayRefreshRetainsPreviousChoicesAndSavedSelection(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            var command=Cmd();command.MonitorDevice="stable";command.WindowPlacement=PlacementMode.SpecificMonitor;
            using var f=new FlowHostFixture(command);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.DisplayProvider=()=>new[]{new DisplayChoice("stable","Original display")};
            vm.LoadCommands();
            var model=Assert.Single(vm.Commands!);vm.SelectedCommand=model;
            var original=vm.Displays;
            int events=0;
            vm.PropertyChanged+=(_,args)=>{if(args.PropertyName==nameof(vm.Displays))events++;};
            vm.DisplayProvider=()=>mode switch
            {
                "throw"=>throw new IOException("fixture"),
                "null-list"=>null!,
                "null-item"=>new DisplayChoice[]{null!},
                "empty-id"=>new[]{new DisplayChoice("","Fixture")},
                "blank-id"=>new[]{new DisplayChoice(" ","Fixture")},
                "nul-id"=>new[]{new DisplayChoice("bad\0id","Fixture")},
                "empty-label"=>new[]{new DisplayChoice("new","")},
                _=>new[]{new DisplayChoice("new","bad\0label")}
            };
            vm.RefreshDisplays();
            Assert.Same(original,vm.Displays);
            Assert.Equal(0,events);
            Assert.Same(model,vm.SelectedCommand);
            Assert.Equal("stable",model.MonitorDevice);
            Assert.False(vm.HasUnsavedChanges);
            Assert.Contains(f.Host.Warnings,w=>w.Contains("Could not enumerate displays"));
            vm.DisplayProvider=()=>new[]{new DisplayChoice("stable","Recovered display")};
            vm.RefreshDisplays();
            Assert.Equal(1,events);
            Assert.Contains(vm.Displays,d=>d.Id=="stable"&&d.Label=="Recovered display");
        });
    }

    [Theory]
    [InlineData("stable")]
    [InlineData("STABLE")]
    [InlineData("Stable")]
    public void DuplicateNativeMonitorIdentitiesPreserveExactSavedChoiceWithoutDuplicateValues(string saved)
    {
        var choices=RunnerSettingsViewModel.MergeDisplayChoices(
            new[]{new DisplayChoice("stable","First"),new DisplayChoice("STABLE","Duplicate"),
                  new DisplayChoice("stable","Duplicate two"),new DisplayChoice("second","Other")},
            new[]{saved,saved,""," ","bad\0id"});
        Assert.Single(choices,d=>d.Id=="stable");
        Assert.Single(choices,d=>d.Id=="second");
        Assert.Single(choices,d=>d.Id==saved);
        Assert.Equal(saved=="stable"?3:4,choices.Count);
        Assert.Equal(saved=="stable"?"First":"First (saved ID)",Assert.Single(choices,d=>d.Id==saved).Label);
    }

    [Fact]
    public void ChangingProviderOwnedArrayAfterRefreshCannotSilentlyMutateDisplayChoices()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            var observed=new[]{new DisplayChoice("stable","First")};
            vm.DisplayProvider=()=>observed;
            vm.LoadCommands();
            var original=vm.Displays;
            observed[0]=new DisplayChoice("mutated","Changed externally");
            Assert.Single(vm.Displays,d=>d.Id=="stable");
            Assert.DoesNotContain(vm.Displays,d=>d.Id=="mutated");
            vm.Commands![0].MonitorDevice="offline"; // rebuild from captured native observations
            Assert.NotSame(original,vm.Displays);
            Assert.Single(vm.Displays,d=>d.Id=="stable");
            Assert.DoesNotContain(vm.Displays,d=>d.Id=="mutated");
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("relative")]
    [InlineData(@"C:relative")]
    [InlineData(@"\relative")]
    [InlineData("C:\\bad\0profile")]
    [InlineData("https://example.com")]
    public void InvalidHostProfileCannotStartSaveOrConfirmRelativeFile(string? directory)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var model=Assert.Single(vm.Commands!);
            model.Description="Pending";
            var metadata=f.Context.CurrentPluginMetadata;
            var property=metadata.GetType().GetProperty(nameof(metadata.PluginSettingsDirectoryPath))!;
            var original=metadata.PluginSettingsDirectoryPath;
            try
            {
                property.SetValue(metadata,directory);
                vm.SaveChanges();
                Assert.Equal(0,f.Host.SaveCalls);
                Assert.Equal(0,f.Host.RequeryCalls);
                Assert.Equal("Could not save settings",Assert.Single(f.Host.Messages).Title);
                Assert.Equal("",Assert.Single(f.Host.Settings.Commands).Description);
                Assert.True(vm.HasUnsavedChanges);
                Assert.True(model.IsDirty);
                Assert.False(File.Exists(Path.Combine(f.Folder.FullName,"Settings.json")));
                property.SetValue(metadata,original);
                vm.SaveChanges();
                Assert.Equal(1,f.Host.SaveCalls);
                Assert.Equal("Pending",Assert.Single(f.Host.Settings.Commands).Description);
                Assert.False(vm.HasUnsavedChanges);
            }
            finally {property.SetValue(metadata,original);}
        });
    }

    [Theory]
    [InlineData("path")]
    [InlineData("field")]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("reorder")]
    [InlineData("replace")]
    public void HostMutationDuringSaveCannotConfirmDifferentPayloadOrDestination(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var model=vm.Commands![0];
            model.Description="Pending";
            var metadata=f.Context.CurrentPluginMetadata;
            var property=metadata.GetType().GetProperty(nameof(metadata.PluginSettingsDirectoryPath))!;
            var original=metadata.PluginSettingsDirectoryPath;
            f.Host.BeforeSave=()=>
            {
                var pending=f.Host.Settings.Commands;
                switch(mode)
                {
                    case "path":property.SetValue(metadata,Path.Combine(f.Folder.FullName,"other"));break;
                    case "field":pending[0].Description="Host changed";break;
                    case "add":pending.Add(Cmd("c"));break;
                    case "remove":pending.RemoveAt(0);break;
                    case "reorder":pending.Move(0,1);break;
                    case "replace":f.Host.Settings.Commands=new System.Collections.ObjectModel.ObservableCollection<Command>(pending);break;
                }
            };
            try
            {
                vm.SaveChanges();
                Assert.Equal(1,f.Host.SaveCalls);
                Assert.Equal(0,f.Host.RequeryCalls);
                Assert.Equal("Could not save settings",Assert.Single(f.Host.Messages).Title);
                Assert.Equal(new[]{"a","b"},f.Host.Settings.Commands.Select(c=>c.Shortcut));
                Assert.Equal("",f.Host.Settings.Commands[0].Description);
                Assert.Equal("a",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("a"))).Title);
                Assert.Equal("Pending",model.Description);
                Assert.True(vm.HasUnsavedChanges);
                Assert.True(model.IsDirty);
                property.SetValue(metadata,original);
                f.Host.BeforeSave=null;
                vm.SaveChanges();
                Assert.Equal(2,f.Host.SaveCalls);
                Assert.Equal(1,f.Host.RequeryCalls);
                Assert.Equal("Pending",f.Host.Settings.Commands[0].Description);
                Assert.False(vm.HasUnsavedChanges);
            }
            finally {property.SetValue(metadata,original);}
        });
    }

    [Theory]
    [InlineData("placement",-1)]
    [InlineData("placement",5)]
    [InlineData("placement",int.MaxValue)]
    [InlineData("icon",-1)]
    [InlineData("icon",3)]
    [InlineData("icon",int.MaxValue)]
    public void UnsupportedDraftModeIsSelectedWithoutWritingAndCanBeCorrected(string field,int invalid)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var model=vm.Commands![1];
            vm.SelectedCommand=vm.Commands[0];
            vm.SearchText="a";
            if(field=="placement")model.WindowPlacement=(PlacementMode)invalid;
            else model.IconMode=(CommandIconMode)invalid;
            vm.SaveChanges();
            Assert.Equal(0,f.Host.SaveCalls);
            Assert.Equal(0,f.Host.RequeryCalls);
            Assert.Equal("Invalid command",Assert.Single(f.Host.Messages).Title);
            Assert.Same(model,vm.SelectedCommand);
            Assert.Equal("",vm.SearchText);
            Assert.True(vm.HasUnsavedChanges);
            Assert.Equal(PlacementMode.SystemDefault,f.Host.Settings.Commands[1].WindowPlacement);
            Assert.Equal(CommandIconMode.Default,f.Host.Settings.Commands[1].IconMode);
            if(field=="placement")model.WindowPlacement=PlacementMode.SpecificMonitor;
            else model.IconMode=CommandIconMode.Automatic;
            vm.SaveChanges();
            Assert.Equal(1,f.Host.SaveCalls);
            Assert.Equal(1,f.Host.RequeryCalls);
            Assert.False(vm.HasUnsavedChanges);
            Assert.False(model.IsDirty);
            Assert.Equal(model.WindowPlacement,f.Host.Settings.Commands[1].WindowPlacement);
            Assert.Equal(model.IconMode,f.Host.Settings.Commands[1].IconMode);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReloadReplacesPinnedDraftWithoutLeakingOldFilterOrSubscription(bool discard)
    {
        FlowHostFixture.Sta(()=>
        {
            var command=Cmd();command.Description="original match";
            using var f=new FlowHostFixture(command);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            vm.SearchText="match";
            var old=Assert.Single(vm.Commands!);
            vm.SelectedCommand=old;
            old.Description="no longer visible";
            Assert.Same(old,Assert.Single(vm.FilteredCommands!.Cast<CommandViewModel>()));
            if(discard)vm.DiscardChanges();else vm.LoadCommands();
            var fresh=Assert.Single(vm.Commands!);
            Assert.NotSame(old,fresh);
            Assert.Equal("original match",fresh.Description);
            Assert.Same(fresh,Assert.Single(vm.FilteredCommands!.Cast<CommandViewModel>()));
            Assert.Null(vm.SelectedCommand);
            Assert.False(vm.HasUnsavedChanges);
            old.Description="detached mutation";
            Assert.False(vm.HasUnsavedChanges);
            Assert.Same(fresh,Assert.Single(vm.FilteredCommands.Cast<CommandViewModel>()));
        });
    }

    [Fact]
    public void UnloadedEditorRejectsDetachedSelectionAndAllowsSearchBeforeLoading()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.SelectedCommand=new CommandViewModel(Cmd("foreign"));
            Assert.Null(vm.SelectedCommand);
            vm.SearchText="absent";
            Assert.Null(vm.FilteredCommands);
            vm.LoadCommands();
            Assert.Empty(vm.FilteredCommands!.Cast<CommandViewModel>());
            vm.SearchText=null!;
            Assert.Equal("",vm.SearchText);
            Assert.Single(vm.FilteredCommands.Cast<CommandViewModel>());
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData("null")]
    [InlineData("object")]
    [InlineData("placeholder")]
    public void ActualFilterRejectsNonCommandBindingItems(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var view=vm.FilteredCommands!;
            object? item=mode switch
            {
                "null"=>null,
                "placeholder"=>System.Windows.Data.CollectionView.NewItemPlaceholder,
                _=>new object()
            };
            Assert.NotNull(view.Filter);
            Assert.False(view.Filter!(item!));
            Assert.True(view.Filter(Assert.Single(vm.Commands!)));
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    [Fact]
    public void EquivalentNullAndEmptySearchDoNotNotifyOrRebuildTheFilter()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            int searchNotifications=0,refreshes=0;
            vm.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(vm.SearchText))searchNotifications++;};
            ((System.Collections.Specialized.INotifyCollectionChanged)vm.FilteredCommands!).CollectionChanged+=(_,_)=>refreshes++;
            vm.SearchText=null!;
            vm.SearchText="";
            Assert.Equal(0,searchNotifications);
            Assert.Equal(0,refreshes);
            vm.SearchText="missing";
            Assert.Empty(vm.FilteredCommands!.Cast<CommandViewModel>());
            vm.SearchText=null!;
            Assert.Single(vm.FilteredCommands.Cast<CommandViewModel>());
            Assert.Equal(2,searchNotifications);
            Assert.Equal(2,refreshes);
        });
    }

    [Theory]
    [InlineData("visible")]
    [InlineData("hidden")]
    [InlineData("pinned")]
    [InlineData("none")]
    public void ImportRetainsOnlyASelectedDraftThatBelongsToTheNewFilteredView(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            var a=Cmd("a");a.Description="original match";
            using var f=new FlowHostFixture(a);
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.LoadCommands();
            var selected=Assert.Single(vm.Commands!);
            vm.SearchText=mode=="hidden"?"absent":"match";
            vm.SelectedCommand=mode=="none"?null:selected;
            if(mode=="pinned")selected.Description="renamed";
            string path=Path.Combine(f.Folder.FullName,"import.json");
            File.WriteAllText(path,"""[{"Shortcut":"b","Description":"match imported","Path":"https://example.org","IconMode":2}]""");
            Assert.Equal(new RunnerSettingsViewModel.ImportSummary(1,0,0,0),vm.ImportCommands(path));
            Assert.Equal(2,vm.Commands!.Count);
            Assert.Same(selected,vm.Commands[0]);
            Assert.Same(mode is "visible" or "pinned"?selected:null,vm.SelectedCommand);
            if(mode=="hidden")Assert.Empty(vm.FilteredCommands!.Cast<CommandViewModel>());
            else Assert.Equal(2,vm.FilteredCommands!.Cast<CommandViewModel>().Count());
            Assert.True(vm.HasUnsavedChanges);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Fact]
    public void ContextlessEditorRetainsDraftAndNeverPublishesAnUnconfirmedSave()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(null);
            // Without a host context only the standard profile fallback
            // is available; compare the real lookup rather than assuming
            // this Windows user has no legacy Runner configuration.
            Assert.Equal(SettingsMigration.FindLegacyFile(null),vm.LegacySettingsFile);
            vm.DisplayProvider=()=>throw new InvalidOperationException("display service unavailable");
            vm.LoadCommands();
            Assert.Single(vm.Displays);
            var model=Assert.Single(vm.Commands!);
            model.Description="pending";
            vm.SaveChanges();
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(model.IsDirty);
            Assert.Equal("",Assert.Single(f.Host.Settings.Commands).Description);
            Assert.Equal("t",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t"))).Title);
            Assert.Equal(0,f.Host.SaveCalls);
            Assert.Equal(0,f.Host.RequeryCalls);
            Assert.Empty(f.Host.Messages);
            Assert.Empty(f.Host.Warnings);
            vm.DiscardChanges();
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal("",Assert.Single(vm.Commands!).Description);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DraftMembershipAndSubscriptionLifetimeRemainValidAcrossReloadOrImport(bool import)
    {
        FlowHostFixture.Sta(()=>
        {
            var command=Cmd("a");command.Description="match";
            using var f=new FlowHostFixture(command);
            var vm=new RunnerSettingsViewModel(f.Context);
            var foreign=new CommandViewModel(Cmd("foreign"));
            Assert.False(vm.ContainsDraft(foreign));
            vm.LoadCommands();
            var old=Assert.Single(vm.Commands!);
            Assert.True(vm.ContainsDraft(old));
            Assert.False(vm.ContainsDraft(foreign));
            vm.SearchText="match";
            vm.SelectedCommand=old;
            old.Description="edited";
            Assert.Same(old,Assert.Single(vm.FilteredCommands!.Cast<CommandViewModel>()));
            var previousView=vm.FilteredCommands;
            if(import)
            {
                string path=Path.Combine(f.Folder.FullName,"import.json");
                File.WriteAllText(path,"""[{"Shortcut":"b","Description":"match second","Path":"https://example.org","IconMode":2}]""");
                Assert.Equal(1,vm.ImportCommands(path).Imported);
                Assert.True(vm.ContainsDraft(old));
                Assert.Same(old,vm.SelectedCommand);
                Assert.Equal(2,vm.FilteredCommands!.Cast<CommandViewModel>().Count());
            }
            else
            {
                vm.LoadCommands();
                Assert.False(vm.ContainsDraft(old));
                Assert.Null(vm.SelectedCommand);
                Assert.False(vm.HasUnsavedChanges);
                old.Description="detached mutation";
                Assert.False(vm.HasUnsavedChanges);
                Assert.Equal("match",Assert.Single(vm.FilteredCommands!.Cast<CommandViewModel>()).Description);
            }
            Assert.NotSame(previousView,vm.FilteredCommands);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }
}
