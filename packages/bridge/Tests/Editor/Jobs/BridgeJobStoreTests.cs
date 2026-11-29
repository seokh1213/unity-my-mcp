using System;
using NUnit.Framework;
using UnityOpenMcpBridge;

namespace UnityOpenMcpBridge.Tests.ProjectSdk
{
    public sealed class BridgeJobStoreTests
    {
        private static string Enqueue(string title)
        {
            BridgeJobRegistry.Scan(includeTestAssemblies: true);
            return BridgeJobs.Enqueue("test.project-job", "{\"input\":1}", title);
        }

        [Test]
        public void Get_AcceptsDashedAndUndashedIds()
        {
            var id = Enqueue("id shape");
            try
            {
                var dashed = Guid.ParseExact(id, "N").ToString("D");
                Assert.NotNull(BridgeJobStore.Get(id), "undashed id must resolve");
                Assert.NotNull(BridgeJobStore.Get(dashed), "dashed id must resolve");
                Assert.NotNull(BridgeJobStore.Get(dashed.ToUpperInvariant()));
            }
            finally { BridgeJobStore.DeleteForTests(id); }
        }

        [Test]
        public void Get_RejectsMalformedIds()
        {
            Assert.IsNull(BridgeJobStore.Get("not-a-job-id"));
            Assert.IsNull(BridgeJobStore.Get("../../manifest.json"));
            Assert.IsFalse(BridgeJobStore.Exists("not-a-job-id"));
        }

        [Test]
        public void Enqueue_RefusesUnregisteredKind()
        {
            BridgeJobRegistry.Scan(includeTestAssemblies: true);
            Assert.Throws<ArgumentException>(
                () => BridgeJobs.Enqueue("test.no-such-handler", null, null));
        }

        [Test]
        public void MarkRunning_IncrementsAttempts()
        {
            var id = Enqueue("attempts");
            try
            {
                var record = BridgeJobStore.Get(id);
                Assert.AreEqual(0, record.attempts);
                BridgeJobStore.MarkRunning(record);
                var after = BridgeJobStore.Get(id);
                Assert.AreEqual(1, after.attempts);
            }
            finally { BridgeJobStore.DeleteForTests(id); }
        }
    }
}
