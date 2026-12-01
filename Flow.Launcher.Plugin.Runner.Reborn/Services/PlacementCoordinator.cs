using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

// Assign sequence numbers before asynchronous preparation. The older request
// must not become the newest merely because path/Explorer discovery took longer.
// This is process-local; elevated helpers have independent correlation.
internal static class PlacementCoordinator
{
    private static readonly object Gate=new();
    private static readonly SortedSet<long> Pending=new();
    private static readonly Dictionary<string,Slot> Current=new(StringComparer.OrdinalIgnoreCase);
    private static long _sequence;
    private sealed record Slot(long Sequence,Lease? Lease);

    internal static Ticket Register()
    {
        lock (Gate)
        {
            var sequence=++_sequence;
            Pending.Add(sequence);
            return new Ticket(sequence);
        }
    }

    private static void Prune()
    {
        long oldest=Pending.Count==0 ? long.MaxValue : Pending.Min;
        foreach (var key in Current.Where(p=>p.Value.Lease==null && p.Value.Sequence<oldest).Select(p=>p.Key).ToArray())
            Current.Remove(key);
    }

    internal static Lease? Begin(string key,Ticket ticket)
    {
        lock (Gate)
        {
            if (!Pending.Contains(ticket.Sequence)) throw new ObjectDisposedException(nameof(Ticket));
            if (Current.TryGetValue(key,out var previous))
            {
                if (previous.Sequence>ticket.Sequence) return null;
            }
            var lease=new Lease(key,ticket.Sequence);
            // Publish first: a cancellation callback may synchronously begin
            // an even newer request. Never overwrite that newer slot afterwards.
            var slot=new Slot(ticket.Sequence,lease);
            Current[key]=slot;
            previous?.Lease?.Cancel();
            if (Current.TryGetValue(key,out var latest) && ReferenceEquals(latest,slot)) return lease;
            // A reentrant observer superseded this request before Begin returned.
            lease.Dispose();
            return null;
        }
    }

    internal static bool Supersede(string key,Ticket ticket)
    {
        lock (Gate)
        {
            if (!Pending.Contains(ticket.Sequence)) throw new ObjectDisposedException(nameof(Ticket));
            if (Current.TryGetValue(key,out var previous))
            {
                if (previous.Sequence>ticket.Sequence) return false;
            }
            var slot=new Slot(ticket.Sequence,null);
            Current[key]=slot;
            previous?.Lease?.Cancel();
            return Current.TryGetValue(key,out var latest) && ReferenceEquals(latest,slot);
        }
    }

    internal sealed class Ticket : IDisposable
    {
        internal long Sequence {get;}
        internal Ticket(long sequence)=>Sequence=sequence;
        public void Dispose()
        {
            lock (Gate) { Pending.Remove(Sequence); Prune(); }
        }
    }

    internal sealed class Lease : IDisposable
    {
        private readonly string _key;
        private readonly long _sequence;
        private readonly CancellationTokenSource _source=new();
        private bool _disposed;
        internal CancellationToken Token {get;}

        internal Lease(string key,long sequence)
        {
            _key=key;
            _sequence=sequence;
            Token=_source.Token;
        }

        internal void Cancel()
        {
            if (_disposed) return;
            try { _source.Cancel(); }
            catch (AggregateException) { /* Cancellation is committed even if an observer fails. */ }
        }

        internal bool TryRun(Func<bool> operation,out bool result)
        {
            lock (Gate)
            {
                result=false;
                if (_disposed || Token.IsCancellationRequested ||
                    !Current.TryGetValue(_key,out var latest) || !ReferenceEquals(latest.Lease,this))
                    return false;
                result=operation();
                return true;
            }
        }

        public void Dispose()
        {
            lock (Gate)
            {
                if (_disposed) return;
                _disposed=true;
                if (Current.TryGetValue(_key,out var latest) && ReferenceEquals(latest.Lease,this))
                    Current[_key]=new Slot(_sequence,null);
                _source.Dispose();
                Prune();
            }
        }
    }
}
