using System;
using System.Text.Json;
using Xunit;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;

namespace RunnerReborn.Tests;

public class SettingsTests
{
    [Fact] public void LegacyDefaultsAndFields()
    {
        var command = Assert.Single(SettingsMigration.Parse("""
            {"Commands":[{"Shortcut":"ta","Description":"Admin Terminal","Path":"wt.exe","ArgumentsFormat":"-w new","RunAsAdministrator":true}]}
            """));
        Assert.Equal("ta", command.Shortcut);
        Assert.Equal("-w new", command.ArgumentsFormat);
        Assert.True(command.RunAsAdministrator);
        Assert.Equal(PlacementMode.SystemDefault, command.WindowPlacement);
        Assert.Equal(CommandIconMode.Automatic, command.IconMode);
        Assert.False(command.HideConsoleWindow);
        Assert.False(command.MoveExistingWindow);
    }

    [Fact] public void LegacyArrayAndInvalidStructure()
    {
        Assert.Single(SettingsMigration.Parse("""[{"shortcut":"t","path":"wt.exe"}]"""));
        Assert.Empty(SettingsMigration.Parse("""{"commands":[]}"""));
        Assert.Throws<System.IO.InvalidDataException>(() => SettingsMigration.Parse("""{"unrelated":true}"""));
    }

    [Fact] public void SettingsRoundTrip()
    {
        var original = new Command { Shortcut = "d", Path = "taskmgr.exe", WindowPlacement = PlacementMode.SpecificMonitor,
            MonitorDevice = "display-id", MoveExistingWindow = true, IconMode = CommandIconMode.Custom,
            CustomIconPath = "icon.png", HideConsoleWindow = true };
        var restored = JsonSerializer.Deserialize<Command>(JsonSerializer.Serialize(original))!;
        Assert.True(SettingsMigration.SameCommand(original, restored));
        restored.MonitorDevice = "other";
        Assert.False(SettingsMigration.SameCommand(original, restored));
    }

    [Fact] public void DirtyStateUsesLastSavedSnapshot()
    {
        var vm = new CommandViewModel(new Command { Shortcut = "t", Path = "wt.exe" });
        Assert.False(vm.IsDirty);
        vm.WindowPlacement = PlacementMode.FlowLauncher;
        vm.MoveExistingWindow = true;
        Assert.True(vm.IsDirty);
        Assert.True(vm.CanMoveExisting);
        vm.AcceptChanges();
        Assert.False(vm.IsDirty);
        vm.WindowPlacement = PlacementMode.SystemDefault;
        Assert.True(vm.IsDirty);
        Assert.False(vm.CanMoveExisting);
        vm.WindowPlacement = PlacementMode.FlowLauncher;
        Assert.False(vm.IsDirty);
        Assert.True(vm.GetCommand().MoveExistingWindow);
    }

    [Fact] public void IconAndMonitorEnablement()
    {
        var vm = new CommandViewModel(new Command());
        Assert.False(vm.CanPickMonitor);
        Assert.False(vm.CanPickIcon);
        vm.WindowPlacement = PlacementMode.SpecificMonitor;
        vm.IconMode = CommandIconMode.Custom;
        Assert.True(vm.CanPickMonitor);
        Assert.True(vm.CanPickIcon);
    }
    [Fact] public void CaseOnlyEditIsNotTheSameSavedCommand()
    {
        var a = new Command { Shortcut="t", Path="wt.exe" };
        var b = new Command { Shortcut="T", Path="wt.exe" };
        Assert.False(SettingsMigration.SameCommand(a,b));
        Assert.True(SettingsMigration.SameForImport(a,b));
    }

    [Fact] public void VerifySavedRequiresMatchingPayload()
    {
        string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            var expected=new[]{new Command { Shortcut="t", Path="wt.exe", WindowPlacement=PlacementMode.FlowLauncher }};
            Assert.False(SettingsMigration.VerifySaved(path,expected));
            System.IO.File.WriteAllText(path,JsonSerializer.Serialize(expected));
            Assert.True(SettingsMigration.VerifySaved(path,expected));
            expected[0].WindowPlacement=PlacementMode.PrimaryMonitor;
            Assert.False(SettingsMigration.VerifySaved(path,expected));
            System.IO.File.WriteAllText(path,"{broken");
            Assert.False(SettingsMigration.VerifySaved(path,expected));
        }
        finally { System.IO.File.Delete(path); }
    }

    [Fact] public void ImportNormalizesLegacyNullsAndUnknownModes()
    {
        var command=Assert.Single(SettingsMigration.Parse("""[{"Shortcut":"t","Path":"wt.exe","Description":null,"WindowPlacement":999,"IconMode":999}]"""));
        Assert.Equal("",command.Description);
        Assert.Equal(PlacementMode.SystemDefault,command.WindowPlacement);
        Assert.Equal(CommandIconMode.Automatic,command.IconMode);
    }
    [Fact] public void ImportReportsSkippedIncompleteEntries()
    {
        var result=SettingsMigration.ParseForImport("""[null,{"Shortcut":"t","Path":"wt.exe"},{"Shortcut":"bad","Path":""}]""");
        Assert.Single(result.Commands);
        Assert.Equal(2,result.SkippedInvalid);
    }

    [Fact] public void SavedVerificationDoesNotIgnoreInvalidExtraEntries()
    {
        string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            var expected=new[]{new Command {Shortcut="t",Path="wt.exe"}};
            System.IO.File.WriteAllText(path,"["+JsonSerializer.Serialize(expected[0])+",null]");
            Assert.False(SettingsMigration.VerifySaved(path,expected));
        }
        finally { System.IO.File.Delete(path); }
    }

    [Fact] public void ViewModelNormalizesBaselineAndUsesShortcutAsFallback()
    {
        var vm=new CommandViewModel(new Command {Shortcut="t",Path="wt.exe",Description=null!});
        Assert.Equal("t",vm.DisplayText);
        vm.Description="Terminal";
        vm.Description="";
        Assert.False(vm.IsDirty);
        Assert.Equal("t",vm.DisplayText);
    }
}
