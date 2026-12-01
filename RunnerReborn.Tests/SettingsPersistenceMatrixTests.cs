using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Xunit;

namespace RunnerReborn.Tests;

public class SettingsPersistenceMatrixTests
{
    // All placement/icon/elevation/console/existing-window combinations use
    // the real settings editor, host persistence, strict reader and Flow query.
    // URLs and owned temporary files avoid external app launches or network IO.
    [Theory]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,0)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,1)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,2)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,3)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,4)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,5)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,6)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Automatic,7)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,0)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,1)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,2)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,3)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,4)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,5)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,6)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Custom,7)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,0)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,1)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,2)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,3)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,4)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,5)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,6)]
    [InlineData(PlacementMode.SystemDefault,CommandIconMode.Default,7)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,0)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,1)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,2)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,3)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,4)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,5)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,6)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Automatic,7)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,0)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,1)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,2)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,3)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,4)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,5)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,6)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Custom,7)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,0)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,1)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,2)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,3)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,4)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,5)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,6)]
    [InlineData(PlacementMode.FlowLauncher,CommandIconMode.Default,7)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,0)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,1)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,2)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,3)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,4)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,5)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,6)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Automatic,7)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,0)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,1)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,2)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,3)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,4)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,5)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,6)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Custom,7)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,0)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,1)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,2)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,3)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,4)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,5)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,6)]
    [InlineData(PlacementMode.MouseCursor,CommandIconMode.Default,7)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,0)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,1)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,2)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,3)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,4)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,5)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,6)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Automatic,7)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,0)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,1)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,2)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,3)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,4)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,5)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,6)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Custom,7)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,0)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,1)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,2)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,3)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,4)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,5)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,6)]
    [InlineData(PlacementMode.PrimaryMonitor,CommandIconMode.Default,7)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,0)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,1)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,2)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,3)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,4)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,5)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,6)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Automatic,7)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,0)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,1)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,2)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,3)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,4)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,5)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,6)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Custom,7)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,0)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,1)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,2)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,3)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,4)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,5)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,6)]
    [InlineData(PlacementMode.SpecificMonitor,CommandIconMode.Default,7)]
    public void FullConfigurationSurvivesSaveReloadAndLegacyImport(PlacementMode placement,CommandIconMode icon,int flags)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(new Command{Shortcut="original",Path="https://example.com",IconMode=CommandIconMode.Default});
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.DisplayProvider=()=>new[]{new DisplayChoice("fixture-display","Fixture display")};
            vm.LoadCommands();
            var model=Assert.Single(vm.Commands!);
            var expected=new Command
            {
                Shortcut="Launch",Description="工具 — Test 😀",Path="https://example.com/a%20b",
                WorkingDirectory=f.Folder.FullName,ArgumentsFormat="--name {0} {1}",
                RunAsAdministrator=(flags&1)!=0,HideConsoleWindow=(flags&2)!=0,
                WindowPlacement=placement,MonitorDevice="fixture-display",MoveExistingWindow=(flags&4)!=0,
                IconMode=icon,CustomIconPath="missing-fixture.png"
            };
            model.Shortcut=expected.Shortcut;model.Description=expected.Description;
            model.Path=expected.Path;model.WorkingDirectory=expected.WorkingDirectory;
            model.ArgumentsFormat=expected.ArgumentsFormat;model.RunAsAdministrator=expected.RunAsAdministrator;
            model.HideConsoleWindow=expected.HideConsoleWindow;model.WindowPlacement=expected.WindowPlacement;
            model.MonitorDevice=expected.MonitorDevice;model.MoveExistingWindow=expected.MoveExistingWindow;
            model.IconMode=expected.IconMode;model.CustomIconPath=expected.CustomIconPath;
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(model.IsDirty);
            Assert.True(vm.SaveCommand.CanExecute(null));
            Assert.True(SettingsMigration.SameCommand(expected,model.GetCommand()));
            Assert.Equal(placement!=PlacementMode.SystemDefault,model.CanMoveExisting);
            Assert.Equal(placement==PlacementMode.SpecificMonitor,model.CanPickMonitor);
            Assert.Equal(icon==CommandIconMode.Custom,model.CanPickIcon);
            vm.SaveCommand.Execute(null);
            Assert.Equal(1,f.Host.SaveCalls);
            Assert.Equal(1,f.Host.RequeryCalls);
            Assert.False(vm.HasUnsavedChanges);
            Assert.False(model.IsDirty);
            Assert.False(vm.SaveCommand.CanExecute(null));
            Assert.True(SettingsMigration.SameCommand(expected,Assert.Single(f.Host.Settings.Commands)));
            string file=Path.Combine(f.Folder.FullName,"Settings.json");
            Assert.True(SettingsMigration.VerifySaved(file,new[]{expected}));
            Assert.True(SettingsMigration.SameCommand(expected,Assert.Single(SettingsMigration.Read(file))));
            using(var doc=JsonDocument.Parse(File.ReadAllText(file)))
            {
                var entry=doc.RootElement.GetProperty("Commands")[0];
                Assert.False(entry.TryGetProperty(nameof(Command.TermsCount),out _));
                Assert.False(entry.TryGetProperty(nameof(Command.UnlimitedTerms),out _));
            }
            vm.DiscardChanges();
            Assert.True(SettingsMigration.SameCommand(expected,Assert.Single(vm.Commands!).GetCommand()));
            Assert.False(vm.HasUnsavedChanges);
            var query=Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("lAuNcH \"two words\" end")));
            Assert.Equal("工具 — Test 😀 → two words end",query.Title);
            Assert.Equal("r Launch \"two words\" end",query.AutoCompleteText);
            Assert.Empty(f.Starts);
            Assert.Equal(0,f.Host.FuzzyCalls);
        });
    }

    [Theory]
    [InlineData("Shortcut")]
    [InlineData("Description")]
    [InlineData("Path")]
    [InlineData("WorkingDirectory")]
    [InlineData("ArgumentsFormat")]
    [InlineData("MonitorDevice")]
    [InlineData("CustomIconPath")]
    public void ImportComparerAndPersistedComparerHaveConsistentEqualityForCaseEdits(string field)
    {
        var a=new Command{Shortcut="Launch",Path="https://example.com",Description="value",
            WorkingDirectory=@"C:\fixture",ArgumentsFormat="VALUE",MonitorDevice="DISPLAY",CustomIconPath="ICON.png"};
        var b=SettingsMigration.Parse(JsonSerializer.Serialize(new[]{a})).Single();
        var property=typeof(Command).GetProperty(field)!;
        string original=(string)property.GetValue(a)!;
        string changed=original.ToUpperInvariant()==original?original.ToLowerInvariant():original.ToUpperInvariant();
        Assert.NotEqual(original,changed);
        property.SetValue(b,changed);
        Assert.False(SettingsMigration.SameCommand(a,b));
        Assert.False(SettingsMigration.SameCommand(b,a));
        var comparer=SettingsMigration.ImportComparer;
        bool equivalent=field==nameof(Command.Shortcut);
        Assert.Equal(equivalent,comparer.Equals(a,b));
        Assert.Equal(equivalent,comparer.Equals(b,a));
        if(equivalent)Assert.Equal(comparer.GetHashCode(a),comparer.GetHashCode(b));
        Assert.Equal(equivalent?1:2,new HashSet<Command>(new[]{a,b},comparer).Count);
    }
}
