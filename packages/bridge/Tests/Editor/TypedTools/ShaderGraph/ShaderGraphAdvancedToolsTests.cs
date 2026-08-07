#if UNITY_OPEN_MCP_EXT_SHADERGRAPH
using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;

namespace UnityOpenMcpBridge.Tests.Extensions.ShaderGraphExt
{
    public class ShaderGraphAdvancedToolsTests
    {
        private string graphPath;

        [OneTimeSetUp]
        public void ScanBridgeTools()
        {
            BridgeToolRegistry.Scan();
        }

        [SetUp]
        public void SetUp()
        {
            graphPath = $"Assets/ShaderSubGraphAdvanced_{Guid.NewGuid():N}.shadersubgraph";
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(graphPath))
                AssetDatabase.DeleteAsset(graphPath);
        }

        [Test]
        public void AdvancedMutations_RequirePathsHint()
        {
            AssertEnvelope(Dispatch("unity_open_mcp_shader_graph_node_remove",
                "\"asset_path\":\"Assets/Test.shadergraph\",\"node_id\":\"a\""));
            AssertEnvelope(Dispatch("unity_open_mcp_shader_graph_node_disconnect",
                "\"asset_path\":\"Assets/Test.shadergraph\"," +
                "\"source_node_id\":\"a\",\"destination_node_id\":\"b\""));
            AssertEnvelope(Dispatch("unity_open_mcp_shader_graph_node_duplicate",
                "\"asset_path\":\"Assets/Test.shadergraph\",\"node_id\":\"a\""));
            AssertEnvelope(Dispatch("unity_open_mcp_shader_graph_node_set_property",
                "\"asset_path\":\"Assets/Test.shadergraph\",\"node_id\":\"a\"," +
                "\"properties_json\":\"{}\""));
            AssertEnvelope(Dispatch("unity_open_mcp_shader_graph_save",
                "\"asset_path\":\"Assets/Test.shadergraph\""));
            AssertEnvelope(Dispatch("unity_open_mcp_shader_graph_close",
                "\"asset_path\":\"Assets/Test.shadergraph\""));
            AssertEnvelope(Dispatch("unity_open_mcp_shader_graph_subgraph_create",
                "\"subgraph_path\":\"Assets/Test.shadersubgraph\""));
        }

        [Test]
        public void RoundTrip_SubGraph_EditTopology_DuplicatePatchSaveCloseRemove()
        {
            AssertOk(Call("unity_open_mcp_shader_graph_subgraph_create",
                "\"subgraph_path\":" + Json(graphPath)));
            Assert.IsTrue(File.Exists(graphPath), "Sub Graph file was not written.");

            var uv = AssertOk(Call("unity_open_mcp_shader_graph_node_add",
                "\"asset_path\":" + Json(graphPath) +
                ",\"node_type\":\"UV\",\"position\":\"80,100\""));
            var multiply = AssertOk(Call("unity_open_mcp_shader_graph_node_add",
                "\"asset_path\":" + Json(graphPath) +
                ",\"node_type\":\"Multiply\",\"position\":\"300,100\""));
            var uvId = ReadNodeId(uv);
            var multiplyId = ReadNodeId(multiply);
            var outputSlot = ReadSlot(uv, "output");
            var inputSlot = ReadSlot(multiply, "input");

            AssertOk(Call("unity_open_mcp_shader_graph_node_connect",
                EdgeArgs(uvId, outputSlot, multiplyId, inputSlot)));
            AssertOk(Call("unity_open_mcp_shader_graph_node_disconnect",
                EdgeArgs(uvId, outputSlot, multiplyId, inputSlot)));

            var duplicate = AssertOk(Call("unity_open_mcp_shader_graph_node_duplicate",
                "\"asset_path\":" + Json(graphPath) +
                ",\"node_id\":" + Json(uvId) + ",\"position\":\"80,240\""));
            var duplicateId = ReadNodeId(duplicate);
            Assert.AreNotEqual(uvId, duplicateId);

            AssertOk(Call("unity_open_mcp_shader_graph_node_set_property",
                "\"asset_path\":" + Json(graphPath) +
                ",\"node_id\":" + Json(duplicateId) +
                ",\"properties_json\":\"{\\\"m_Name\\\":\\\"Agent Duplicate\\\"}\""));
            AssertOk(Call("unity_open_mcp_shader_graph_save",
                "\"asset_path\":" + Json(graphPath)));
            AssertOk(Call("unity_open_mcp_shader_graph_close",
                "\"asset_path\":" + Json(graphPath) + ",\"save_first\":true"));
            AssertOk(Call("unity_open_mcp_shader_graph_node_remove",
                "\"asset_path\":" + Json(graphPath) +
                ",\"node_id\":" + Json(duplicateId)));

            var summary = AssertOk(Dispatch("unity_open_mcp_shader_graph_open",
                "\"asset_path\":" + Json(graphPath)));
            StringAssert.Contains("\"shaderGraph\"", summary);
            StringAssert.DoesNotContain(duplicateId, summary);
        }

        private string Call(string tool, string arguments)
        {
            return Dispatch(tool, arguments + ",\"paths_hint\":[" + Json(graphPath) + "]");
        }

        private string EdgeArgs(string sourceId, int sourceSlot, string destinationId, int destinationSlot)
        {
            return "\"asset_path\":" + Json(graphPath) +
                ",\"source_node_id\":" + Json(sourceId) +
                ",\"source_slot\":" + sourceSlot +
                ",\"destination_node_id\":" + Json(destinationId) +
                ",\"destination_slot\":" + destinationSlot;
        }

        private static string Dispatch(string tool, string arguments)
        {
            var result = BridgeToolRegistry.TryDispatch(tool, "{" + arguments + "}");
            Assert.IsNotNull(result);
            Assert.IsTrue(result.Success, result.ErrorMessage ?? result.Output);
            return result.Output;
        }

        private static string AssertOk(string output)
        {
            StringAssert.Contains("\"status\":\"ok\"", output, output);
            return output;
        }

        private static void AssertEnvelope(string output)
        {
            StringAssert.Contains("paths_hint_required", output, output);
        }

        private static string ReadNodeId(string output)
        {
            var match = Regex.Match(output, "\\\"nodeId\\\":\\\"(?<id>[^\\\"]+)\\\"");
            Assert.IsTrue(match.Success, "No nodeId in output: " + output);
            return match.Groups["id"].Value;
        }

        private static int ReadSlot(string output, string direction)
        {
            var pattern = "\\\"id\\\":(?<id>-?[0-9]+)[^{}]*\\\"direction\\\":\\\"" +
                direction + "\\\"";
            var match = Regex.Match(output, pattern);
            Assert.IsTrue(match.Success, $"No {direction} slot in output: {output}");
            return int.Parse(match.Groups["id"].Value);
        }

        private static string Json(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
}
#endif
