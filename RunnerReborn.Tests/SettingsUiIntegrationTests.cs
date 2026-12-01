using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using Flow.Launcher.Plugin.Runner.Reborn;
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
}
