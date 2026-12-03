using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using PlacementMode = Flow.Launcher.Plugin.Runner.Reborn.PlacementMode;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Xunit;

namespace RunnerReborn.Tests;

public class SettingsBindingTests
{
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach(var descendant in Descendants(child))yield return descendant;
    }

    private static (DependencyObject Element,DependencyProperty Property) Editor(DependencyObject root,string field)
    {
        static IEnumerable<DependencyProperty> Properties(DependencyObject element) => element switch
        {
            TextBox => new[]{TextBox.TextProperty},
            ToggleButton => new[]{ToggleButton.IsCheckedProperty},
            ComboBox => new[]{Selector.SelectedValueProperty,Selector.SelectedItemProperty},
            _ => Array.Empty<DependencyProperty>()
        };
        return Assert.Single(Descendants(root).SelectMany(element=>Properties(element)
            .Where(property=>BindingOperations.GetBinding(element,property)?.Path?.Path=="SelectedCommand."+field)
            .Select(property=>(element,property))));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(25)]
    public void SettingsLayoutKeepsSearchListAndButtonsAdjacentWithOrWithoutEditor(int count)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Enumerable.Range(0,count).Select(i=>new Command
            {Shortcut="cmd"+i,Path="https://example.com",IconMode=CommandIconMode.Default}).ToArray());
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            using var visual=new SettingsVisualHost(panel);
            var search=Assert.IsType<Grid>(panel.FindName("CommandSearchRow"));
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            var buttons=Assert.IsType<WrapPanel>(panel.FindName("CommandActions"));
            var editor=Assert.IsType<ScrollViewer>(panel.FindName("CommandEditor"));
            double Top(FrameworkElement element)=>element.TranslatePoint(new Point(0,0),panel).Y;
            void CheckGaps()
            {
                Assert.InRange(Top(list)-Top(search)-search.ActualHeight,7d,9d);
                Assert.InRange(Top(buttons)-Top(list)-list.ActualHeight,11d,13d);
                Assert.InRange(list.ActualHeight,1d,500d);
            }
            Assert.Equal(Visibility.Collapsed,editor.Visibility);
            CheckGaps();
            double before=Top(list);
            vm.SelectedCommand=vm.Commands![0];
            visual.Synchronize();
            Assert.Equal(Visibility.Visible,editor.Visibility);
            CheckGaps();
            Assert.InRange(Top(list)-before,-1d,1d);
            vm.SelectedCommand=null;
            visual.Synchronize();
            Assert.Equal(Visibility.Collapsed,editor.Visibility);
            CheckGaps();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllSelectorsUseFlowThemeForClosedChromePopupAndSelectedItems(bool darkFirst)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(new Command{Shortcut="theme",Path="https://example.com",
                WindowPlacement=PlacementMode.SpecificMonitor,MonitorDevice="fixture",IconMode=CommandIconMode.Custom});
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            vm.DisplayProvider=()=>new[]{new DisplayChoice("fixture","Fixture display")};
            vm.RefreshDisplays();
            using var visual=new SettingsVisualHost(panel);
            vm.SelectedCommand=Assert.Single(vm.Commands!);
            var combos=Descendants(panel).OfType<ComboBox>().ToArray();
            Assert.Equal(3,combos.Length);
            var items=combos.Select(combo=>new ComboBoxItem{Content="Fixture",Style=combo.ItemContainerStyle}).ToArray();
            foreach(bool dark in new[]{darkFirst,!darkFirst})
            {
                var values=new Dictionary<string,string>
                {
                    ["Color00B"]=dark?"#2b2b2b":"#FAFAFA",
                    ["Color05B"]=dark?"#ffffff":"#1b1b1b",
                    ["Color07B"]=dark?"#363636":"#f6f6f6",
                    ["Color13B"]=dark?"#3f3f3f":"#e5e5e5",
                    ["Color15B"]="#5d5d5d",
                    ["Color21B"]=dark?"#464646":"#cccccc",
                    ["CustomContextHover"]=dark?"#3a3a3a":"#e4e4e4"
                };
                System.Windows.Media.Color Color(string key)=>
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(values[key])!;
                void Check(System.Windows.Media.Brush brush,string key)=>
                    Assert.Equal(Color(key),Assert.IsType<System.Windows.Media.SolidColorBrush>(brush).Color);
                foreach(var pair in values)
                {
                    panel.Resources[pair.Key]=new System.Windows.Media.SolidColorBrush(Color(pair.Key));
                    foreach(var item in items) item.Resources[pair.Key]=new System.Windows.Media.SolidColorBrush(Color(pair.Key));
                }
                visual.Synchronize();
                for(int i=0;i<combos.Length;i++)
                {
                    var combo=combos[i];
                    combo.ApplyTemplate();
                    Assert.True(combo.OverridesDefaultStyle);
                    Assert.False(combo.IsEditable);
                    var chrome=Assert.IsType<Border>(combo.Template.FindName("ComboChrome",combo));
                    var popup=Assert.IsType<Popup>(combo.Template.FindName("PART_Popup",combo));
                    var popupChrome=Assert.IsType<Border>(popup.Child);
                    var toggle=Assert.IsType<ToggleButton>(combo.Template.FindName("DropDownToggle",combo));
                    Check(chrome.Background,"Color07B");
                    Check(combo.Foreground,"Color05B");
                    Check(popupChrome.Background,"Color00B");
                    Assert.True(BindingOperations.IsDataBound(popup,Popup.IsOpenProperty));
                    Assert.True(BindingOperations.IsDataBound(toggle,ToggleButton.IsCheckedProperty));
                    Assert.NotNull(combo.SelectedItem);
                    var item=items[i];
                    item.ApplyTemplate();
                    item.IsSelected=true;
                    item.Measure(new Size(200,40));
                    item.Arrange(new Rect(0,0,200,40));
                    var itemChrome=Assert.IsType<Border>(item.Template.FindName("ItemChrome",item));
                    Check(item.Foreground,"Color05B");
                    Check(itemChrome.Background,"Color21B");
                    item.IsSelected=false;
                }
            }
        });
    }

    [Theory]
    [InlineData(160)]
    [InlineData(340)]
    public void SelectorChevronOccupiesRightColumnEvenWithHostToggleStyle(int width)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(new Command{Shortcut="arrow",Path="https://example.com",
                WindowPlacement=PlacementMode.SpecificMonitor,MonitorDevice="fixture",IconMode=CommandIconMode.Custom});
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            vm.DisplayProvider=()=>new[]{new DisplayChoice("fixture","Fixture display with a long label")};
            vm.RefreshDisplays();
            // The host may set implicit ToggleButton alignment/size. The
            // ComboBox hit area and chevron must not depend on that style.
            var hostStyle=new Style(typeof(ToggleButton));
            hostStyle.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left));
            hostStyle.Setters.Add(new Setter(FrameworkElement.WidthProperty,12d));
            panel.Resources[typeof(ToggleButton)]=hostStyle;
            using var visual=new SettingsVisualHost(panel);
            vm.SelectedCommand=Assert.Single(vm.Commands!);
            var combos=Descendants(panel).OfType<ComboBox>().ToArray();
            Assert.Equal(3,combos.Length);
            foreach(var combo in combos) combo.Width=width;
            visual.Synchronize();
            foreach(var combo in combos)
            {
                combo.ApplyTemplate();
                var chrome=Assert.IsType<Border>(combo.Template.FindName("ComboChrome",combo));
                var text=Assert.IsType<ContentPresenter>(combo.Template.FindName("SelectedContent",combo));
                var arrow=Assert.IsType<System.Windows.Shapes.Path>(combo.Template.FindName("Chevron",combo));
                var toggle=Assert.IsType<ToggleButton>(combo.Template.FindName("DropDownToggle",combo));
                double Left(FrameworkElement element)=>element.TranslatePoint(new Point(0,0),chrome).X;
                Assert.InRange(chrome.ActualWidth,width-1d,width+1d);
                Assert.InRange(arrow.ActualWidth,8d,10d);
                Assert.InRange(chrome.ActualWidth-Left(arrow)-arrow.ActualWidth,5d,20d);
                Assert.True(Left(text)+text.ActualWidth<=Left(arrow));
                Assert.InRange(toggle.ActualWidth,chrome.ActualWidth-3d,chrome.ActualWidth);
                Assert.False(arrow.IsHitTestVisible);
                Assert.False(text.IsHitTestVisible);
                Assert.True(BindingOperations.IsDataBound(toggle,ToggleButton.IsCheckedProperty));
            }
        });
    }

    // Exercise the real XAML bindings rather than only the viewmodel setters.
    // Attach to a hidden HWND and drain the dispatcher so WPF actually
    // activates the inherited DataContext and selector bindings.
    [Theory]
    [InlineData("Shortcut")]
    [InlineData("Description")]
    [InlineData("Path")]
    [InlineData("WorkingDirectory")]
    [InlineData("ArgumentsFormat")]
    [InlineData("RunAsAdministrator")]
    [InlineData("HideConsoleWindow")]
    [InlineData("WindowPlacement")]
    [InlineData("MonitorDevice")]
    [InlineData("MoveExistingWindow")]
    [InlineData("IconMode")]
    [InlineData("CustomIconPath")]
    public void EveryCommandEditorBindingUpdatesAndPersistsTheCorrectField(string field)
    {
        FlowHostFixture.Sta(()=>
        {
            var original=new Command{Shortcut="original",Description="Original",Path="https://example.com",
                WindowPlacement=PlacementMode.SpecificMonitor,MonitorDevice="saved-display",
                IconMode=CommandIconMode.Custom,CustomIconPath="missing-fixture.png"};
            using var f=new FlowHostFixture(original);
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            vm.DisplayProvider=()=>new[]{new DisplayChoice("fixture-display","Fixture display")};
            vm.RefreshDisplays();
            using var visual = new SettingsVisualHost(panel);
            var model=Assert.Single(vm.Commands!);
            vm.SelectedCommand=model;
            visual.Synchronize();
            object changed=field switch
            {
                "Shortcut"=>"renamed","Description"=>"Edited 😀",
                "Path"=>"https://example.org/a","WorkingDirectory"=>f.Folder.FullName,
                "ArgumentsFormat"=>"{0}","RunAsAdministrator"=>true,"HideConsoleWindow"=>true,
                "WindowPlacement"=>PlacementMode.FlowLauncher,"MonitorDevice"=>"fixture-display",
                "MoveExistingWindow"=>true,"IconMode"=>CommandIconMode.Default,
                "CustomIconPath"=>"another-missing.png",
                _=>throw new ArgumentOutOfRangeException(nameof(field))
            };
            var (element,property)=Editor(panel,field);
            var binding=BindingOperations.GetBindingExpression(element,property);
            Assert.NotNull(binding);
            Assert.Equal(BindingStatus.Active,binding!.Status);
            Assert.Same(vm,binding.DataItem);
            Assert.Equal(BindingMode.TwoWay,binding.ParentBinding.Mode);
            Assert.Equal(UpdateSourceTrigger.PropertyChanged,binding.ParentBinding.UpdateSourceTrigger);
            binding.UpdateTarget();
            visual.Synchronize();
            var reflected=typeof(Command).GetProperty(field)!;
            Assert.Equal(reflected.GetValue(model.GetCommand()),element.GetValue(property));
            // Select the real item, as a user would, instead of setting a value
            // that the Selector might not yet be able to resolve to an item.
            if(element is ComboBox combo && property==Selector.SelectedValueProperty)
            {
                var item=Assert.Single(combo.Items.Cast<object>(),candidate=>
                    Equals(candidate.GetType().GetProperty(combo.SelectedValuePath)?.GetValue(candidate),changed));
                combo.SetCurrentValue(Selector.SelectedItemProperty,item);
            }
            else element.SetCurrentValue(property,changed);
            visual.Synchronize();
            binding.UpdateSource();
            visual.Synchronize();
            Assert.Equal(changed,element.GetValue(property));
            Assert.True(BindingOperations.IsDataBound(element,property));
            Assert.Equal(changed,reflected.GetValue(model.GetCommand()));
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(model.IsDirty);
            Assert.NotEqual(changed,reflected.GetValue(Assert.Single(f.Host.Settings.Commands)));
            vm.SaveChanges();
            Assert.Equal(changed,reflected.GetValue(Assert.Single(f.Host.Settings.Commands)));
            Assert.True(SettingsMigration.VerifySaved(Path.Combine(f.Folder.FullName,"Settings.json"),
                new[]{model.GetCommand()}));
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    [Fact]
    public void RoutedAddSaveAndDeleteEventsUseTheActualSettingsPanelHandlers()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(new Command{Shortcut="a",Path="https://example.com",IconMode=CommandIconMode.Default});
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            using var visual = new SettingsVisualHost(panel);
            Button ButtonFor(string content)=>Assert.Single(Descendants(panel).OfType<Button>(),b=>Equals(b.Content,content));
            void Click(string content)
            {
                var button=ButtonFor(content);
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,button));
                visual.Synchronize();
            }
            Click("Add");
            Assert.Equal(2,vm.Commands!.Count);
            var added=vm.SelectedCommand!;
            added.Shortcut="b";added.Path="https://example.org";added.IconMode=CommandIconMode.Default;
            Click("Save");
            Assert.Equal(1,f.Host.SaveCalls);
            Assert.Equal(new[]{"a","b"},f.Host.Settings.Commands.Select(c=>c.Shortcut));
            Assert.False(vm.HasUnsavedChanges);
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            Assert.True(BindingOperations.IsDataBound(list,Selector.SelectedItemProperty));
            list.SetCurrentValue(Selector.SelectedItemProperty,added);
            visual.Synchronize();
            Assert.Same(added,list.SelectedItem);
            Assert.Same(added,vm.SelectedCommand);
            Click("Delete");
            Assert.Equal("a",Assert.Single(vm.Commands).Shortcut);
            Assert.True(vm.HasUnsavedChanges);
            Click("Save");
            Assert.Equal(2,f.Host.SaveCalls);
            Assert.Equal("a",Assert.Single(f.Host.Settings.Commands).Shortcut);
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    [Fact]
    public void RepeatedSelectionAndRefreshKeepListAndEditorBoundToSameDraft()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(
                new Command{Shortcut="a",Path="https://example.com",IconMode=CommandIconMode.Default},
                new Command{Shortcut="b",Path="https://example.org",IconMode=CommandIconMode.Default});
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            using var visual=new SettingsVisualHost(panel);
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            var first=vm.Commands![0];var second=vm.Commands[1];
            var (editor,property)=Editor(panel,"Description");
            foreach(var model in new[]{first,second,first})
            {
                list.SetCurrentValue(Selector.SelectedItemProperty,model);
                visual.Synchronize();
                Assert.Same(model,vm.SelectedCommand);
                var binding=BindingOperations.GetBindingExpression(editor,property)!;
                Assert.Equal(BindingStatus.Active,binding.Status);
                var changed=model.Shortcut+" edited";
                editor.SetCurrentValue(property,changed);
                binding.UpdateSource();
                visual.Synchronize();
                Assert.Equal(changed,model.Description);
                Assert.True(BindingOperations.IsDataBound(list,Selector.SelectedItemProperty));
            }
            vm.DisplayProvider=()=>new[]{new DisplayChoice("fixture-refresh","Refreshed display")};
            var refresh=Assert.Single(Descendants(panel).OfType<Button>(),b=>Equals(b.Content,"Refresh"));
            refresh.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,refresh));
            visual.Synchronize();
            Assert.Contains(vm.Displays,d=>d.Id=="fixture-refresh");
            Assert.Same(first,vm.SelectedCommand);
            Assert.Equal("a edited",first.Description);
            Assert.Equal("b edited",second.Description);
            vm.SaveChanges();
            Assert.Equal(new[]{"a edited","b edited"},f.Host.Settings.Commands.Select(c=>c.Description));
        });
    }

    // d737b66: generated InitializeComponent's already-loaded branch.
    // Reinitialization must not duplicate the real XAML click handlers.
    [Fact]
    public void RepeatedXamlInitializationRetainsControlsAndRegistersHandlersOnlyOnce()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(new Command{Shortcut="a",Path="https://example.com",IconMode=CommandIconMode.Default});
            var panel=Assert.IsType<RunnerSettings>(f.Runner.CreateSettingPanel());
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
            using var visual=new SettingsVisualHost(panel);
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            var add=Assert.Single(Descendants(panel).OfType<Button>(),b=>Equals(b.Content,"Add"));
            panel.InitializeComponent();
            panel.InitializeComponent();
            visual.Synchronize();
            Assert.Same(list,panel.FindName("LbxCommands"));
            Assert.Same(add,Assert.Single(Descendants(panel).OfType<Button>(),b=>Equals(b.Content,"Add")));
            add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,add));
            visual.Synchronize();
            Assert.Equal(2,vm.Commands!.Count);
            Assert.True(vm.HasUnsavedChanges);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }
}
