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
            if (_timer != null || _mainThreadContext == null) return;
            _timer = new Timer(_ => Tick(), null, _intervalMs, _intervalMs);
        }

        internal void Tick()
        {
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
            var timer = Interlocked.Exchange(ref _timer, null);
            timer?.Dispose();
        }
    }
}
