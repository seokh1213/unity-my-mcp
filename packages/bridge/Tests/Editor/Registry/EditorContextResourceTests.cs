using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UnityOpenMcpBridge.Tests
{
    public sealed class EditorContextResourceTests
    {
        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new UnityEngine.Object[0];
            if (_root != null) Object.DestroyImmediate(_root);
        }

        [Test]
        public void SelectionSnapshot_ContainsActiveObjectAndHierarchyPath()
        {
            _root = new GameObject("McpResourceRoot");
            var child = new GameObject("McpResourceChild");
            child.transform.SetParent(_root.transform);
            Selection.activeObject = child;

            var json = new EditorContextResources().SelectionSnapshot();

            StringAssert.Contains("\"status\":\"ok\"", json);
            StringAssert.Contains("McpResourceChild", json);
            StringAssert.Contains("McpResourceRoot/McpResourceChild", json);
        }

        [Test]
        public void SceneHierarchy_ContainsParentAndChildComponents()
        {
            _root = new GameObject("McpHierarchyRoot");
            var child = new GameObject("McpHierarchyChild");
            child.AddComponent<BoxCollider>();
            child.transform.SetParent(_root.transform);

            var json = new EditorContextResources().SceneHierarchy();

            StringAssert.Contains("McpHierarchyRoot", json);
            StringAssert.Contains("McpHierarchyChild", json);
            StringAssert.Contains("UnityEngine.BoxCollider", json);
            StringAssert.Contains("\"truncated\":false", json);
        }

        [BridgeJobHandler("resource-test")]
        public static BridgeJobStepResult ResourceTestJob(BridgeJobContext context)
        {
            return BridgeJobStepResult.Complete("{}", "Resource test");
        }

        [Test]
        public void RecentJobs_ContainsNewlyEnqueuedJob()
        {
            BridgeJobRegistry.Scan(includeTestAssemblies: true);
            var id = BridgeJobs.Enqueue("resource-test", "{}", "Resource test");
            try
            {
                var json = new EditorContextResources().RecentJobs();

                StringAssert.Contains(id, json);
                StringAssert.Contains("resource-test", json);
            }
            finally
            {
                BridgeJobStore.DeleteForTests(id);
            }
        }

        [TestCase("unity-open-mcp://editor/selection")]
        [TestCase("unity-open-mcp://scene/hierarchy")]
        [TestCase("unity-open-mcp://jobs/recent")]
        public void ResourceRoutes_AreDeclared(string route)
        {
            var declared = typeof(EditorContextResources)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Select(method => method.GetCustomAttribute<BridgeResourceAttribute>())
                .Any(attribute => attribute != null && attribute.Route == route);
            Assert.IsTrue(declared, $"Missing resource route: {route}");
        }
    }
}
