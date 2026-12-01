using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using Xunit;

namespace RunnerReborn.Tests;

internal static class StaFixture
{
    internal static void Run(Action action)
    {
        ExceptionDispatchInfo? failure=null;
        var thread=new Thread(()=>{try{action();}catch(Exception ex){failure=ExceptionDispatchInfo.Capture(ex);}}){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)),"STA fixture timed out");
        failure?.Throw();
    }
}
