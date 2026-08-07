using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;

namespace UnityOpenMcpBridge.Tests
{
    public static class BridgeMainThreadPumpTests
    {
        private sealed class QueuedContext : SynchronizationContext
        {
            public readonly Queue<Action> Pending = new();

            public override void Post(SendOrPostCallback callback, object state)
            {
                Pending.Enqueue(() => callback(state));
            }
        }

        [Test]
        public static void Tick_CoalescesPendingDrainUntilMainThreadRunsIt()
        {
            var context = new QueuedContext();
            var drainCount = 0;
            using var pump = new BridgeMainThreadPump(
                () => true,
                () => drainCount++,
                context);

            pump.Tick();
            pump.Tick();

            Assert.AreEqual(1, context.Pending.Count);
            Assert.AreEqual(0, drainCount);
            context.Pending.Dequeue().Invoke();
            Assert.AreEqual(1, drainCount);

            pump.Tick();
            Assert.AreEqual(1, context.Pending.Count);
        }

        [Test]
        public static void Tick_DoesNothingWithoutPendingWork()
        {
            var context = new QueuedContext();
            using var pump = new BridgeMainThreadPump(
                () => false,
                () => Assert.Fail("drain should not run"),
                context);

            pump.Tick();

            Assert.AreEqual(0, context.Pending.Count);
        }
    }
}
