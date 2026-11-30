using System;
using System.Collections.Generic;
using System.Threading;

namespace Flow.Launcher.Plugin.Runner.Reborn.Services;

// An older pending request must not move the same application after a newer
// launch starts. This coordinator is process-local; UAC helpers have their own
// process and rely on conservative native window correlation.
internal static class PlacementCoordinator
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string,Lease> Current = new(StringComparer.OrdinalIgnoreCase);

    internal static Lease Begin(string key)
    {
        lock (Gate)
        {
            if (Current.TryGetValue(key,out var previous)) previous.Cancel();
            var lease = new Lease(key);
            Current[key] = lease;
            return lease;
        }
    }

    internal static void Supersede(string key)
    {
        lock (Gate)
        {
            if (Current.Remove(key,out var previous)) previous.Cancel();
        }
    }

    internal sealed class Lease : IDisposable
    {
        private readonly string _key;
        private readonly CancellationTokenSource _source = new();
        private bool _disposed;
        internal CancellationToken Token { get; }

        internal Lease(string key)
        {
            _key=key;
            Token=_source.Token;
        }

        internal void Cancel()
        {
            if (!_disposed) _source.Cancel();
        }

        internal bool TryRun(Func<bool> operation,out bool result)
        {
            lock (Gate)
            {
                result=false;
                if (_disposed || Token.IsCancellationRequested ||
                    !Current.TryGetValue(_key,out var latest) || !ReferenceEquals(latest,this))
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
                if (Current.TryGetValue(_key,out var latest) && ReferenceEquals(latest,this))
                    Current.Remove(_key);
                _source.Dispose();
            }
        }
    }
}
