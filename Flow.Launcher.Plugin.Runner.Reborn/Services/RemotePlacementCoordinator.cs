using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

// The parent controls only a cancellation signal, never elevated executable
// data or HWNDs. Session-local objects use a random identifier for each request.
internal sealed class RemotePlacementGuard : IDisposable
{
    private readonly EventWaitHandle _cancelled;
    private readonly Mutex _move;
    internal string Token {get;}
    private static string Name(string token)=>@"Local\RunnerReborn.Placement."+token;
    private RemotePlacementGuard(string token,EventWaitHandle cancelled,Mutex move)
    {Token=token;_cancelled=cancelled;_move=move;}
    internal static RemotePlacementGuard Create()
    {
        var token=Guid.NewGuid().ToString("N");
        var signal=new EventWaitHandle(false,EventResetMode.ManualReset,Name(token),out bool created);
        try
        {
            if(!created)throw new InvalidOperationException("Placement signal already exists.");
            var mutex=new Mutex(false,Name(token)+".move",out bool mutexCreated);
            if(!mutexCreated){mutex.Dispose();throw new InvalidOperationException("Placement mutex already exists.");}
            return new(token,signal,mutex);
        }
        catch {signal.Dispose();throw;}
    }
    internal static RemotePlacementGuard? Open(string token)
    {
        if(!Guid.TryParseExact(token,"N",out _))return null;
        EventWaitHandle? signal=null;
        try
        {
            signal=EventWaitHandle.OpenExisting(Name(token));
            var mutex=Mutex.OpenExisting(Name(token)+".move");
            return new(token,signal,mutex);
        }
        catch(Exception ex) when(ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or System.IO.IOException or ArgumentException)
        {signal?.Dispose();return null;}
    }
    internal bool IsCurrent=>!_cancelled.WaitOne(0);
    internal CancellationRegistration WatchCancellation()=>new(_cancelled);

    internal sealed class CancellationRegistration : IDisposable
    {
        private readonly CancellationTokenSource _source=new();
        private readonly RegisteredWaitHandle _registration;
        internal CancellationToken Token=>_source.Token;
        internal CancellationRegistration(EventWaitHandle signal)
        {
            _registration=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>Cancel(),null,Timeout.Infinite,true);
            if(signal.WaitOne(0))Cancel();
        }
        private void Cancel()
        {
            try{_source.Cancel();}catch(ObjectDisposedException){}catch(AggregateException){}
        }
        public void Dispose(){_registration.Unregister(null);_source.Dispose();}
    }
    private bool Enter()
    {
        try{return _move.WaitOne(TimeSpan.FromMilliseconds(250));}
        catch(AbandonedMutexException){return true;}
    }
    internal bool TryRun(Func<bool> operation,out bool result)
    {
        result=false;
        if(!Enter())return false;
        try {if(!IsCurrent)return false;result=operation();return true;}
        finally {_move.ReleaseMutex();}
    }
    internal bool Supersede()
    {
        // Set first so a queued move cannot begin while waiting for an
        // already executing native call. If draining times out, the new
        // request must also omit placement rather than race that call.
        _cancelled.Set();
        if(!Enter())return false;
        _move.ReleaseMutex();return true;
    }
    public void Dispose(){_cancelled.Dispose();_move.Dispose();}
}

internal sealed class RemotePlacementCoordinator
{
    internal static readonly RemotePlacementCoordinator Shared=new();
    private readonly object _gate=new();
    private readonly Dictionary<string,(long Sequence,RemotePlacementGuard? Guard)> _slots=new(StringComparer.OrdinalIgnoreCase);
    internal bool Advance(string key,long sequence,bool create,out string? token)
    {
        token=null;
        lock(_gate)
        {
            if(_slots.TryGetValue(key,out var old))
            {
                if(old.Sequence>sequence)return false;
                if(old.Guard!=null)
                {
                    bool drained;
                    try {drained=old.Guard.Supersede();}
                    catch(Exception ex) when(ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException) {drained=false;}
                    // Retain a cancelled-but-not-drained guard so another
                    // invocation cannot proceed before the old native move ends.
                    if(!drained)return false;
                    old.Guard.Dispose();
                }
            }
            else if(_slots.Count>=128)
            {
                var oldest=_slots.OrderBy(x=>x.Value.Sequence).First();
                if(oldest.Value.Guard!=null)
                {
                    try {if(!oldest.Value.Guard.Supersede())return false;}
                    catch(Exception ex) when(ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException){return false;}
                    oldest.Value.Guard.Dispose();
                }
                _slots.Remove(oldest.Key);
            }
            _slots[key]=(sequence,null);
            if(!create)return true;
            try
            {
                var guard=RemotePlacementGuard.Create();
                _slots[key]=(sequence,guard);token=guard.Token;return true;
            }
            catch(Exception ex) when(ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            {return false;}
        }
    }
}
