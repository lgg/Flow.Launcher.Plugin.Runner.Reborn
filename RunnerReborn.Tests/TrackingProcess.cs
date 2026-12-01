using System.Diagnostics;

namespace RunnerReborn.Tests;

// Represents the Process wrapper returned by Process.Start, without launching
// an application. Dispose must release ownership exactly once.
internal sealed class TrackingProcess : Process
{
    internal int DisposeCalls {get;private set;}
    internal bool ThrowOnDispose {get;init;}
    protected override void Dispose(bool disposing)
    {
        if(disposing) DisposeCalls++;
        base.Dispose(disposing);
        if(disposing && ThrowOnDispose) throw new System.IO.IOException("fixture disposal failure");
    }
}
