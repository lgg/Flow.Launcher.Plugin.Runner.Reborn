using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Input;
using Flow.Launcher.Plugin.Runner.Reborn;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;
using Flow.Launcher.Plugin.Runner.Reborn.WebSearch;
using Xunit;

namespace RunnerReborn.Tests;

public class WebSearchUiTests
{
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in Descendants(VisualTreeHelper.GetChild(root,i)))yield return child;
    }

    private static (UserControl Root,TabControl Tabs,RunnerSettings Commands,WebSettingsPanel Web) Panel(FlowHostFixture fixture)
    {
        var root=Assert.IsType<UserControl>(fixture.Runner.CreateSettingPanel());
        var grid=Assert.IsType<Grid>(root.Content);
        return (root,Assert.Single(grid.Children.OfType<TabControl>()),
            Assert.Single(grid.Children.OfType<RunnerSettings>()),Assert.Single(grid.Children.OfType<WebSettingsPanel>()));
    }

    private static T Named<T>(WebSettingsPanel web,string name) where T:class => Assert.IsType<T>(web.FindName(name));
    private static void Click(WebSettingsPanel web,string content)
    {
        var button=Assert.Single(Descendants(web).OfType<Button>(),b=>Equals(b.Content,content));
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    [Fact]
    public void OtherEditorSaveInvalidatesCleanAndDirtyPanelsAndReloadRestoresSave()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture();
            var first=Panel(f);var second=Panel(f);
            using var a=new SettingsVisualHost(first.Root);using var b=new SettingsVisualHost(second.Root);
            first.Tabs.SelectedIndex=1;second.Tabs.SelectedIndex=1;a.Synchronize();b.Synchronize();
            var engine=f.Runner.WebSearch;
            var old=Assert.IsType<WebSettings>(second.Web.DataContext);
            old.Enabled=true;
            var external=engine.Draft();external.MaxSuggestions=2;engine.Save(external);
            foreach(var panel in new[]{first.Web,second.Web})
            {
                Assert.False(Named<Button>(panel,"SaveButton").IsEnabled);
                Assert.True(Named<Button>(panel,"DiscardButton").IsEnabled);
                Assert.Equal("Settings changed elsewhere — reload",Named<TextBlock>(panel,"SaveState").Text);
                Assert.False(panel.SaveFromShortcut());
                panel.ConfirmReplaceDraft=()=>true;
                Click(panel,"Discard changes");
                Assert.Equal("2",Named<TextBox>(panel,"Limit").Text);
                Assert.Equal("All changes saved",Named<TextBlock>(panel,"SaveState").Text);
            }
            Named<TextBox>(second.Web,"Limit").Text="3";
            var shortcut=Assert.Single(second.Web.InputBindings.OfType<KeyBinding>());
            Assert.Equal(Key.S,shortcut.Key);Assert.Equal(ModifierKeys.Control,shortcut.Modifiers);
            Assert.Same(ApplicationCommands.Save,shortcut.Command);
            Assert.True(ApplicationCommands.Save.CanExecute(null,second.Web));
            ApplicationCommands.Save.Execute(null,second.Web);
            Assert.Equal(3,engine.Draft().MaxSuggestions);
            Assert.False(Named<Button>(second.Web,"SaveButton").IsEnabled);
            Named<TextBox>(second.Web,"Limit").Text="4";
            Assert.Equal("Unsaved changes",Named<TextBlock>(second.Web,"SaveState").Text);
            Assert.DoesNotContain("settings saved",Named<TextBlock>(second.Web,"Status").Text);
        });
    }

    [Fact]
    public void SaveTracksEveryDraftFieldAndDisablesOnlyAfterConfirmedWrite()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture();
            var panel=Panel(f);
            using var host=new SettingsVisualHost(panel.Root);
            panel.Tabs.SelectedIndex=1;host.Synchronize();
            var save=Named<Button>(panel.Web,"SaveButton");
            var discard=Named<Button>(panel.Web,"DiscardButton");
            var state=Named<TextBlock>(panel.Web,"SaveState");
            var draft=Assert.IsType<WebSettings>(panel.Web.DataContext);
            var source=draft.SearchSources[0];
            var limit=Named<TextBox>(panel.Web,"Limit");
            Assert.False(save.IsEnabled);Assert.False(discard.IsEnabled);
            Assert.Equal("All changes saved",state.Text);
            void RoundTrip(Action change,Action revert)
            {
                change();Assert.True(save.IsEnabled);Assert.True(discard.IsEnabled);
                Assert.Equal("Unsaved changes",state.Text);
                revert();Assert.False(save.IsEnabled);Assert.False(discard.IsEnabled);
            }
            RoundTrip(()=>draft.Enabled=true,()=>draft.Enabled=false);
            RoundTrip(()=>draft.PreferExplicitSearch=false,()=>draft.PreferExplicitSearch=true);
            RoundTrip(()=>draft.EnableSuggestion=true,()=>draft.EnableSuggestion=false);
            RoundTrip(()=>draft.Suggestion="Bing",()=>draft.Suggestion="Google");
            RoundTrip(()=>source.Title="Changed",()=>source.Title="Google");
            RoundTrip(()=>source.ActionKeyword="changed",()=>source.ActionKeyword="*");
            var originalUrl=source.Url;
            RoundTrip(()=>source.Url="https://example.org/{q}",()=>source.Url=originalUrl);
            RoundTrip(()=>source.Enabled=false,()=>source.Enabled=true);
            RoundTrip(()=>source.IsPrivateMode=true,()=>source.IsPrivateMode=false);
            RoundTrip(()=>source.Icon="globe.png",()=>source.Icon="google.png");
            RoundTrip(()=>source.CustomIcon=true,()=>source.CustomIcon=false);
            RoundTrip(()=>draft.SearchSources.Move(0,1),()=>draft.SearchSources.Move(1,0));
            var added=new SearchSource{Title="New",ActionKeyword="new",Url="https://example.org/{q}"};
            RoundTrip(()=>draft.SearchSources.Add(added),()=>draft.SearchSources.Remove(added));
            added.Title="Removed item";Assert.False(save.IsEnabled);
            RoundTrip(()=>draft.SearchSources.RemoveAt(0),()=>draft.SearchSources.Insert(0,source));
            RoundTrip(()=>limit.Text="2",()=>limit.Text="1");
            limit.Text="01";Assert.False(save.IsEnabled);
            limit.Text="invalid";Assert.True(save.IsEnabled);
            Click(panel.Web,"Save");Assert.True(save.IsEnabled);
            Assert.Contains("Could not save",Named<TextBlock>(panel.Web,"Status").Text);
            limit.Text="3";
            var lockPath=System.IO.Path.Combine(f.Folder.FullName,"WebSearch.json.lock");
            using(var lease=new System.IO.FileStream(lockPath,System.IO.FileMode.OpenOrCreate,System.IO.FileAccess.ReadWrite,System.IO.FileShare.None))
            {
                Click(panel.Web,"Save");Assert.True(save.IsEnabled);
                Assert.Contains("Could not save",Named<TextBlock>(panel.Web,"Status").Text);
                Assert.Equal(1,f.Runner.WebSearch.Draft().MaxSuggestions);
            }
            Click(panel.Web,"Save");host.Synchronize();
            Assert.False(save.IsEnabled);Assert.False(discard.IsEnabled);
            Assert.Equal("All changes saved",state.Text);
            Assert.Equal(3,new WebSearchEngine(f.Context).Draft().MaxSuggestions);
            draft.Enabled=true;Assert.True(save.IsEnabled);
            panel.Web.ConfirmReplaceDraft=()=>true;
            Click(panel.Web,"Discard changes");host.Synchronize();
            Assert.False(save.IsEnabled);
            source.Title="Detached edit";Assert.False(save.IsEnabled);
            var replacement=Assert.IsType<WebSettings>(panel.Web.DataContext);
            replacement.Enabled=true;Assert.True(save.IsEnabled);
            Click(panel.Web,"Save");host.Synchronize();
            Assert.False(save.IsEnabled);
            Assert.True(new WebSearchEngine(f.Context).Enabled);
        });
    }

    [Fact]
    public void RecoveryRemainsAvailableEvenWhenDefaultDraftIsUnchanged()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture();
            var file=System.IO.Path.Combine(f.Folder.FullName,"WebSearch.json");
            System.IO.File.WriteAllText(file,"broken");
            var engine=new WebSearchEngine(f.Context);
            var panel=new WebSettingsPanel(engine);
            using var host=new SettingsVisualHost(panel);
            var save=Named<Button>(panel,"SaveButton");
            Assert.True(save.IsEnabled);
            Assert.Equal("Settings need recovery",Named<TextBlock>(panel,"SaveState").Text);
            Click(panel,"Save");host.Synchronize();
            Assert.False(save.IsEnabled);
            Assert.False(engine.LoadFailed);
            Assert.Single(System.IO.Directory.GetFiles(f.Folder.FullName,"WebSearch.json.recovery-*"));
        });
    }

    [Fact]
    public void NavigationHeadersRemainVisibleWithHostTabStyleAndRepeatedSwitching()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture();
            var panel=Panel(f);
            // Simulate a host theme with an unusable implicit TabControl template.
            var broken=new Style(typeof(TabControl));
            broken.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(TabControl))));
            panel.Root.Resources[typeof(TabControl)]=broken;
            using var host=new SettingsVisualHost(panel.Root,560,480);
            for(int i=0;i<8;i++)
            {
                panel.Tabs.SelectedIndex=i%2;host.Synchronize();
                Assert.True(panel.Tabs.ActualHeight>=44);
                Assert.All(panel.Tabs.Items.OfType<TabItem>(),tab=>{
                    Assert.True(tab.IsVisible);
                    Assert.True(tab.ActualWidth>40);
                    Assert.True(tab.ActualHeight>20);
                    var bounds=tab.TransformToAncestor(panel.Root).TransformBounds(new Rect(tab.RenderSize));
                    Assert.True(bounds.Top>=0 && bounds.Bottom<=panel.Root.ActualHeight);
                    Assert.True(bounds.Left>=0 && bounds.Right<=panel.Root.ActualWidth);
                });
                Assert.Equal(i%2==0?Visibility.Visible:Visibility.Collapsed,panel.Commands.Visibility);
                Assert.Equal(i%2==1?Visibility.Visible:Visibility.Collapsed,panel.Web.Visibility);
            }
        });
    }

    [Fact]
    public void TabsKeepRealEditorsAndPersistWebSettingsIndependently()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture(new Command{Shortcut="fixture",Path="https://example.org/",IconMode=CommandIconMode.Default});
            var panel=Panel(f);
            using var visual=new SettingsVisualHost(panel.Root);
            Assert.False(Named<Button>(panel.Web,"CancelImportButton").IsEnabled);
            Assert.Equal("Commands",Assert.IsType<TabItem>(panel.Tabs.Items[0]).Header);
            Assert.Equal("Web Search",Assert.IsType<TabItem>(panel.Tabs.Items[1]).Header);
            Assert.Equal(Visibility.Visible,panel.Commands.Visibility);
            Assert.Equal(Visibility.Collapsed,panel.Web.Visibility);
            var vm=Assert.IsType<RunnerSettingsViewModel>(panel.Commands.DataContext);
            vm.Add();
            panel.Commands.ConfirmUnsavedSave=()=>false;
            panel.Tabs.SelectedIndex=1;visual.Synchronize();
            Assert.Equal(Visibility.Collapsed,panel.Commands.Visibility);
            Assert.Equal(Visibility.Visible,panel.Web.Visibility);
            var grid=Named<DataGrid>(panel.Web,"Sources");
            var settings=Assert.IsType<WebSettings>(panel.Web.DataContext);
            Assert.Equal(21,grid.Items.Count);
            var enable=Assert.Single(Descendants(panel.Web).OfType<CheckBox>(),b=>Equals(b.Content,"Enable integrated web search"));
            enable.SetCurrentValue(ToggleButton.IsCheckedProperty,true);
            enable.GetBindingExpression(ToggleButton.IsCheckedProperty)!.UpdateSource();
            Click(panel.Web,"Add");visual.Synchronize();
            Assert.Equal(22,settings.SearchSources.Count);
            var added=Assert.IsType<SearchSource>(grid.SelectedItem);
            added.ActionKeyword="fixture";added.Title="Fixture search";
            var url=Named<TextBox>(panel.Web,"SourceUrl");
            url.SetCurrentValue(TextBox.TextProperty,"https://example.net/?q={q}");url.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            Assert.Equal("https://example.net/?q={q}",added.Url);
            var autocomplete=Named<CheckBox>(panel.Web,"Autocomplete");
            autocomplete.SetCurrentValue(ToggleButton.IsCheckedProperty,true);
            autocomplete.GetBindingExpression(ToggleButton.IsCheckedProperty)!.UpdateSource();
            var provider=Named<ComboBox>(panel.Web,"Provider");
            provider.SetCurrentValue(Selector.SelectedItemProperty,"Bing");provider.GetBindingExpression(Selector.SelectedItemProperty)!.UpdateSource();
            Assert.True(panel.Web.TryReorder(added,settings.SearchSources[0]));
            Assert.Same(added,settings.SearchSources[0]);
            Assert.False(panel.Web.TryReorder(new SearchSource(),added));
            Assert.False(panel.Web.TryDropCore(()=>true,()=>throw new System.Runtime.InteropServices.COMException(),()=>added));
            Assert.False(panel.Web.TryDropCore(()=>false,()=>throw new InvalidOperationException(),()=>added));
            Assert.Same(added,settings.SearchSources[0]);
            var limit=Named<TextBox>(panel.Web,"Limit");limit.Text="3";
            Assert.True(Named<Button>(panel.Web,"SaveButton").IsEnabled);
            Click(panel.Web,"Save");visual.Synchronize();
            Assert.False(Named<Button>(panel.Web,"SaveButton").IsEnabled);
            Assert.True(f.Runner.WebSearch.Enabled);
            Assert.Equal(3,f.Runner.WebSearch.Draft().MaxSuggestions);
            Assert.Equal("Bing",f.Runner.WebSearch.Draft().Suggestion);
            Assert.True(f.Runner.WebSearch.Draft().EnableSuggestion);
            Assert.Equal("https://example.net/?q={q}",f.Runner.WebSearch.Draft().SearchSources[0].Url);
            Assert.Equal("fixture",f.Runner.WebSearch.Draft().SearchSources[0].ActionKeyword);
            Assert.Single(f.Host.Settings.Commands);
            Assert.True(vm.HasUnsavedChanges);
            panel.Tabs.SelectedIndex=0;visual.Synchronize();
            Assert.Equal(Visibility.Visible,panel.Commands.Visibility);
            Assert.Same(vm,panel.Commands.DataContext);
            vm.DiscardChanges();
        });
    }

    [Fact]
    public void DetachedPanelCannotReplaceNewerRecoveredDraftOnDelayedUnload()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture();
            var first=Panel(f);
            using(var visual=new SettingsVisualHost(first.Root))
            {
                first.Tabs.SelectedIndex=1;visual.Synchronize();
                Named<TextBox>(first.Web,"Limit").Text="7";
                Click(first.Web,"Add");
            }
            var second=Panel(f);
            using(var host=new SettingsVisualHost(second.Root))
            {
                second.Tabs.SelectedIndex=1;host.Synchronize();
                Assert.Equal("7",Named<TextBox>(second.Web,"Limit").Text);
                Assert.Equal(22,Named<DataGrid>(second.Web,"Sources").Items.Count);
                Named<TextBox>(second.Web,"Limit").Text="9";
                first.Web.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                Click(second.Web,"Save");
                Assert.Equal(9,f.Runner.WebSearch.Draft().MaxSuggestions);
            }
            var saved=new WebSearchEngine(f.Context).Draft();
            Assert.Equal(9,saved.MaxSuggestions);
            Assert.Equal(22,saved.SearchSources.Count);
            var third=Panel(f);
            using var thirdHost=new SettingsVisualHost(third.Root);
            third.Tabs.SelectedIndex=1;thirdHost.Synchronize();
            Assert.Equal("9",Named<TextBox>(third.Web,"Limit").Text);
            Assert.Equal(22,Named<DataGrid>(third.Web,"Sources").Items.Count);
        });
    }

    [Fact]
    public void ImportedProviderIsSelectedInRealSettingsPanel()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture();
            var legacy=new WebSettings{Suggestion="bInG",EnableSuggestion=true};
            var path=System.IO.Path.Combine(f.Folder.FullName,"legacy.json");
            System.IO.File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(legacy));
            var engine=f.Runner.WebSearch;
            var draft=engine.Import(path);
            draft.EditorId=Guid.NewGuid();
            engine.RememberDraft(draft);
            var panel=Panel(f);
            using var host=new SettingsVisualHost(panel.Root);
            panel.Tabs.SelectedIndex=1;host.Synchronize();
            var provider=Named<ComboBox>(panel.Web,"Provider");
            Assert.Equal("Bing",provider.SelectedItem);
            Assert.True(provider.IsEnabled);
            Click(panel.Web,"Save");host.Synchronize();
            Assert.Equal("Bing",engine.Draft().Suggestion);
        });
    }

    [Fact]
    public void InvalidLimitAndUnsavedSourcesSurviveRecreationWithoutActivating()
    {
        FlowHostFixture.Sta(()=>{
            using var f=new FlowHostFixture();
            var first=Panel(f);
            using(var visual=new SettingsVisualHost(first.Root))
            {
                first.Tabs.SelectedIndex=1;visual.Synchronize();
                Click(first.Web,"Add");visual.Synchronize();
                Named<TextBox>(first.Web,"Limit").Text="invalid";
                Click(first.Web,"Save");
                Assert.Contains("Could not save",Named<TextBlock>(first.Web,"Status").Text);
                Assert.Equal(21,f.Runner.WebSearch.Draft().SearchSources.Count);
            }
            var second=Panel(f);
            using var host=new SettingsVisualHost(second.Root);
            second.Tabs.SelectedIndex=1;host.Synchronize();
            Assert.Equal("invalid",Named<TextBox>(second.Web,"Limit").Text);
            Assert.Equal(22,Named<DataGrid>(second.Web,"Sources").Items.Count);
            second.Web.ConfirmReplaceDraft=()=>true;
            Click(second.Web,"Discard changes");host.Synchronize();
            Assert.Equal("1",Named<TextBox>(second.Web,"Limit").Text);
            Assert.Equal(21,Named<DataGrid>(second.Web,"Sources").Items.Count);
        });
    }
}
