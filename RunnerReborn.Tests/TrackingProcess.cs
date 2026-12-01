using System.Diagnostics;

namespace RunnerReborn.Tests;

// Represents the Process wrapper returned by Process.Start, without launching
// an application. Dispose must release ownership exactly once.
internal sealed class TrackingProcess : Process
{
    internal int DisposeCalls {get;private set;}
    // Test-only state, not a component-designer serialized property.
    internal bool ThrowOnDispose;
    protected override void Dispose(bool disposing)
    {
        if(disposing) DisposeCalls++;
        base.Dispose(disposing);
        if(disposing && ThrowOnDispose) throw new System.IO.IOException("fixture disposal failure");
    }
}
