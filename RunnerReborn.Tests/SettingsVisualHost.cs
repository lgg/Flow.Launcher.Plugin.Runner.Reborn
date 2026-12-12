using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Flow.Launcher.Plugin.Runner.Reborn.ViewModel;

namespace RunnerReborn.Tests;

// WPF bindings on an unattached UserControl can remain Unattached until a
// presentation source and dispatcher pass exist. Keep the fixture invisible,
// non-interactive and on the owning STA; do not mock or replace the bindings.
internal sealed class SettingsVisualHost : IDisposable
{
    private readonly HwndSource _source;
    private readonly FrameworkElement _panel;
    private readonly int _width,_height;

    internal SettingsVisualHost(FrameworkElement panel,int width=1000,int height=800)
    {
        _panel=panel;_width=width;_height=height;
        if(panel is RunnerSettings commands)commands.ConfirmUnsavedSave=()=>false;
        _source=new HwndSource(new HwndSourceParameters("Reborn settings fixture")
        {
            Width=width,Height=height,WindowStyle=unchecked((int)0x80000000)
        });
        try
        {
            _source.RootVisual=panel;
            Synchronize();
        }
        catch { _source.Dispose(); throw; }
    }

    internal void Synchronize()
    {
        _panel.Measure(new Size(_width,_height));
        _panel.Arrange(new Rect(0,0,_width,_height));
        _panel.UpdateLayout();
        _panel.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        _panel.UpdateLayout();
    }

    public void Dispose()
    {
        _source.RootVisual=null;
        _source.Dispose();
    }
}
