using NUnit.Framework;
using UnityOpenMcpBridge;

namespace UnityOpenMcpBridge.Tests.ProjectSdk
{
    public static class ProjectJobFixture
    {
        [BridgeJobHandler("test.project-job")]
        public static BridgeJobStepResult Run(BridgeJobContext context)
        {
            return BridgeJobStepResult.Complete(
                "{\"asset\":\"Assets/Test.asset\"}", "Finished test job");
        }
    }

    public sealed class ProjectJobTests
    {
        [Test]
        public void JobRecord_PersistsHandlerResultAcrossReload()
        {
            BridgeJobRegistry.Scan(includeTestAssemblies: true);
            var id = BridgeJobs.Enqueue(
                "test.project-job", "{\"input\":1}", "Test Project Job");
            try
            {
                var record = BridgeJobStore.Get(id);
                Assert.NotNull(record);
                Assert.AreEqual(BridgeJobStatus.Queued, record.status);
                Assert.IsTrue(BridgeJobRegistry.TryGet(record.kind, out var handler));

                BridgeJobStore.MarkRunning(record);
                var result = handler.Invoke(new BridgeJobContext(record));
                BridgeJobStore.Apply(record, result);

                var reloaded = BridgeJobStore.Get(id);
                Assert.NotNull(reloaded);
                Assert.AreEqual(BridgeJobStatus.Completed, reloaded.status);
                Assert.AreEqual(1f, reloaded.progress);
                Assert.AreEqual("Finished test job", reloaded.message);
                StringAssert.Contains("Assets/Test.asset", reloaded.resultJson);
            }
            finally
            {
                BridgeJobStore.DeleteForTests(id);
            }
        }

        [Test]
        public void Cancel_PersistsTerminalStateAndIsIdempotent()
        {
            BridgeJobRegistry.Scan(includeTestAssemblies: true);
            var id = BridgeJobs.Enqueue("test.project-job");
            try
            {
                Assert.IsTrue(BridgeJobs.Cancel(id));
                Assert.IsFalse(BridgeJobs.Cancel(id));
                Assert.AreEqual(
                    BridgeJobStatus.Cancelled,
                    BridgeJobStore.Get(id).status);
            }
            finally
            {
                BridgeJobStore.DeleteForTests(id);
            }
        }
    }
}
