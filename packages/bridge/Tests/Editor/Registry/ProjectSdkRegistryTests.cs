using NUnit.Framework;
using UnityOpenMcpBridge;
using ParameterDescription = System.ComponentModel.DescriptionAttribute;

namespace UnityOpenMcpBridge.Tests.ProjectSdk
{
    [BridgeToolType]
    public static class ProjectToolFixture
    {
        [BridgeTool("test_project_sdk_mutate",
            Title = "Project SDK Mutate",
            IsMutating = true,
            ReadOnlyHint = false,
            IdempotentHint = true,
            Gate = GateMode.Enforce)]
        [ParameterDescription("Mutate a project asset through a project-defined tool.")]
        public static string Mutate(
            [ParameterDescription("Asset path to mutate.")] string asset_path,
            int count = 2)
        {
            return $"{asset_path}:{count}";
        }
    }

    [BridgePromptType]
    public static class ProjectPromptFixture
    {
        [BridgePrompt("test-review-scene",
            Title = "Review Scene",
            Description = "Build a scene-review request.")]
        public static string Review(
            [ParameterDescription("Scene asset path.")] string scene,
            string focus = "gameplay")
        {
            return $"Review {scene} with emphasis on {focus}.";
        }
    }

    public sealed class ProjectSdkRegistryTests
    {
        [SetUp]
        public void ScanTestAssembly()
        {
            BridgeToolRegistry.Scan(includeTestAssemblies: true);
            BridgePromptRegistry.Scan(includeTestAssemblies: true);
        }

        [Test]
        public void ToolSchema_IncludesMetadataParametersAndMutationScope()
        {
            Assert.IsTrue(BridgeToolRegistry.TryGet(
                "test_project_sdk_mutate", out var entry));

            var json = BridgeCatalogJson.ToolDefinition(entry);
            StringAssert.Contains("\"title\":\"Project SDK Mutate\"", json);
            StringAssert.Contains("Mutate a project asset", json);
            StringAssert.Contains("\"asset_path\":{\"type\":\"string\"", json);
            StringAssert.Contains("Asset path to mutate.", json);
            StringAssert.Contains("\"count\":{\"type\":\"integer\",\"default\":2", json);
            StringAssert.Contains("\"paths_hint\":{\"type\":\"array\"", json);
            StringAssert.Contains("\"required\":[\"asset_path\",\"paths_hint\"]", json);
            StringAssert.Contains("\"additionalProperties\":false", json);
        }

        [Test]
        public void PromptCatalog_ExposesArgumentsAndDefaults()
        {
            var json = BridgeCatalogJson.PromptList();
            StringAssert.Contains("\"name\":\"test-review-scene\"", json);
            StringAssert.Contains("\"name\":\"scene\"", json);
            StringAssert.Contains("\"required\":true", json);
            StringAssert.Contains("\"name\":\"focus\"", json);
            StringAssert.Contains("\"required\":false", json);
        }

        [Test]
        public void PromptBinding_UsesNamedArgumentsAndMethodDefaults()
        {
            Assert.IsTrue(BridgePromptRegistry.TryGet(
                "test-review-scene", out var entry));
            var args = BridgeMethodBinder.Bind(
                entry.Parameters, "{\"scene\":\"Assets/Scenes/Main.unity\"}");
            var result = entry.Method.Invoke(entry.GetInstance(), args);
            Assert.AreEqual(
                "Review Assets/Scenes/Main.unity with emphasis on gameplay.",
                result);
        }

        [Test]
        public void ProductionPromptScan_ExcludesTestAssembly()
        {
            BridgePromptRegistry.Scan();
            try
            {
                Assert.IsFalse(BridgePromptRegistry.TryGet(
                    "test-review-scene", out _));
            }
            finally
            {
                BridgePromptRegistry.Scan(includeTestAssemblies: true);
            }
        }
    }
}
