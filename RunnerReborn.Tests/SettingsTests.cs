using System;
using System.Text;
using System.Text.Json;
using System.IO;
using System.Threading;
using System.Runtime.ExceptionServices;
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
            System.IO.File.WriteAllText(path,JsonSerializer.Serialize(new Settings{Commands=new System.Collections.ObjectModel.ObservableCollection<Command>(expected)}));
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
            System.IO.File.WriteAllText(path,"{\"Commands\":["+JsonSerializer.Serialize(expected[0])+",null]}");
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
    [Fact] public void ImportKeepsValidEntriesAroundMalformedRecords()
    {
        var result=SettingsMigration.ParseForImport("""[{"Shortcut":"t","Path":"wt.exe"},42,{"Shortcut":"bad alias","Path":"a.exe"},{"Shortcut":"d","Path":"taskmgr.exe"},{"Shortcut":"broken","Path":42}]""");
        Assert.Equal(2,result.Commands.Count);
        Assert.Equal(3,result.SkippedInvalid);
    }

    [Fact] public void ImportRejectsDuplicateCommandContainers()
    {
        Assert.Throws<System.IO.InvalidDataException>(()=>SettingsMigration.ParseForImport("""{"Commands":[],"commands":[]}"""));
    }

    [Fact] public void ImportComparerDeduplicatesOnlyIdenticalCommands()
    {
        var entries=new System.Collections.Generic.HashSet<Command>(SettingsMigration.ImportComparer);
        Assert.True(entries.Add(new Command{Shortcut="t",Path="wt.exe"}));
        Assert.False(entries.Add(new Command{Shortcut="T",Path="wt.exe"}));
        Assert.True(entries.Add(new Command{Shortcut="T",Path="wt.exe",RunAsAdministrator=true}));
        Assert.True(entries.Add(new Command{Shortcut="T",Path="WT.exe"}));
    }

    [Fact] public void OversizedSettingsAreRejectedBeforeHostWrite()
    {
        var settings=new Settings();
        settings.Commands.Add(new Command{Shortcut="t",Path="wt.exe",Description=new string('x',SettingsMigration.MaxSettingsBytes)});
        Assert.Throws<System.IO.InvalidDataException>(()=>SettingsMigration.ValidateSavePayload(settings));
    }
    [Fact] public void VerifySavedRejectsImporterOnlyShapesAndCase()
    {
        string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            var expected=new[]{new Command{Shortcut="t",Path="wt.exe"}};
            var array=JsonSerializer.Serialize(expected);
            System.IO.File.WriteAllText(path,array);
            Assert.False(SettingsMigration.VerifySaved(path,expected));
            System.IO.File.WriteAllText(path,"{\"commands\":"+array+"}");
            Assert.False(SettingsMigration.VerifySaved(path,expected));
            System.IO.File.WriteAllText(path,"{\"Commands\":[{\"shortcut\":\"t\",\"path\":\"wt.exe\"}]}");
            Assert.False(SettingsMigration.VerifySaved(path,expected));
            System.IO.File.WriteAllText(path,"{\"Commands\":"+array+"}");
            Assert.True(SettingsMigration.VerifySaved(path,expected));
        }
        finally { System.IO.File.Delete(path); }
    }

    [Fact] public void DuplicateFieldsAreRejectedRatherThanLastValueWins()
    {
        var result=SettingsMigration.ParseForImport("""[{"Shortcut":"t","Path":"wt.exe","RunAsAdministrator":true,"runasadministrator":false},{"Shortcut":"d","Path":"taskmgr.exe"}]""");
        Assert.Single(result.Commands);
        Assert.Equal("d",result.Commands[0].Shortcut);
        Assert.Equal(1,result.SkippedInvalid);
    }

    [Fact] public void SavedDuplicateFieldsAreRejected()
    {
        string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            var expected=new[]{new Command{Shortcut="t",Path="wt.exe"}};
            System.IO.File.WriteAllText(path,"{\"Commands\":[{\"Shortcut\":\"t\",\"Path\":\"other.exe\",\"Path\":\"wt.exe\"}]}");
            Assert.False(SettingsMigration.VerifySaved(path,expected));
        }
        finally { System.IO.File.Delete(path); }
    }

    [Fact] public void EmbeddedNullInLaunchFieldsIsRejected()
    {
        Assert.False(SettingsMigration.IsValidCommand(new Command{Shortcut="t",Path="wt.exe",WorkingDirectory="C:\\a\0b"}));
        Assert.False(SettingsMigration.IsValidCommand(new Command{Shortcut="t",Path="wt.exe",ArgumentsFormat="a\0b"}));
        Assert.False(SettingsMigration.IsValidCommand(new Command{Shortcut="t",Path="wt.exe",MonitorDevice="a\0b"}));
        Assert.True(SettingsMigration.IsValidCommand(new Command{Shortcut="t",Path="wt.exe"}));
    }
    [Fact] public void QuotedEmptyPathIsRejectedByImportAndLaunchValidation()
    {
        Assert.False(SettingsMigration.IsValidCommand(new Command{Shortcut="t",Path="\"  \""}));
        var json=JsonSerializer.Serialize(new[]{new Command{Shortcut="t",Path="\"\""}});
        var result=SettingsMigration.ParseForImport(json);
        Assert.Empty(result.Commands);
        Assert.Equal(1,result.SkippedInvalid);
    }
    [Fact] public void MonitorPickerKeepsExactSavedSpellingAndRecognizesCaseVariant()
    {
        var displays=RunnerSettingsViewModel.MergeDisplayChoices(
            new[]{new DisplayChoice("MONITOR-ID","Physical monitor")},
            new[]{"monitor-id","MONITOR-ID","monitor-id"});
        Assert.Equal(3,displays.Count);
        Assert.Equal("monitor-id",displays[2].Id);
        Assert.Equal("Physical monitor (saved ID)",displays[2].Label);
    }

    [Fact] public void MonitorPickerKeepsAllDisconnectedSavedSpellings()
    {
        var displays=RunnerSettingsViewModel.MergeDisplayChoices(
            Array.Empty<DisplayChoice>(),new[]{"OFFLINE","offline"});
        Assert.Equal(3,displays.Count);
        Assert.Equal("Saved display unavailable — OFFLINE",displays[1].Label);
        Assert.Equal("Saved display unavailable — offline",displays[2].Label);
    }
    [Fact] public void ImportRetainsFilteredEditedCommandAndSelection()
    {
        ExceptionDispatchInfo? failure=null;
        var thread=new Thread(()=>
        {
            var previous=Runner.Settings;
            string path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+".json");
            try
            {
                Runner.Settings=new Settings();
                Runner.Settings.Commands.Add(new Command{Shortcut="t",Path="wt.exe",Description="Original"});
                var vm=new RunnerSettingsViewModel(null!);
                vm.LoadCommands();
                vm.SearchText="Original";
                var command=Assert.Single(vm.Commands!);
                vm.SelectedCommand=command;
                command.Description="Renamed";
                Assert.True(vm.FilteredCommands!.Contains(command));
                File.WriteAllText(path,"[{\"Shortcut\":\"d\",\"Path\":\"taskmgr.exe\"}]");
                Assert.Equal(1,vm.ImportCommands(path).Imported);
                Assert.Same(command,vm.SelectedCommand);
                Assert.True(vm.FilteredCommands!.Contains(command));
                Assert.True(vm.HasUnsavedChanges);
                Assert.True(command.IsDirty);
                vm.SearchText="Other";
                Assert.False(vm.FilteredCommands!.Contains(command));
                vm.DiscardChanges();
                Assert.False(vm.HasUnsavedChanges);
                Assert.Equal("Original",Assert.Single(vm.Commands!).Description);
            }
            catch(Exception ex) { failure=ExceptionDispatchInfo.Capture(ex); }
            finally { Runner.Settings=previous; File.Delete(path); }
        }) {IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)),"STA settings fixture timed out");
        failure?.Throw();
    }

    [Theory]
    [InlineData(@"\uD800")]
    [InlineData(@"\uDC00")]
    public void UndecodablePropertyNameSkipsOnlyMalformedImportedRecord(string escape)
    {
        string json="[{\"Shortcut\":\"t\",\"Path\":\"wt.exe\"},{\"Shortcut\":\"bad\",\"Path\":\"other.exe\",\""+escape+"\":0},{\"Shortcut\":\"d\",\"Path\":\"taskmgr.exe\",\"\\uD83D\\uDE00\":1}]";
        var result=SettingsMigration.ParseForImport(json);
        Assert.Equal(1,result.SkippedInvalid);
        Assert.Collection(result.Commands,c=>Assert.Equal("t",c.Shortcut),c=>Assert.Equal("d",c.Shortcut));
    }

    [Fact] public void InvalidUnicodePropertyNameRejectsHostSaveVerification()
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            var expected=new[]{new Command{Shortcut="t",Path="wt.exe"}};
            File.WriteAllText(path,"{\"Commands\":[{\"Shortcut\":\"t\",\"Path\":\"wt.exe\",\"\\uD800\":0}]}");
            Assert.False(SettingsMigration.VerifySaved(path,expected));
        }
        finally { File.Delete(path); }
    }

    [Fact] public void InvalidUnicodeInRootNameRejectsAmbiguousImportContainer()
    {
        Assert.Throws<InvalidDataException>(()=>SettingsMigration.ParseForImport("""{"Commands":[],"\uD800":0}"""));
    }

    [Theory]
    [InlineData("utf8")]
    [InlineData("utf8-bom")]
    [InlineData("utf16-le")]
    [InlineData("utf16-be")]
    [InlineData("utf32-le")]
    [InlineData("utf32-be")]
    public void StrictSettingsDecoderPreservesSupportedEncodings(string kind)
    {
        Encoding encoding=kind switch
        {
            "utf8"=>new UTF8Encoding(false,true),
            "utf8-bom"=>new UTF8Encoding(true,true),
            "utf16-le"=>new UnicodeEncoding(false,true,true),
            "utf16-be"=>new UnicodeEncoding(true,true,true),
            "utf32-le"=>new UTF32Encoding(false,true,true),
            "utf32-be"=>new UTF32Encoding(true,true,true),
            _=>throw new ArgumentException(nameof(kind))
        };
        const string json="""[{"Shortcut":"t","Path":"C:\\工具\\😀.exe","ArgumentsFormat":"текст"}]""";
        byte[] prefix=encoding.GetPreamble();
        byte[] payload=encoding.GetBytes(json);
        byte[] bytes=new byte[prefix.Length+payload.Length];
        prefix.CopyTo(bytes,0);
        payload.CopyTo(bytes,prefix.Length);
        Assert.Equal(json,SettingsMigration.DecodeSettings(bytes));
        var command=Assert.Single(SettingsMigration.ParseForImport(SettingsMigration.DecodeSettings(bytes)).Commands);
        Assert.Equal(@"C:\工具\😀.exe",command.Path);
        Assert.Equal("текст",command.ArgumentsFormat);
    }

    [Theory]
    [InlineData("80")]
    [InlineData("EFBBBFC0AF")]
    [InlineData("FFFE00D8")]
    [InlineData("FEFFD800")]
    [InlineData("FFFE000000001100")]
    [InlineData("0000FEFF00110000")]
    public void MalformedSettingsBytesAreNeverReplaced(string hex)
        => Assert.Throws<InvalidDataException>(()=>SettingsMigration.DecodeSettings(Convert.FromHexString(hex)));

    [Fact] public void InvalidUtf8CannotImportOrVerifyAsReplacementCharacter()
    {
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            var expected=new[]{new Command{Shortcut="t",Path="C:\\tool\ufffd.exe"}};
            byte[] prefix=Encoding.UTF8.GetBytes("{\"Commands\":[{\"Shortcut\":\"t\",\"Path\":\"C:\\\\tool");
            byte[] suffix=Encoding.UTF8.GetBytes(".exe\"}]}");
            byte[] bytes=new byte[prefix.Length+1+suffix.Length];
            prefix.CopyTo(bytes,0);
            bytes[prefix.Length]=0x80;
            suffix.CopyTo(bytes,prefix.Length+1);
            File.WriteAllBytes(path,bytes);
            Assert.Throws<InvalidDataException>(()=>SettingsMigration.ReadForImport(path));
            Assert.False(SettingsMigration.VerifySaved(path,expected));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(nameof(Command.Shortcut))]
    [InlineData(nameof(Command.Description))]
    [InlineData(nameof(Command.Path))]
    [InlineData(nameof(Command.WorkingDirectory))]
    [InlineData(nameof(Command.ArgumentsFormat))]
    [InlineData(nameof(Command.MonitorDevice))]
    [InlineData(nameof(Command.CustomIconPath))]
    public void SavePreflightRejectsUnpairedSurrogatesInEveryPersistedTextField(string field)
    {
        foreach (char invalid in new[]{'\uD800','\uDC00'})
        {
            var command=new Command{Shortcut="t",Path="wt.exe"};
            typeof(Command).GetProperty(field)!.SetValue(command,"before"+invalid+"after");
            var settings=new Settings();
            settings.Commands.Add(command);
            var error=Assert.Throws<InvalidDataException>(()=>SettingsMigration.ValidateSavePayload(settings));
            Assert.Contains(field,error.Message);
        }
    }

    [Fact] public void SavePreflightAcceptsValidSupplementaryAndReplacementCharacters()
    {
        var settings=new Settings();
        var command=new Command{Shortcut="t",Path=@"C:\工具\😀.exe",Description="Valid \ufffd",ArgumentsFormat="текст 😀"};
        settings.Commands.Add(command);
        SettingsMigration.ValidateSavePayload(settings);
        var roundTrip=JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings))!;
        Assert.True(SettingsMigration.SameCommand(command,Assert.Single(roundTrip.Commands)));
    }
}
