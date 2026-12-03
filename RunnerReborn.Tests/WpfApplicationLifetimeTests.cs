using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Flow.Launcher.Plugin.Runner.Reborn.Services;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace RunnerReborn.Tests;

public sealed class LastWpfApplicationCollectionOrderer : ITestCollectionOrderer
{
    internal const string Name="WPF Application lifetime (runs last)";

    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections) =>
        testCollections.OrderBy(collection=>collection.DisplayName==Name);
}

[CollectionDefinition(LastWpfApplicationCollectionOrderer.Name,DisableParallelization=true)]
public sealed class WpfApplicationLifetimeCollection { }

[Collection(LastWpfApplicationCollectionOrderer.Name)]
public sealed class WpfApplicationLifetimeTests
{
    [Fact]
    public void ActualApplicationWindowCollectionIsUsedOnOwningAndWorkerThreads()
    {
        StaFixture.Run(()=>
        {
            Assert.Null(Application.Current);
            Assert.Equal(IntPtr.Zero,WindowPlacementService.GetFlowWindow());
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try
            {
                Assert.Same(app,Application.Current);
                Assert.Equal(IntPtr.Zero,WindowPlacementService.GetFlowWindow());
                var pending=new global::Flow.Launcher.MainWindow();
                var unrelated=new Window();
                var owned=new global::Flow.Launcher.MainWindow();
                var handle=new WindowInteropHelper(owned).EnsureHandle();
                var otherHandle=new WindowInteropHelper(unrelated).EnsureHandle();
                Assert.NotEqual(IntPtr.Zero,handle);
                Assert.NotEqual(IntPtr.Zero,otherHandle);
                Assert.NotEqual(handle,otherHandle);
                Assert.Contains(owned,app.Windows.Cast<Window>());
                Assert.Contains(pending,app.Windows.Cast<Window>());
                Assert.Equal(IntPtr.Zero,new WindowInteropHelper(pending).Handle);
                Assert.Equal(handle,WindowPlacementService.GetFlowWindow());

                // An initialized, non-foreground Flow window must not be used
                // as a live visible origin; the native fallback may still use
                // its last HWND geometry (or the cursor if it is off-screen).
                Assert.Null(WindowPlacementService.CaptureVisibleFlowTarget());
                var target=WindowPlacementService.Capture(new global::Flow.Launcher.Plugin.Runner.Reborn.Command
                {WindowPlacement=global::Flow.Launcher.Plugin.Runner.Reborn.PlacementMode.FlowLauncher});
                if(target!=null)Assert.Equal(handle,target.FlowWindow);

                // The worker must enumerate Application.Windows on its owner
                // dispatcher rather than accessing the collection directly.
                var frame=new DispatcherFrame();
                var task=Task.Run(WindowPlacementService.GetFlowWindow);
                _=task.ContinueWith(_=>app.Dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)),
                    TaskScheduler.Default);
                Dispatcher.PushFrame(frame);
                Assert.Equal(handle,task.GetAwaiter().GetResult());

                owned.Close();
                Assert.Equal(IntPtr.Zero,WindowPlacementService.GetFlowWindow());
                unrelated.Close();
                pending.Close();
            }
            finally
            {
                // No global state resets or reflection into framework internals.
                // Shutdown closes any still-owned windows, even on failure.
                app.Shutdown();
                app.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
                Assert.Null(Application.Current);
            }
        });
    }
}
