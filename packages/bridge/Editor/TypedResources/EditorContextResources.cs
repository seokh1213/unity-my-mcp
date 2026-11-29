using System;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityOpenMcpBridge.ObjectRefs;

namespace UnityOpenMcpBridge
{
    [BridgeResourceType]
    public sealed class EditorContextResources
    {
        private const int MaxHierarchyNodes = 500;
        private const int MaxHierarchyDepth = 8;
        private const int MaxComponentsPerObject = 16;

        [BridgeResource(
            "Editor selection",
            "unity-open-mcp://editor/selection",
            Description = "Current active object and bounded Unity Editor selection")]
        public string SelectionSnapshot()
        {
            var selected = Selection.objects ?? Array.Empty<UnityEngine.Object>();
            var sb = new StringBuilder(512);
            sb.Append("{\"status\":\"ok\",\"active\":");
            AppendObject(sb, Selection.activeObject);
            sb.Append(",\"count\":").Append(selected.Length);
            sb.Append(",\"objects\":[");
            var count = Math.Min(selected.Length, 100);
            for (var index = 0; index < count; index++)
            {
                if (index > 0) sb.Append(',');
                AppendObject(sb, selected[index]);
            }
            sb.Append("],\"truncated\":");
            BridgeJson.AppendJsonBool(sb, selected.Length > count);
            sb.Append('}');
            return sb.ToString();
        }

        [BridgeResource(
            "Scene hierarchy",
            "unity-open-mcp://scene/hierarchy",
            Description = "Flat bounded hierarchy snapshot across all loaded scenes")]
        public string SceneHierarchy()
        {
            var sb = new StringBuilder(8192);
            sb.Append("{\"status\":\"ok\",\"maxDepth\":")
                .Append(MaxHierarchyDepth)
                .Append(",\"maxNodes\":").Append(MaxHierarchyNodes)
                .Append(",\"nodes\":[");
            var count = 0;
            var truncated = false;
            for (var sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                var scene = SceneManager.GetSceneAt(sceneIndex);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    AppendHierarchyNode(
                        sb, root.transform, scene, null, 0,
                        ref count, ref truncated);
                    if (count >= MaxHierarchyNodes) break;
                }
                if (count >= MaxHierarchyNodes) break;
            }
            if (count >= MaxHierarchyNodes) truncated = true;
            sb.Append("],\"count\":").Append(count).Append(",\"truncated\":");
            BridgeJson.AppendJsonBool(sb, truncated);
            sb.Append('}');
            return sb.ToString();
        }

        [BridgeResource(
            "Recent durable jobs",
            "unity-open-mcp://jobs/recent",
            Description = "Twenty most recently created durable Unity Editor jobs")]
        public string RecentJobs()
        {
            var records = BridgeJobStore.List(null, 20);
            var sb = new StringBuilder(1024);
            sb.Append("{\"status\":\"ok\",\"count\":")
                .Append(records.Count).Append(",\"jobs\":[");
            for (var index = 0; index < records.Count; index++)
            {
                if (index > 0) sb.Append(',');
                sb.Append(BridgeJobStore.ToJson(records[index]));
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendHierarchyNode(
            StringBuilder sb,
            Transform transform,
            Scene scene,
            GameObject parent,
            int depth,
            ref int count,
            ref bool truncated)
        {
            if (count >= MaxHierarchyNodes || depth > MaxHierarchyDepth)
            {
                truncated = true;
                return;
            }
            if (count > 0) sb.Append(',');
            var gameObject = transform.gameObject;
            sb.Append('{');
            sb.Append("\"instanceId\":").Append(InstanceId.ToJson(gameObject));
            sb.Append(',');
            BridgeJson.AppendJsonStringField(sb, "name", gameObject.name);
            sb.Append(',');
            BridgeJson.AppendJsonStringField(sb, "scenePath", scene.path);
            sb.Append(",\"parentInstanceId\":");
            if (parent != null) sb.Append(InstanceId.ToJson(parent)); else sb.Append("null");
            sb.Append(",\"depth\":").Append(depth).Append(',');
            BridgeJson.AppendJsonBoolField(sb, "active", gameObject.activeInHierarchy);
            sb.Append(",\"layer\":").Append(gameObject.layer).Append(',');
            BridgeJson.AppendJsonStringField(sb, "tag", gameObject.tag);
            sb.Append(",\"componentTypes\":[");
            var componentsTruncated = AppendComponentTypes(sb, gameObject);
            sb.Append("],\"componentsTruncated\":");
            BridgeJson.AppendJsonBool(sb, componentsTruncated);
            sb.Append('}');
            count++;

            if (depth == MaxHierarchyDepth && transform.childCount > 0)
                truncated = true;
            for (var index = 0; index < transform.childCount; index++)
            {
                AppendHierarchyNode(
                    sb, transform.GetChild(index), scene, gameObject,
                    depth + 1, ref count, ref truncated);
                if (count >= MaxHierarchyNodes) break;
            }
        }

        private static bool AppendComponentTypes(StringBuilder sb, GameObject gameObject)
        {
            var components = gameObject.GetComponents<Component>();
            var emitted = 0;
            foreach (var component in components)
            {
                if (component == null || emitted >= MaxComponentsPerObject) continue;
                if (emitted > 0) sb.Append(',');
                BridgeJson.AppendJsonString(sb, component.GetType().FullName);
                emitted++;
            }
            return components.Length > emitted;
        }

        private static void AppendObject(StringBuilder sb, UnityEngine.Object value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }
            sb.Append('{');
            sb.Append("\"instanceId\":").Append(InstanceId.ToJson(value));
            sb.Append(',');
            BridgeJson.AppendJsonStringField(sb, "name", value.name);
            sb.Append(',');
            BridgeJson.AppendJsonStringField(sb, "type", value.GetType().FullName);
            sb.Append(',');
            BridgeJson.AppendJsonStringField(sb, "assetPath", AssetDatabase.GetAssetPath(value));
            sb.Append(',');
            BridgeJson.AppendJsonStringField(sb, "hierarchyPath", HierarchyPath(value));
            sb.Append('}');
        }

        private static string HierarchyPath(UnityEngine.Object value)
        {
            var transform = value is GameObject gameObject
                ? gameObject.transform
                : (value as Component)?.transform;
            if (transform == null) return null;
            var path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }
            return path;
        }
    }
}
