using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.Infrastructure;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Xunit;

namespace RunnerReborn.Tests;

public class SettingsPanelTests
{
    private static Command Cmd(string alias="t")=>new(){Shortcut=alias,Path="https://example.com",IconMode=CommandIconMode.Default};
    private static RunnerSettings Panel(FlowHostFixture fixture,out RunnerSettingsViewModel vm)
    {
        var panel=Assert.IsType<RunnerSettings>(fixture.Runner.CreateSettingPanel());
        vm=Assert.IsType<RunnerSettingsViewModel>(panel.DataContext);
        panel.Notify=(_,_)=>throw new InvalidOperationException("Unexpected modal notification");
        return panel;
    }

    [Fact] public void BrowseExecutableAndDirectoryRespectCancellationAndSelection()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            string file=f.FileTarget("tool.exe");
            panel.ChooseFile=dialog=>{Assert.False(dialog.DereferenceLinks);return file;};
            panel.ChooseFolder=()=>f.Folder.FullName;
            panel.btnBrowsePath_Click(panel,new RoutedEventArgs());
            panel.btnBrowseWorkDir_Click(panel,new RoutedEventArgs());
            var c=Assert.Single(vm.Commands!);
            Assert.Equal("https://example.com",c.Path);
            Assert.Equal("",c.WorkingDirectory);
            vm.SelectedCommand=c;
            panel.btnBrowsePath_Click(panel,new RoutedEventArgs());
            panel.btnBrowseWorkDir_Click(panel,new RoutedEventArgs());
            Assert.Equal(file,c.Path);
            Assert.Equal(f.Folder.FullName,c.WorkingDirectory);
            panel.ChooseFile=_=>null;
            panel.ChooseFolder=()=>null;
            panel.btnBrowsePath_Click(panel,new RoutedEventArgs());
            panel.btnBrowseWorkDir_Click(panel,new RoutedEventArgs());
            Assert.Equal(file,c.Path);
            Assert.Equal(f.Folder.FullName,c.WorkingDirectory);
        });
    }

    [Fact] public void UnrepresentableSelectedPathsLeaveFieldsIntactAndReportErrors()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var c=Assert.Single(vm.Commands!);
            vm.SelectedCommand=c;
            var errors=new List<string>();
            panel.Notify=(_,title)=>errors.Add(title);
            const string invalid=@"\\?\UNC\server\share\%TEMP%\folder.\tool.exe";
            panel.ChooseFile=_=>invalid;
            panel.ChooseFolder=()=>invalid;
            panel.btnBrowsePath_Click(panel,new RoutedEventArgs());
            panel.btnBrowseWorkDir_Click(panel,new RoutedEventArgs());
            Assert.Equal(new[]{"Path selection failed","Working directory selection failed"},errors);
            Assert.Equal("https://example.com",c.Path);
            Assert.Equal("",c.WorkingDirectory);
        });
    }

    [Fact] public void IconPickerImportsOwnedPngAndDoesNotReplaceItOnFailure()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var c=Assert.Single(vm.Commands!);
            vm.SelectedCommand=c;
            c.IconMode=CommandIconMode.Custom;
            string image=Path.Combine(f.Folder.FullName,"fixture.png");
            var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,255,255},4);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var output=File.Create(image)) encoder.Save(output);
            panel.ChooseFile=dialog=>{Assert.Contains("*.png;*.ico;*.exe",dialog.Filter);return image;};
            panel.BrowseIcon_Click(panel,new RoutedEventArgs());
            string stored=c.CustomIconPath;
            Assert.NotEmpty(stored);
            Assert.NotNull(CommandIconService.ResolveCustom(stored));
            panel.ChooseFile=_=>null;
            panel.BrowseIcon_Click(panel,new RoutedEventArgs());
            Assert.Equal(stored,c.CustomIconPath);
            panel.ChooseFile=_=>Path.Combine(f.Folder.FullName,"missing.png");
            var notices=new List<string>();
            panel.Notify=(_,title)=>notices.Add(title);
            panel.BrowseIcon_Click(panel,new RoutedEventArgs());
            Assert.Equal("Icon import failed",Assert.Single(notices));
            Assert.Equal(stored,c.CustomIconPath);
        });
    }

    [Fact] public void ImportDialogUsesLegacyLocationReportsResultsAndHandlesMalformedFile()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            // Put the legacy sibling in an isolated profile root, not in real Flow settings.
            var profile=Directory.CreateDirectory(Path.Combine(f.Folder.FullName,"profiles"));
            var current=Directory.CreateDirectory(Path.Combine(profile.FullName,"Reborn"));
            var legacy=Directory.CreateDirectory(Path.Combine(profile.FullName,"Wox.Plugin.Runner"));
            string path=Path.Combine(legacy.FullName,"Settings.json");
            File.WriteAllText(path,"""[{"Shortcut":"d","Path":"taskmgr.exe"}]""");
            typeof(Flow.Launcher.Plugin.PluginMetadata).GetProperty(nameof(Flow.Launcher.Plugin.PluginMetadata.PluginSettingsDirectoryPath))!.SetValue(f.Context.CurrentPluginMetadata,current.FullName);
            var panel=Panel(f,out var vm);
            var notices=new List<(string Message,string Title)>();
            panel.Notify=(message,title)=>notices.Add((message,title));
            panel.ChooseFile=dialog=>
            {
                Assert.Equal(legacy.FullName,dialog.InitialDirectory);
                Assert.Equal("Settings.json",dialog.FileName);
                return null;
            };
            panel.Import_Click(panel,new RoutedEventArgs());
            Assert.Single(vm.Commands!);
            Assert.Empty(notices);
            panel.ChooseFile=_=>path;
            panel.Import_Click(panel,new RoutedEventArgs());
            Assert.Equal(2,vm.Commands!.Count);
            Assert.Contains("Imported 1 commands",Assert.Single(notices).Message);
            File.WriteAllText(path,"{broken");
            panel.Import_Click(panel,new RoutedEventArgs());
            Assert.Equal("Import failed",notices[1].Title);
            Assert.Equal(2,vm.Commands.Count);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnloadPromptsOnlyForDirtySettingsAndSavesOrDiscards(bool save)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            int prompts=0;
            panel.ConfirmUnsavedSave=()=>{prompts++;return save;};
            panel.RunnerSettings_Unloaded(panel,new RoutedEventArgs());
            Assert.Equal(0,prompts);
            Assert.Single(vm.Commands!).Description="Changed";
            panel.RunnerSettings_Unloaded(panel,new RoutedEventArgs());
            Assert.Equal(1,prompts);
            Assert.Equal(save?1:0,f.Host.SaveCalls);
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal(save?"Changed":"",Assert.Single(f.Host.Settings.Commands).Description);
        });
    }

    [Fact] public void ButtonHandlersAddDeleteRefreshAndSave()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            using var visual = new SettingsVisualHost(panel);
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            panel.BntDelete(panel,new RoutedEventArgs());
            Assert.Single(vm.Commands!);
            panel.btnAdd_Click(panel,new RoutedEventArgs());
            visual.Synchronize();
            Assert.Equal(2,vm.Commands!.Count);
            var selected=vm.SelectedCommand!;
            Assert.Same(selected,list.SelectedItem);
            Assert.True(System.Windows.Data.BindingOperations.IsDataBound(list,ListBox.SelectedItemProperty));
            panel.BntDelete(panel,new RoutedEventArgs());
            Assert.Single(vm.Commands);
            Assert.Null(vm.SelectedCommand);
            vm.DisplayProvider=()=>new[]{new DisplayChoice("fixture","Test display")};
            panel.RefreshDisplays_Click(panel,new RoutedEventArgs());
            Assert.Contains(vm.Displays,d=>d.Id=="fixture");
            Assert.Single(vm.Commands).Description="saved";
            panel.btnSaveChanges_Click(panel,new RoutedEventArgs());
            Assert.Equal("saved",Assert.Single(f.Host.Settings.Commands).Description);
        });
    }

    [Fact] public void DisplayEnumerationFailureRetainsLastSuccessfulChoices()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var vm=new RunnerSettingsViewModel(f.Context);
            vm.DisplayProvider=()=>new[]{new DisplayChoice("native","Native monitor")};
            vm.LoadCommands();
            var before=vm.Displays;
            vm.DisplayProvider=()=>throw new InvalidOperationException("display failure");
            vm.RefreshDisplays();
            Assert.Same(before,vm.Displays);
            Assert.Contains(f.Host.Warnings,w=>w.Contains("display failure"));
        });
    }

    [Fact] public void DragRequiresValidSourceButtonAndThresholdAndCanOnlyBeginOnce()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            var child=new Border();
            var item=new ListBoxItem{DataContext=entry,Content=child};
            // A direct container is a valid source even before layout.
            var moves=new List<CommandViewModel>();
            panel.BeginDrag(null,()=>throw new InvalidOperationException("No source position"));
            panel.MoveDrag(true,()=>throw new InvalidOperationException("No active drag"),moves.Add);
            panel.BeginDrag(item,()=>new Point(0,0));
            panel.MoveDrag(true,()=>new Point(0,0),moves.Add);
            Assert.Empty(moves);
            panel.MoveDrag(false,()=>throw new InvalidOperationException("Released button"),moves.Add);
            panel.MoveDrag(true,()=>throw new InvalidOperationException("No active drag"),moves.Add);
            panel.BeginDrag(item,()=>new Point(0,0));
            panel.MoveDrag(true,()=>new Point(SystemParameters.MinimumHorizontalDragDistance+1,0),moves.Add);
            Assert.Same(entry,Assert.Single(moves));
            panel.MoveDrag(true,()=>throw new InvalidOperationException("Drag already consumed"),moves.Add);
        });
    }

    [Fact] public void ReorderRejectsForeignRemovedAndSameItemWithoutChangingSelection()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"),Cmd("c"));
            var panel=Panel(f,out var vm);
            var a=vm.Commands![0];var b=vm.Commands[1];var c=vm.Commands[2];
            vm.SelectedCommand=a;
            var foreign=new CommandViewModel(Cmd("foreign"));
            Assert.False(panel.TryReorderCommand(null,b));
            Assert.False(panel.TryReorderCommand(a,null));
            Assert.False(panel.TryReorderCommand(foreign,b));
            Assert.False(panel.TryReorderCommand(a,foreign));
            Assert.False(panel.TryReorderCommand(a,a));
            Assert.Same(a,vm.SelectedCommand);
            Assert.True(panel.TryReorderCommand(a,c));
            Assert.Equal(new[]{"b","c","a"},vm.Commands.Select(v=>v.Shortcut));
            Assert.Same(a,vm.SelectedCommand);
            Assert.True(vm.HasUnsavedChanges);
            vm.Delete(b);
            Assert.False(panel.TryReorderCommand(b,a));
        });
    }

    [Fact] public void FindAncestorTraversesVisualAndContentTrees()
    {
        FlowHostFixture.Sta(()=>
        {
            var border=new Border();
            var child=new TextBlock();
            border.Child=child;
            Assert.Same(border,RunnerSettings.FindAncestor<Border>(child));
            Assert.Same(child,RunnerSettings.FindAncestor<TextBlock>(child));
            Assert.Null(RunnerSettings.FindAncestor<ListBoxItem>(child));
            Assert.Null(RunnerSettings.FindAncestor<Border>(null));
            var span=new Span();
            var run=new Run("fixture");
            span.Inlines.Add(run);
            Assert.Same(span,RunnerSettings.FindAncestor<Span>(run));
        });
    }

    [Theory]
    [InlineData("path","Path selection failed")]
    [InlineData("directory","Working directory selection failed")]
    [InlineData("icon","Icon import failed")]
    [InlineData("import","Import failed")]
    public void DialogFailureIsReportedWithoutChangingConfiguration(string kind,string title)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            vm.SelectedCommand=entry;
            var notices=new List<(string Message,string Title)>();
            panel.Notify=(message,heading)=>notices.Add((message,heading));
            panel.ChooseFile=_=>throw new IOException("fixture dialog failure");
            panel.ChooseFolder=()=>throw new IOException("fixture dialog failure");
            var args=new RoutedEventArgs();
            switch(kind)
            {
                case "path":panel.btnBrowsePath_Click(panel,args);break;
                case "directory":panel.btnBrowseWorkDir_Click(panel,args);break;
                case "icon":panel.BrowseIcon_Click(panel,args);break;
                case "import":panel.Import_Click(panel,args);break;
            }
            Assert.Equal(("fixture dialog failure",title),Assert.Single(notices));
            Assert.Same(entry,Assert.Single(vm.Commands!));
            Assert.Equal("https://example.com",entry.Path);
            Assert.Equal("",entry.WorkingDirectory);
            Assert.Equal("",entry.CustomIconPath);
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Fact] public void ModalSelectionDoesNotOverwriteAnotherCommand()
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var panel=Panel(f,out var vm);
            var first=vm.Commands![0];
            var second=vm.Commands[1];
            vm.SelectedCommand=first;
            panel.ChooseFile=_=>
            {
                vm.SelectedCommand=second;
                return f.FileTarget("new.exe");
            };
            panel.btnBrowsePath_Click(panel,new RoutedEventArgs());
            Assert.Equal("https://example.com",first.Path);
            Assert.Equal("https://example.com",second.Path);
            Assert.Same(second,vm.SelectedCommand);
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    [Theory]
    [InlineData("path")]
    [InlineData("directory")]
    [InlineData("icon")]
    public void SelectionDialogsDoNotOpenWhenNoCommandSelected(string kind)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            vm.SelectedCommand=null;
            panel.ChooseFile=_=>throw new InvalidOperationException("No file dialog expected");
            panel.ChooseFolder=()=>throw new InvalidOperationException("No folder dialog expected");
            var args=new RoutedEventArgs();
            if(kind=="path")panel.btnBrowsePath_Click(panel,args);
            else if(kind=="directory")panel.btnBrowseWorkDir_Click(panel,args);
            else panel.BrowseIcon_Click(panel,args);
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal("https://example.com",Assert.Single(vm.Commands!).Path);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData("path",false)]
    [InlineData("path",true)]
    [InlineData("directory",false)]
    [InlineData("directory",true)]
    [InlineData("icon",false)]
    [InlineData("icon",true)]
    public void DialogResultCannotWriteIntoRemovedOrReplacedCommand(string kind,bool replace)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var old=Assert.Single(vm.Commands!);
            vm.SelectedCommand=old;
            string Choose()
            {
                if(replace)vm.DiscardChanges();
                else vm.Delete(old);
                // A stale WPF notification cannot restore a removed draft.
                vm.SelectedCommand=old;
                Assert.Null(vm.SelectedCommand);
                return f.Folder.FullName;
            }
            panel.ChooseFile=_=>Choose();
            panel.ChooseFolder=Choose;
            var args=new RoutedEventArgs();
            if(kind=="path")panel.btnBrowsePath_Click(panel,args);
            else if(kind=="directory")panel.btnBrowseWorkDir_Click(panel,args);
            else panel.BrowseIcon_Click(panel,args);
            Assert.Equal("https://example.com",old.Path);
            Assert.Equal("",old.WorkingDirectory);
            Assert.Equal("",old.CustomIconPath);
            Assert.False(old.IsDirty);
            if(replace) Assert.NotSame(old,Assert.Single(vm.Commands!));
            else Assert.Empty(vm.Commands!);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData("horizontal",-1,0)]
    [InlineData("horizontal",-1,1)]
    [InlineData("horizontal",1,0)]
    [InlineData("horizontal",1,1)]
    [InlineData("vertical",-1,0)]
    [InlineData("vertical",-1,1)]
    [InlineData("vertical",1,0)]
    [InlineData("vertical",1,1)]
    [InlineData("diagonal",-1,0)]
    [InlineData("diagonal",-1,1)]
    [InlineData("diagonal",1,0)]
    [InlineData("diagonal",1,1)]
    public void DragThresholdUsesBothAxesAndIsStrictlyGreaterThanSystemMinimum(string axis,int sign,int over)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            var container=new ListBoxItem{DataContext=entry};
            var dragged=new List<CommandViewModel>();
            panel.BeginDrag(container,()=>new Point(0,0));
            double x=axis=="vertical"?0:sign*(SystemParameters.MinimumHorizontalDragDistance+over);
            double y=axis=="horizontal"?0:sign*(SystemParameters.MinimumVerticalDragDistance+over);
            panel.MoveDrag(true,()=>new Point(x,y),dragged.Add);
            if(over==0)
            {
                Assert.Empty(dragged);
                panel.MoveDrag(true,()=>new Point(SystemParameters.MinimumHorizontalDragDistance+1,0),dragged.Add);
            }
            Assert.Same(entry,Assert.Single(dragged));
            panel.MoveDrag(true,()=>throw new InvalidOperationException("Consumed drag"),dragged.Add);
        });
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("removed")]
    [InlineData("replaced")]
    [InlineData("reloaded")]
    public void DragSourceMustStillBelongToCurrentDraftCollection(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            var source=mode=="foreign"?new CommandViewModel(Cmd("foreign")):entry;
            var container=new ListBoxItem{DataContext=source};
            int reads=0;
            panel.BeginDrag(container,()=>{reads++;return new Point(0,0);});
            if(mode=="removed")vm.Delete(entry);
            if(mode=="replaced")vm.Commands![0]=new CommandViewModel(Cmd("replacement"));
            if(mode=="reloaded")vm.LoadCommands();
            panel.MoveDrag(true,()=>throw new InvalidOperationException("Stale source must not read coordinates"),
                _=>throw new InvalidOperationException("Stale source must not start a drag"));
            Assert.Equal(mode=="foreign"?0:1,reads);
        });
    }

    [Theory]
    [InlineData("wrong-format")]
    [InlineData("null-data")]
    [InlineData("foreign-data")]
    [InlineData("removed-data")]
    [InlineData("no-target")]
    [InlineData("same-target")]
    [InlineData("foreign-target")]
    [InlineData("removed-target")]
    [InlineData("valid-target")]
    public void DropValidatesTypedPayloadBeforeResolvingContainerOrMutatingOrder(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"),Cmd("c"));
            var panel=Panel(f,out var vm);
            var a=vm.Commands![0];var b=vm.Commands[1];var c=vm.Commands[2];
            vm.SelectedCommand=b;
            var foreign=new CommandViewModel(Cmd("foreign"));
            var data=new System.Windows.DataObject();
            if(mode=="wrong-format")data.SetData(typeof(string),"unrelated");
            else data.SetData(typeof(CommandViewModel),mode=="null-data"?(object)"wrong-type":
                mode=="foreign-data"?foreign:a);
            if(mode=="removed-data")vm.Commands.Remove(a);
            if(mode=="removed-target")vm.Commands.Remove(c);
            var before=vm.Commands.ToArray();
            var container=new ListBoxItem{DataContext=c};
            int resolves=0;
            bool accepted=panel.TryDrop(data,mode=="no-target"?null:container,item=>
            {
                resolves++;
                Assert.Same(container,item);
                return mode=="same-target"?a:mode=="foreign-target"?foreign:c;
            });
            bool valid=mode=="valid-target";
            Assert.Equal(valid,accepted);
            Assert.Equal(mode is "wrong-format" or "null-data" or "foreign-data" or "removed-data" or "no-target"?0:1,resolves);
            Assert.Equal(valid?new[]{b,c,a}:before,vm.Commands);
            Assert.Same(valid?a:b,vm.SelectedCommand);
        });
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("malformed-template")]
    [InlineData("write-failure")]
    [InlineData("unconfirmed")]
    public void ClosingSettingsAfterFailedSavePreservesDraftAndPriorConfiguration(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            entry.Description="Unsaved";
            if(mode=="invalid")entry.Shortcut="";
            if(mode=="malformed-template")entry.ArgumentsFormat="{0";
            f.Host.FailSave=mode=="write-failure";
            if(mode=="unconfirmed")f.Host.TransformSavedPayload=_=>"{}";
            panel.ConfirmUnsavedSave=()=>true;
            panel.RunnerSettings_Unloaded(panel,new RoutedEventArgs());
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(entry.IsDirty);
            Assert.Same(entry,Assert.Single(vm.Commands));
            Assert.Equal("Unsaved",entry.Description);
            Assert.Equal("",Assert.Single(f.Host.Settings.Commands).Description);
            Assert.Equal("t",Assert.Single(f.Runner.Query(FlowHostFixture.QueryFor("t"))).Title);
            Assert.Equal(mode is "invalid" or "malformed-template"?0:1,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData("path",false)]
    [InlineData("path",true)]
    [InlineData("directory",false)]
    [InlineData("directory",true)]
    [InlineData("icon",false)]
    [InlineData("icon",true)]
    [InlineData("import",false)]
    [InlineData("import",true)]
    public void FailedDialogAndNotificationLeaveCurrentDraftUnchanged(string operation,bool notificationThrows)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            vm.SelectedCommand=entry;
            entry.Description="Unsaved draft";
            var notices=new List<(string Message,string Title)>();
            panel.ChooseFile=_=>throw new IOException("fixture dialog failed");
            panel.ChooseFolder=()=>throw new IOException("fixture dialog failed");
            panel.Notify=(message,title)=>
            {
                notices.Add((message,title));
                if(notificationThrows)throw new IOException("fixture notification failed");
            };
            var args=new RoutedEventArgs();
            switch(operation)
            {
                case "path":panel.btnBrowsePath_Click(panel,args);break;
                case "directory":panel.btnBrowseWorkDir_Click(panel,args);break;
                case "icon":panel.BrowseIcon_Click(panel,args);break;
                case "import":panel.Import_Click(panel,args);break;
            }
            var notice=Assert.Single(notices);
            Assert.Contains("fixture dialog failed",notice.Message);
            Assert.Equal(operation switch
            {
                "path"=>"Path selection failed",
                "directory"=>"Working directory selection failed",
                "icon"=>"Icon import failed",
                _=>"Import failed"
            },notice.Title);
            Assert.Same(entry,Assert.Single(vm.Commands!));
            Assert.Same(entry,vm.SelectedCommand);
            Assert.Equal("https://example.com",entry.Path);
            Assert.Equal("",entry.WorkingDirectory);
            Assert.Equal("",entry.CustomIconPath);
            Assert.Equal("Unsaved draft",entry.Description);
            Assert.True(entry.IsDirty);
            Assert.True(vm.HasUnsavedChanges);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ImportSuccessIsNotReportedAsFailureWhenNotificationThrows(bool notificationThrows)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            vm.SelectedCommand=entry;
            string file=Path.Combine(f.Folder.FullName,"import.json");
            File.WriteAllText(file,"[{\"Shortcut\":\"new\",\"Path\":\"https://example.org\"}]");
            var notices=new List<(string Message,string Title)>();
            panel.ChooseFile=_=>file;
            panel.Notify=(message,title)=>
            {
                notices.Add((message,title));
                if(notificationThrows)throw new IOException("fixture notification failed");
            };
            panel.Import_Click(panel,new RoutedEventArgs());
            var notice=Assert.Single(notices);
            Assert.Equal("Plugin Runner Reborn",notice.Title);
            Assert.Contains("Imported 1 commands",notice.Message);
            Assert.Equal(new[]{"t","new"},vm.Commands!.Select(c=>c.Shortcut));
            Assert.Same(entry,vm.SelectedCommand);
            Assert.True(vm.HasUnsavedChanges);
            Assert.Equal("t",Assert.Single(f.Host.Settings.Commands).Shortcut);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void FailedCloseConfirmationRetainsDraftAndAllowsLaterExplicitDecision(bool notificationThrows,bool retrySave)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var entry=Assert.Single(vm.Commands!);
            entry.Description="Unsaved";
            var notices=new List<(string Message,string Title)>();
            panel.ConfirmUnsavedSave=()=>throw new IOException("fixture prompt failed");
            panel.Notify=(message,title)=>
            {
                notices.Add((message,title));
                if(notificationThrows)throw new IOException("fixture notification failed");
            };
            panel.RunnerSettings_Unloaded(panel,new RoutedEventArgs());
            var notice=Assert.Single(notices);
            Assert.Equal("Unsaved changes",notice.Title);
            Assert.Contains("fixture prompt failed",notice.Message);
            Assert.Same(entry,Assert.Single(vm.Commands!));
            Assert.True(vm.HasUnsavedChanges);
            Assert.True(entry.IsDirty);
            Assert.Equal("Unsaved",entry.Description);
            Assert.Equal("",Assert.Single(f.Host.Settings.Commands).Description);
            Assert.Equal(0,f.Host.SaveCalls);
            panel.ConfirmUnsavedSave=()=>retrySave;
            panel.RunnerSettings_Unloaded(panel,new RoutedEventArgs());
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal(retrySave?1:0,f.Host.SaveCalls);
            Assert.Equal(retrySave?"Unsaved":"",Assert.Single(f.Host.Settings.Commands).Description);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void FileDialogAdapterReturnsOnlyAcceptedSelection(bool? accepted)
    {
        FlowHostFixture.Sta(()=>
        {
            var dialog=new Microsoft.Win32.OpenFileDialog{FileName="fixture.exe"};
            int calls=0;
            Assert.Equal(accepted==true?"fixture.exe":null,RunnerSettings.SelectFileCore(dialog,d=>
            {
                calls++;
                Assert.Same(dialog,d);
                return accepted;
            }));
            Assert.Equal(1,calls);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FolderDialogAdapterReturnsOnlyAcceptedDirectory(bool accepted)
    {
        FlowHostFixture.Sta(()=>
        {
            var folder=Directory.CreateTempSubdirectory("reborn-folder-dialog-");
            try
            {
                int calls=0;
                Assert.Equal(accepted?folder.FullName:null,RunnerSettings.SelectFolderCore(dialog=>
                {
                    calls++;
                    Assert.Equal("Select working directory",dialog.Description);
                    dialog.SelectedPath=folder.FullName;
                    return accepted?System.Windows.Forms.DialogResult.OK:System.Windows.Forms.DialogResult.Cancel;
                }));
                Assert.Equal(1,calls);
            }
            finally {folder.Delete(true);}
        });
    }

    [Fact]
    public void LogicalOnlyContentCanFindContainerBeforeTemplateCreatesVisualParent()
    {
        FlowHostFixture.Sta(()=>
        {
            var content=new TextBlock();
            var container=new ContentControl{Content=content};
            Assert.Same(container,RunnerSettings.FindAncestor<ContentControl>(content));
            Assert.Null(RunnerSettings.FindAncestor<ListBoxItem>(new DependencyObject()));
        });
    }

    private static Exception DragFailure(string mode) => mode switch
    {
        "argument"=>new ArgumentException("fixture"),
        "invalid"=>new InvalidOperationException("fixture"),
        "unsupported"=>new NotSupportedException("fixture"),
        "com"=>new System.Runtime.InteropServices.COMException("fixture"),
        "security"=>new System.Security.SecurityException("fixture"),
        _=>throw new ArgumentOutOfRangeException(nameof(mode))
    };

    [Theory]
    [InlineData("argument",0)]
    [InlineData("invalid",0)]
    [InlineData("unsupported",0)]
    [InlineData("com",0)]
    [InlineData("security",0)]
    [InlineData("argument",1)]
    [InlineData("invalid",1)]
    [InlineData("unsupported",1)]
    [InlineData("com",1)]
    [InlineData("security",1)]
    [InlineData("argument",2)]
    [InlineData("invalid",2)]
    [InlineData("unsupported",2)]
    [InlineData("com",2)]
    [InlineData("security",2)]
    public void FailedExternalDropProviderCannotMutateSettingsOrSelection(string kind,int stage)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var panel=Panel(f,out var vm);
            var before=vm.Commands!.ToArray();
            vm.SelectedCommand=before[0];
            int calls=0;
            Assert.False(panel.TryDropCore(
                ()=>{if(calls++==stage)throw DragFailure(kind);return true;},
                ()=>{if(calls++==stage)throw DragFailure(kind);return before[0];},
                new ListBoxItem{DataContext=before[1]},
                _=>{if(calls++==stage)throw DragFailure(kind);return before[1];}));
            Assert.Equal(stage+1,calls);
            Assert.Equal(before,vm.Commands);
            Assert.Same(before[0],vm.SelectedCommand);
            Assert.False(vm.HasUnsavedChanges);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    [Theory]
    [InlineData("argument","begin")]
    [InlineData("invalid","begin")]
    [InlineData("com","begin")]
    [InlineData("argument","position")]
    [InlineData("invalid","position")]
    [InlineData("com","position")]
    [InlineData("argument","drag")]
    [InlineData("invalid","drag")]
    [InlineData("com","drag")]
    public void FailedDragStageResetsGestureAndAllowsNextValidDrag(string kind,string stage)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var command=Assert.Single(vm.Commands!);
            var item=new ListBoxItem{DataContext=command};
            var notices=new List<string>();
            panel.Notify=(message,title)=>{Assert.Equal("Drag unavailable",title);notices.Add(message);};
            var moves=new List<CommandViewModel>();
            panel.BeginDrag(item,()=>new Point(0,0)); // existing gesture cannot survive a failed new one
            if(stage=="begin") panel.BeginDrag(item,()=>throw DragFailure(kind));
            else panel.MoveDrag(true,()=>stage=="position"?throw DragFailure(kind):
                new Point(SystemParameters.MinimumHorizontalDragDistance+1,0),
                _=>throw DragFailure(kind));
            Assert.Equal("fixture",Assert.Single(notices));
            panel.MoveDrag(true,()=>new Point(100,100),moves.Add);
            Assert.Empty(moves);
            panel.BeginDrag(item,()=>new Point(0,0));
            panel.MoveDrag(true,()=>new Point(SystemParameters.MinimumHorizontalDragDistance+1,0),moves.Add);
            Assert.Same(command,Assert.Single(moves));
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    // d737b66: exercise the default folder-selection adapter (line 39)
    // through the actual editor handler, substituting only the modal OS boundary.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BrowseWorkingDirectoryUsesDefaultFolderAdapterWithoutOpeningModalDialog(bool accepted)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            var model=Assert.Single(vm.Commands!);
            vm.SelectedCommand=model;
            int calls=0;
            panel.ShowFolderDialog=dialog=>
            {
                calls++;
                Assert.Equal("Select working directory",dialog.Description);
                dialog.SelectedPath=f.Folder.FullName;
                return accepted?System.Windows.Forms.DialogResult.OK:System.Windows.Forms.DialogResult.Cancel;
            };
            panel.btnBrowseWorkDir_Click(panel,new RoutedEventArgs());
            Assert.Equal(1,calls);
            Assert.Equal(accepted?f.Folder.FullName:"",model.WorkingDirectory);
            Assert.Equal(accepted,vm.HasUnsavedChanges);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }

    // d737b66: actual WPF preview/move handlers, not merely BeginDrag/MoveDrag.
    [Theory]
    [InlineData("move")]
    [InlineData("release")]
    [InlineData("below-threshold")]
    [InlineData("right-button")]
    public void RoutedMouseEventsInvokeDragHandlersWithOwnedListContainer(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var panel=Panel(f,out var vm);
            using var visual=new SettingsVisualHost(panel);
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            var first=vm.Commands![0];
            list.ScrollIntoView(first);
            visual.Synchronize();
            var container=Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromItem(first));
            int reads=0;
            var point=new Point(0,0);
            panel.ReadDragPosition=_=>{reads++;return point;};
            panel.IsDragPressed=_=>mode!="release";
            var dragged=new List<CommandViewModel>();
            panel.StartNativeDrag=(source,command)=>
            {
                Assert.Same(list,source);
                dragged.Add(command);
            };
            var down=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
                mode=="right-button"?System.Windows.Input.MouseButton.Right:System.Windows.Input.MouseButton.Left)
            {RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent};
            // WPF re-raises the button-specific direct event at each element
            // along the actual tunneling route. Do not manually set Source
            // or raise an unrelated direct event on the list.
            container.RaiseEvent(down);
            Assert.Equal(mode=="right-button"?0:1,reads);
            point=mode=="below-threshold"?new Point(0,0):new Point(SystemParameters.MinimumHorizontalDragDistance+1,0);
            void Move()=>container.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0)
                {RoutedEvent=System.Windows.Input.Mouse.MouseMoveEvent});
            Move();
            Assert.Equal(mode=="right-button"?0:mode=="release"?1:2,reads);
            if(mode=="move")Assert.Same(first,Assert.Single(dragged));
            else Assert.Empty(dragged);
            if(mode=="move")
            {
                Move();
                Assert.Single(dragged);
            }
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    // WPF's DragEventArgs constructor is internal; use its actual framework
    // signature for a routed fixture, without starting an interactive OLE drag.
    [Theory]
    [InlineData("move")]
    [InlineData("copy-only")]
    [InlineData("link-only")]
    [InlineData("no-effects")]
    [InlineData("untyped")]
    [InlineData("foreign")]
    [InlineData("same-item")]
    public void RoutedDropUsesActualGeneratedContainerAndHonorsAllowedEffects(string mode)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var panel=Panel(f,out var vm);
            using var visual=new SettingsVisualHost(panel);
            var list=Assert.IsType<ListBox>(panel.FindName("LbxCommands"));
            var before=vm.Commands!.ToArray();
            var target=mode=="same-item"?before[0]:before[1];
            list.ScrollIntoView(target);
            visual.Synchronize();
            var container=Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromItem(target));
            var payload=mode=="foreign"?new CommandViewModel(Cmd("foreign")):before[0];
            var data=mode=="untyped"?new System.Windows.DataObject("unrelated"):
                new System.Windows.DataObject(typeof(CommandViewModel),payload);
            var allowed=mode switch
            {
                "copy-only"=>DragDropEffects.Copy,
                "link-only"=>DragDropEffects.Link,
                "no-effects"=>DragDropEffects.None,
                _=>DragDropEffects.Move
            };
            var ctor=typeof(DragEventArgs).GetConstructor(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,
                binder:null,new[]{typeof(System.Windows.IDataObject),typeof(DragDropKeyStates),typeof(DragDropEffects),
                    typeof(DependencyObject),typeof(Point)},modifiers:null);
            Assert.NotNull(ctor);
            var args=Assert.IsType<DragEventArgs>(ctor!.Invoke(new object[]{data,DragDropKeyStates.None,allowed,container,new Point(0,0)}));
            args.RoutedEvent=DragDrop.DropEvent;
            args.Source=container;
            container.RaiseEvent(args);
            visual.Synchronize();
            if(mode=="move")
            {
                Assert.True(args.Handled);
                Assert.Equal(DragDropEffects.Move,args.Effects);
                Assert.Equal(new[]{before[1],before[0]},vm.Commands);
                Assert.Same(before[0],vm.SelectedCommand);
                Assert.True(vm.HasUnsavedChanges);
                Assert.Equal(0,f.Host.SaveCalls);
            }
            else
            {
                Assert.True(args.Handled);
                Assert.Equal(DragDropEffects.None,args.Effects);
                Assert.Equal(before,vm.Commands);
                Assert.False(vm.HasUnsavedChanges);
            }
        });
    }

    [Fact]
    public void NonFrameworkContentElementTraversesItsCoreContentParent()
    {
        FlowHostFixture.Sta(()=>
        {
            var parent=new ListBoxItem();
            var child=new ContentElement();
            ContentOperations.SetParent(child,parent);
            try { Assert.Same(parent,RunnerSettings.FindAncestor<ListBoxItem>(child)); }
            finally { ContentOperations.SetParent(child,null); }
            Assert.Null(RunnerSettings.FindAncestor<ListBoxItem>(child));
        });
    }

    [Theory]
    [InlineData("begin")]
    [InlineData("position")]
    [InlineData("drag")]
    [InlineData("drop")]
    public void UnexpectedDragFailurePropagatesWithoutRetainingStaleGesture(string stage)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd("a"),Cmd("b"));
            var panel=Panel(f,out var vm);
            var before=vm.Commands!.ToArray();
            var item=new ListBoxItem{DataContext=before[0]};
            var error=new IOException("unexpected drag callback failure");
            int notices=0;
            panel.Notify=(_,_)=>notices++;
            var moved=new List<CommandViewModel>();
            if(stage=="drop")
            {
                Assert.Same(error,Assert.Throws<IOException>(()=>panel.TryDropCore(()=>true,()=>throw error,
                    item,_=>before[1])));
            }
            else
            {
                panel.BeginDrag(item,()=>new Point(0,0));
                if(stage=="begin")Assert.Same(error,Assert.Throws<IOException>(()=>panel.BeginDrag(item,()=>throw error)));
                else Assert.Same(error,Assert.Throws<IOException>(()=>panel.MoveDrag(true,
                    ()=>stage=="position"?throw error:new Point(SystemParameters.MinimumHorizontalDragDistance+1,0),
                    _=>throw error)));
                panel.MoveDrag(true,()=>new Point(100,100),moved.Add);
                Assert.Empty(moved);
            }
            panel.BeginDrag(item,()=>new Point(0,0));
            panel.MoveDrag(true,()=>new Point(SystemParameters.MinimumHorizontalDragDistance+1,0),moved.Add);
            Assert.Same(before[0],Assert.Single(moved));
            Assert.Equal(0,notices);
            Assert.Equal(before,vm.Commands);
            Assert.False(vm.HasUnsavedChanges);
        });
    }

    // The WPF view receives source collection changes before the view model
    // clears its detached selection. Simulate a modal callback precisely
    // during that real notification; the membership guard must still hold.
    [Theory]
    [InlineData("path")]
    [InlineData("directory")]
    [InlineData("icon")]
    public void PickerCannotWriteDetachedDraftDuringEarlierCollectionViewNotification(string kind)
    {
        FlowHostFixture.Sta(()=>
        {
            using var f=new FlowHostFixture(Cmd());
            var panel=Panel(f,out var vm);
            // Isolate collection-view notification ordering from the list's
            // selection binding, which may independently clear selection.
            panel.DataContext=null;
            var old=Assert.Single(vm.Commands!);
            vm.SelectedCommand=old;
            var view=vm.FilteredCommands!;
            int reads=0,notices=0,observations=0;
            string Choose(){reads++;return f.Folder.FullName;}
            panel.ChooseFile=_=>Choose();
            panel.ChooseFolder=Choose;
            panel.Notify=(_,_)=>notices++;
            view.CollectionChanged+=(_,args)=>
            {
                if(args.Action!=System.Collections.Specialized.NotifyCollectionChangedAction.Remove)return;
                observations++;
                Assert.Same(old,vm.SelectedCommand);
                Assert.DoesNotContain(old,vm.Commands!);
                if(kind=="path")panel.btnBrowsePath_Click(panel,new RoutedEventArgs());
                else if(kind=="directory")panel.btnBrowseWorkDir_Click(panel,new RoutedEventArgs());
                else panel.BrowseIcon_Click(panel,new RoutedEventArgs());
            };
            vm.Delete(old);
            Assert.Equal(1,observations);
            Assert.Equal(1,reads);
            Assert.Equal(0,notices);
            Assert.Equal("https://example.com",old.Path);
            Assert.Equal("",old.WorkingDirectory);
            Assert.Equal("",old.CustomIconPath);
            Assert.False(old.IsDirty);
            Assert.Null(vm.SelectedCommand);
            Assert.Empty(vm.Commands!);
            Assert.Equal(0,f.Host.SaveCalls);
        });
    }
}
