using NUnit.Framework;
using UnityOpenMcpBridge.MetaTools;

namespace UnityOpenMcpBridge.Tests
{
    public static class RestrictedCSharpToolTests
    {
        [Test]
        public static void Policy_AllowsSnapshotLinqExpression()
        {
            var expression = "Q.SceneObjects(\"Player\", 20)"
                + ".Where(x => x.ActiveInHierarchy)"
                + ".Select(x => x.Path).ToArray()";

            Assert.IsTrue(RestrictedCSharpPolicy.Validate(
                expression, out var code, out var message), message ?? code);
        }

        [TestCase("Q.SceneObjects(); System.IO.File.Delete(\"x\")")]
        [TestCase("Q.SceneObjects().First().Name = \"changed\"")]
        [TestCase("new System.Random().Next()")]
        [TestCase("UnityEngine.Object.FindObjectsByType<UnityEngine.Object>(0)")]
        [TestCase("Q.SceneObjects().Select(x => Q.Assets(\"t:Material\").Count)")]
        [TestCase("Q.SceneObjects().Select(x => x.GetType()).ToArray()")]
        [TestCase("Q.SceneObjects().Select<string>(x => x.Name).ToArray()")]
        public static void Policy_RejectsMutationEscapeAndNestedSources(string expression)
        {
            Assert.IsFalse(RestrictedCSharpPolicy.Validate(
                expression, out var code, out var message));
            StringAssert.StartsWith("restricted_", code, message);
        }

        [Test]
        public static void Policy_DoesNotInterpretStringLiteralContentsAsCode()
        {
            Assert.IsTrue(RestrictedCSharpPolicy.Validate(
                "\"System.IO.File.Delete(); new while { }\".ToString()",
                out var code, out var message), message ?? code);
        }

        [Test]
        public static void Execute_MissingExpressionReturnsStructuredError()
        {
            var result = RestrictedCSharpTool.Execute("{}");
            Assert.IsFalse(result.Success);
            Assert.AreEqual("missing_expression", result.ErrorCode);
        }

        [Test]
        public static void Execute_StatementBodyIsRejectedBeforeRoslyn()
        {
            var result = RestrictedCSharpTool.Execute(
                "{\"expression\":\"Q.EditorState(); return null\"}");
            Assert.IsFalse(result.Success);
            Assert.AreEqual("restricted_syntax_denied", result.ErrorCode);
        }

        [Test]
        public static void Context_EditorStateReturnsSnapshotOnly()
        {
            var snapshot = new RestrictedCSharpQueryContext().EditorState();
            Assert.IsNotNull(snapshot.UnityVersion);
            Assert.IsNotNull(snapshot.OpenScenePaths);
        }

        [Test]
        public static void Classification_QueryIsDirectReadOnly()
        {
            const string Tool = "unity_open_mcp_csharp_query";
            Assert.IsTrue(BridgeToolClassification.KnownTools.Contains(Tool));
            Assert.IsTrue(BridgeToolClassification.DirectResponseTools.Contains(Tool));
            Assert.IsFalse(BridgeToolClassification.MutatingTools.Contains(Tool));
            Assert.AreEqual(LifecyclePolicy.None, ToolLifecycle.Resolve(Tool));
        }
    }
}
