using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Xunit;

namespace RunnerReborn.Tests;

public class UtilityCoverageTests
{
    [Theory]
    [InlineData(true,Visibility.Visible)]
    [InlineData(false,Visibility.Collapsed)]
    [InlineData(null,Visibility.Collapsed)]
    [InlineData("true",Visibility.Collapsed)]
    public void BooleanVisibilityConverterDistinguishesRealBooleans(object? value,Visibility expected)
    {
        var converter=new BoolToVisibilityConverter();
        Assert.Equal(expected,converter.Convert(value,typeof(Visibility),null,CultureInfo.InvariantCulture));
        Assert.Same(Binding.DoNothing,converter.ConvertBack(expected,typeof(bool),null,CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(null,null,Visibility.Hidden)]
    [InlineData("",null,Visibility.Hidden)]
    [InlineData(" \t",null,Visibility.Hidden)]
    [InlineData("text",null,Visibility.Visible)]
    [InlineData(0,null,Visibility.Visible)]
    [InlineData(null,"invert",Visibility.Visible)]
    [InlineData("","INVERT",Visibility.Visible)]
    [InlineData("text","Invert",Visibility.Hidden)]
    [InlineData("text","other",Visibility.Visible)]
    public void NullVisibilityConverterHandlesWhitespaceAndInversion(object? value,string? parameter,Visibility expected)
    {
        var converter=new NullToVisibilityConverter();
        Assert.Equal(expected,converter.Convert(value,typeof(Visibility),parameter,CultureInfo.InvariantCulture));
        Assert.Same(Binding.DoNothing,converter.ConvertBack(expected,typeof(string),parameter,CultureInfo.InvariantCulture));
    }

    [Fact] public void RelayCommandRejectsNullActionsAndHonorsBothPredicateOverloads()
    {
        FlowHostFixture.Sta(()=>
        {
            Assert.Throws<ArgumentNullException>(()=>new RelayCommand((Action)null!));
            Assert.Throws<ArgumentNullException>(()=>new RelayCommand((Action<object?>)null!));
            object? received=null;
            var command=new RelayCommand(value=>received=value,value=>value is string);
            Assert.False(command.CanExecute(42));
            command.Execute(42);
            Assert.Null(received);
            Assert.True(command.CanExecute("ok"));
            command.Execute("ok");
            Assert.Equal("ok",received);
            int executions=0;
            bool allowed=false;
            var simple=new RelayCommand(()=>executions++,()=>allowed);
            simple.Execute(null);
            Assert.Equal(0,executions);
            allowed=true;
            simple.Execute(null);
            Assert.Equal(1,executions);
            new RelayCommand(()=>executions++).Execute(null);
            Assert.Equal(2,executions);
            new RelayCommand(_=>executions++).Execute(null);
            Assert.Equal(3,executions);
            EventHandler handler=(_,_)=>{};
            simple.CanExecuteChanged+=handler;
            simple.CanExecuteChanged-=handler;
        });
    }

    [Theory]
    [InlineData(nameof(Command.Description),"description")]
    [InlineData(nameof(Command.Shortcut),"new")]
    [InlineData(nameof(Command.Path),@"C:\fixture.exe")]
    [InlineData(nameof(Command.WorkingDirectory),@"C:\fixture")]
    [InlineData(nameof(Command.ArgumentsFormat),"{0}")]
    [InlineData(nameof(Command.RunAsAdministrator),true)]
    [InlineData(nameof(Command.HideConsoleWindow),true)]
    [InlineData(nameof(Command.WindowPlacement),PlacementMode.SpecificMonitor)]
    [InlineData(nameof(Command.MonitorDevice),"monitor")]
    [InlineData(nameof(Command.MoveExistingWindow),true)]
    [InlineData(nameof(Command.IconMode),CommandIconMode.Custom)]
    [InlineData(nameof(Command.CustomIconPath),"icon.png")]
    public void EachEditablePropertyTracksDirtyStateAndRoundTrips(string field,object value)
    {
        var model=new CommandViewModel(new Command());
        var property=typeof(CommandViewModel).GetProperty(field)!;
        var original=property.GetValue(model);
        var notifications=new List<string?>();
        model.PropertyChanged+=(_,e)=>notifications.Add(e.PropertyName);
        property.SetValue(model,value);
        Assert.True(model.IsDirty);
        Assert.Contains(field,notifications);
        Assert.Contains(nameof(CommandViewModel.IsDirty),notifications);
        Assert.StartsWith("● ",model.DisplayText);
        var saved=model.GetCommand();
        Assert.Equal(value,typeof(Command).GetProperty(field)!.GetValue(saved));
        Assert.False(SettingsMigration.SameCommand(new Command(),saved));
        Assert.False(SettingsMigration.SameForImport(new Command(),saved));
        notifications.Clear();
        property.SetValue(model,value);
        Assert.Empty(notifications);
        property.SetValue(model,original);
        Assert.False(model.IsDirty);
        property.SetValue(model,value);
        model.AcceptChanges();
        Assert.False(model.IsDirty);
        Assert.True(SettingsMigration.SameCommand(saved,model.GetCommand()));
    }

    [Fact] public void NullAndUnknownLegacyFieldsAreNormalizedByModelAndMigration()
    {
        var legacy=new Command
        {
            Shortcut=null!,Description=null!,Path=null!,WorkingDirectory=null!,ArgumentsFormat=null!,
            MonitorDevice=null!,CustomIconPath=null!,WindowPlacement=(PlacementMode)999,IconMode=(CommandIconMode)999
        };
        var model=new CommandViewModel(legacy);
        Assert.Equal("(New command)",model.DisplayText);
        Assert.Equal(5,model.PlacementModes.Length);
        Assert.Equal(Enum.GetValues<CommandIconMode>(),model.IconModes);
        Assert.False(model.CanPickMonitor);
        Assert.False(model.CanPickIcon);
        Assert.False(model.CanMoveExisting);
        Assert.True(SettingsMigration.SameCommand(SettingsMigration.Normalize(legacy),model.GetCommand()));
        model.MonitorDevice="monitor";
        model.MonitorDevice=null!;
        Assert.Equal("monitor",model.MonitorDevice);
        model.Description=null!;model.Shortcut=null!;model.Path=null!;
        model.WorkingDirectory=null!;model.ArgumentsFormat=null!;model.CustomIconPath=null!;
        Assert.Equal("",model.Description);
        Assert.Equal("",model.Path);
        Assert.Equal("",model.ArgumentsFormat);
        Assert.False(SettingsMigration.SameCommand(null,new Command()));
        Assert.False(SettingsMigration.SameCommand(new Command(),null));
        Assert.True(SettingsMigration.ImportComparer.Equals(legacy,legacy));
    }

    [Fact] public void DerivedArgumentPropertiesTrackTemplateWithoutBeingPersisted()
    {
        var c=new Command{ArgumentsFormat="{0} {3}"};
        Assert.Equal(4,c.TermsCount);
        Assert.False(c.UnlimitedTerms);
        c.ArgumentsFormat="{*}";
        Assert.True(c.UnlimitedTerms);
        Assert.Equal(0,c.TermsCount);
        c.ArgumentsFormat="{0";
        Assert.False(c.UnlimitedTerms);
        Assert.Equal(0,c.TermsCount);
    }
}
