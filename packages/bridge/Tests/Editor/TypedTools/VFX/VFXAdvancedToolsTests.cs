#if UNITY_OPEN_MCP_EXT_VFX
using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;

namespace UnityOpenMcpBridge.Tests.Extensions.VFXExt
{
    public class VFXAdvancedToolsTests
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
            graphPath = $"Assets/VFXAdvanced_{Guid.NewGuid():N}.vfx";
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrWhiteSpace(graphPath))
                AssetDatabase.DeleteAsset(graphPath);
        }

        [Test]
        public void AdvancedMutations_RequirePathsHint()
        {
            AssertPaths("unity_open_mcp_vfx_create", "\"asset_path\":\"Assets/Test.vfx\"");
            AssertPaths("unity_open_mcp_vfx_save", "\"asset_path\":\"Assets/Test.vfx\"");
            AssertPaths("unity_open_mcp_vfx_close", "\"asset_path\":\"Assets/Test.vfx\"");
            AssertPaths("unity_open_mcp_vfx_context_add",
                "\"asset_path\":\"Assets/Test.vfx\",\"context_type\":\"Update\"");
            AssertPaths("unity_open_mcp_vfx_context_remove",
                "\"asset_path\":\"Assets/Test.vfx\",\"context_id\":\"1\"");
            AssertPaths("unity_open_mcp_vfx_context_connect", TestEdgeArgs("1", "2"));
            AssertPaths("unity_open_mcp_vfx_context_disconnect", TestEdgeArgs("1", "2"));
            AssertPaths("unity_open_mcp_vfx_context_set_property",
                "\"asset_path\":\"Assets/Test.vfx\",\"context_id\":\"1\"," +
                "\"property\":\"loopDuration\",\"value_json\":\"\\\"Constant\\\"\"");
            AssertPaths("unity_open_mcp_vfx_block_add",
                "\"asset_path\":\"Assets/Test.vfx\",\"context_id\":\"1\"," +
                "\"block_type\":\"Gravity\"");
            AssertPaths("unity_open_mcp_vfx_block_remove",
                "\"asset_path\":\"Assets/Test.vfx\",\"block_id\":\"1\"");
            AssertPaths("unity_open_mcp_vfx_block_set_property",
                "\"asset_path\":\"Assets/Test.vfx\",\"block_id\":\"1\"," +
                "\"property\":\"m_UICollapsed\",\"value_json\":\"false\"");
            AssertPaths("unity_open_mcp_vfx_block_set_input",
                "\"asset_path\":\"Assets/Test.vfx\",\"block_id\":\"1\"," +
                "\"input_name\":\"Force\",\"value_json\":\"[0,-5,0]\"");
        }

        [Test]
        public void RoundTrip_CreateContextsTopologyBlockPatchSaveCloseRemove()
        {
            AssertOk(Call("unity_open_mcp_vfx_create",
                "\"asset_path\":" + Json(graphPath)));
            var spawn = AddContext("Spawn", "0,0");
            var initialize = AddContext("Initialize", "250,0");
            var update = AddContext("Update", "500,0");

            AssertOk(Call("unity_open_mcp_vfx_context_connect",
                GraphEdgeArgs(spawn, initialize)));
            AssertOk(Call("unity_open_mcp_vfx_context_connect",
                GraphEdgeArgs(initialize, update)));

            var blockOutput = AssertOk(Call("unity_open_mcp_vfx_block_add",
                "\"asset_path\":" + Json(graphPath) +
                ",\"context_id\":" + Json(update) +
                ",\"block_type\":\"Gravity\""));
            var block = ReadId(blockOutput, "blockId");
            AssertCode("vfx_property_not_found",
                "unity_open_mcp_vfx_block_set_property",
                "\"asset_path\":" + Json(graphPath) +
                ",\"block_id\":" + Json(block) +
                ",\"property\":\"not_a_serialized_field\",\"value_json\":\"false\"," +
                "\"paths_hint\":[" + Json(graphPath) + "]");
            AssertOk(Call("unity_open_mcp_vfx_block_set_input",
                "\"asset_path\":" + Json(graphPath) +
                ",\"block_id\":" + Json(block) +
                ",\"input_name\":\"Force\",\"value_json\":\"[0,-5,0]\""));
            AssertOk(Call("unity_open_mcp_vfx_block_set_property",
                "\"asset_path\":" + Json(graphPath) +
                ",\"block_id\":" + Json(block) +
                ",\"property\":\"m_UICollapsed\",\"value_json\":\"false\""));
            AssertOk(Call("unity_open_mcp_vfx_block_edit",
                "\"asset_path\":" + Json(graphPath) +
                ",\"block_selector\":\"Gravity\",\"property\":\"m_UICollapsed\"," +
                "\"value_json\":\"true\""));

            // Context-level settings (VFXBasicSpawner.loopDuration / loopCount
            // are LoopMode enums). Accept the member name AND the ordinal, and
            // refuse an unknown setting name with a structured error rather than
            // the generic block-only "not found".
            AssertCode("vfx_setting_not_found",
                "unity_open_mcp_vfx_context_set_property",
                "\"asset_path\":" + Json(graphPath) +
                ",\"context_id\":" + Json(spawn) +
                ",\"property\":\"not_a_vfx_setting\",\"value_json\":\"1\"," +
                "\"paths_hint\":[" + Json(graphPath) + "]");
            AssertOk(Call("unity_open_mcp_vfx_context_set_property",
                "\"asset_path\":" + Json(graphPath) +
                ",\"context_id\":" + Json(spawn) +
                ",\"property\":\"loopDuration\",\"value_json\":" + Json("Constant")));
            AssertOk(Call("unity_open_mcp_vfx_context_set_property",
                "\"asset_path\":" + Json(graphPath) +
                ",\"context_id\":" + Json(spawn) +
                ",\"property\":\"loopCount\",\"value_json\":\"1\""));

            var summary = AssertOk(Dispatch("unity_open_mcp_vfx_open",
                "\"asset_path\":" + Json(graphPath) + ",\"window\":\"none\"").Output);
            StringAssert.Contains("\"graphModel\"", summary);
            // The settings map is the read path that pairs with the write above.
            StringAssert.Contains("\"settings\":{", summary);
            StringAssert.Contains("\"loopDuration\":\"Constant\"", summary);
            StringAssert.Contains("\"loopCount\":\"Constant\"", summary);
            StringAssert.Contains(spawn, summary);
            StringAssert.Contains(initialize, summary);
            StringAssert.Contains(update, summary);
            StringAssert.Contains(block, summary);

            AssertOk(Call("unity_open_mcp_vfx_context_disconnect",
                GraphEdgeArgs(initialize, update)));
            AssertOk(Call("unity_open_mcp_vfx_block_remove",
                "\"asset_path\":" + Json(graphPath) + ",\"block_id\":" + Json(block)));
            AssertOk(Call("unity_open_mcp_vfx_context_remove",
                "\"asset_path\":" + Json(graphPath) + ",\"context_id\":" + Json(update)));
            AssertOk(Call("unity_open_mcp_vfx_save",
                "\"asset_path\":" + Json(graphPath)));
            AssertOk(Call("unity_open_mcp_vfx_close",
                "\"asset_path\":" + Json(graphPath) + ",\"save_first\":true"));
        }

        private string AddContext(string type, string position)
        {
            var output = AssertOk(Call("unity_open_mcp_vfx_context_add",
                "\"asset_path\":" + Json(graphPath) +
                ",\"context_type\":" + Json(type) +
                ",\"position\":" + Json(position)));
            return ReadId(output, "contextId");
        }

        private string Call(string tool, string arguments)
        {
            return Dispatch(tool, arguments + ",\"paths_hint\":[" + Json(graphPath) + "]").Output;
        }

        private static string TestEdgeArgs(string source, string destination)
        {
            return "\"asset_path\":" + Json("Assets/Test.vfx") +
                ",\"source_context_id\":" + Json(source) +
                ",\"destination_context_id\":" + Json(destination);
        }

        private string GraphEdgeArgs(string source, string destination)
        {
            return "\"asset_path\":" + Json(graphPath) +
                ",\"source_context_id\":" + Json(source) +
                ",\"destination_context_id\":" + Json(destination);
        }

        private static void AssertPaths(string tool, string arguments)
        {
            AssertCode("paths_hint_required", tool, arguments);
        }

        // 1.7.x reports a tool body that carries {"error":...} as a failed
        // dispatch, so a refusal is checked through the result and a success
        // through its output.
        private static ToolDispatchResult Dispatch(string tool, string arguments)
        {
            var result = BridgeToolRegistry.TryDispatch(tool, "{" + arguments + "}");
            Assert.IsNotNull(result);
            Assert.IsTrue(result.Success, result.ErrorMessage ?? result.Output);
            return result;
        }

        private static void AssertCode(string code, string tool, string arguments)
        {
            var result = BridgeToolRegistry.TryDispatch(tool, "{" + arguments + "}");
            Assert.IsNotNull(result);
            Assert.IsFalse(result.Success, "expected a refusal: " + code);
            Assert.AreEqual(code, result.ErrorCode, result.ErrorMessage);
        }

        private static string AssertOk(string output)
        {
            StringAssert.Contains("\"status\":\"ok\"", output, output);
            return output;
        }

        private static string ReadId(string output, string property)
        {
            var match = Regex.Match(output,
                "\\\"" + property + "\\\":\\\"(?<id>[^\\\"]+)\\\"");
            Assert.IsTrue(match.Success, $"No {property} in output: {output}");
            return match.Groups["id"].Value;
        }

        private static string Json(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }
}
#endif
