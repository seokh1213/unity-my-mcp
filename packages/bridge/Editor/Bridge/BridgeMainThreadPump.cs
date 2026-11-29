using System;
using System.Threading;
using UnityEditor;

namespace UnityOpenMcpBridge
{
    internal sealed class BridgeMainThreadPump : IDisposable
    {
        private readonly Func<bool> _hasPendingWork;
        private readonly Action _drain;
        private readonly SynchronizationContext _mainThreadContext;
        private readonly int _intervalMs;
        private Timer _timer;
        private int _drainPosted;
        private int _disposed;

        public BridgeMainThreadPump(
            Func<bool> hasPendingWork,
            Action drain,
            SynchronizationContext mainThreadContext,
            int intervalMs = 100)
        {
            _hasPendingWork = hasPendingWork ?? throw new ArgumentNullException(nameof(hasPendingWork));
            _drain = drain ?? throw new ArgumentNullException(nameof(drain));
            _mainThreadContext = mainThreadContext;
            _intervalMs = Math.Max(10, intervalMs);
        }

        public void Start()
        {
            if (_timer != null) return;
            if (_mainThreadContext == null)
            {
                UnityEngine.Debug.LogWarning(
                    "[Unity Open MCP Bridge] No main-thread SynchronizationContext; "
                    + "the off-frame request drain is disabled for this domain.");
                return;
            }
            _timer = new Timer(_ => Tick(), null, _intervalMs, _intervalMs);
        }

        internal void Tick()
        {
            // Timer.Dispose does not wait for a callback already running on a
            // threadpool thread, so a tick in flight during teardown must not
            // post work into a disposed domain.
            if (Volatile.Read(ref _disposed) != 0) return;
            if (_mainThreadContext == null || !_hasPendingWork()) return;
            if (Interlocked.CompareExchange(ref _drainPosted, 1, 0) != 0) return;

            try
            {
                _mainThreadContext.Post(_ =>
                {
                    try
                    {
                        _drain();
                        EditorApplication.QueuePlayerLoopUpdate();
                    }
                    catch (Exception exception)
                    {
                        UnityEngine.Debug.LogException(exception);
                    }
                    finally
                    {
                        Volatile.Write(ref _drainPosted, 0);
                    }
                }, null);
            }
            catch
            {
                Volatile.Write(ref _drainPosted, 0);
            }
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _disposed, 1);
            var timer = Interlocked.Exchange(ref _timer, null);
            timer?.Dispose();
        }
    }
}
