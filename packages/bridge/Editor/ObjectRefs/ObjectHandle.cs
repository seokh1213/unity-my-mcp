using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityOpenMcpBridge.ObjectRefs
{
    /// <summary>
    /// Lightweight, serializable handle to a live <see cref="UnityEngine.Object"/>.
    ///
    /// Carries a canonical instance ID plus redundant fallback locators (type,
    /// name, hierarchy path, asset path/GUID) so the handle survives the LLM
    /// round-trip and degrades gracefully after domain reload — when instance
    /// IDs change, the path/name/asset locators allow re-acquisition without a
    /// full re-snapshot.
    ///
    /// Resolution priority:
    ///   1. objectId (instance ID)  — fast, canonical; invalidated by domain reload.
    ///   2. globalId                — survives reload for persistent/editor objects.
    ///   3. assetPath               — survives reload for persistent assets.
    ///   4. assetGuid + fileId       — identifies main assets and sub-assets.
    ///   5. path/component parent    — hierarchy fallback after reload.
    ///   6. name (GameObject)        — ambiguous under duplicates; last resort.
    ///
    /// The locator chain itself lives in ObjectReferenceResolver, shared with
    /// the typed tools' object-reference values, so a handle and a
    /// {"instance_id":…} field value resolve through one vocabulary.
    ///
    /// Translated to the bridge's hand-rolled JSON conventions (no Newtonsoft
    /// dependency).
    /// </summary>
    static class ObjectHandle
    {
        public const string ObjectIdKey = "objectId";
        public const string TypeKey = "type";
        public const string NameKey = "name";
        public const string PathKey = "path";
        public const string AssetPathKey = "assetPath";
        public const string AssetGuidKey = "assetGuid";
        public const string GameObjectPathKey = "gameObjectPath";
        public const string GameObjectIdKey = "gameObjectId";
        public const string GlobalIdKey = "globalId";
        public const string FileIdKey = "fileId";

        /// <summary>
        /// Serialize a live <see cref="UnityEngine.Object"/> into a JSON handle.
        /// Emits the canonical instance ID plus every available fallback locator
        /// so the handle can be re-acquired after domain reload.
        /// </summary>
        public static string Serialize(UnityEngine.Object obj)
        {
            if (obj == null) return "null";

            var sb = new StringBuilder(128);
            sb.Append('{');
            sb.Append('"').Append(ObjectIdKey).Append("\":").Append(InstanceId.ToJson(obj));
            sb.Append(",\"").Append(TypeKey).Append("\":\"").Append(Escape(obj.GetType().FullName)).Append('"');
            sb.Append(",\"").Append(NameKey).Append("\":\"").Append(Escape(obj.name)).Append('"');

            // Asset locators — survive domain reload for persistent assets.
            var assetPath = AssetDatabase.GetAssetPath(obj);
            if (!string.IsNullOrEmpty(assetPath))
            {
                sb.Append(",\"").Append(AssetPathKey).Append("\":\"").Append(Escape(assetPath)).Append('"');
                var guid = AssetDatabase.AssetPathToGUID(assetPath);
                if (!string.IsNullOrEmpty(guid))
                    sb.Append(",\"").Append(AssetGuidKey).Append("\":\"").Append(Escape(guid)).Append('"');
                // Local file id — names the sub-asset when several live in one
                // asset file (an atlas sprite, a prefab variant's parts).
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string _, out long fileId))
                    sb.Append(",\"").Append(FileIdKey).Append("\":").Append(fileId);
            }

            // Global object id — survives reload for persistent and editor
            // objects without an asset path (scene objects included). The Null
            // identifier stringifies to a non-empty "GlobalObjectId {...}" blob,
            // so test the identifier type instead of the string. The enum type
            // is internal, hence reflection.
            var globalId = GlobalObjectId.GetGlobalObjectIdSlow(obj);
            if (!IsNullGlobalId(globalId))
                sb.Append(",\"").Append(GlobalIdKey).Append("\":\"")
                    .Append(Escape(globalId.ToString())).Append('"');

            // GameObject / Component hierarchy locators — survive domain reload.
            if (obj is GameObject go)
            {
                var path = GetHierarchyPath(go);
                if (!string.IsNullOrEmpty(path))
                    sb.Append(",\"").Append(PathKey).Append("\":\"").Append(Escape(path)).Append('"');
            }
            else if (obj is Component comp)
            {
                var parentGo = comp.gameObject;
                var parentPath = GetHierarchyPath(parentGo);
                if (!string.IsNullOrEmpty(parentPath))
                    sb.Append(",\"").Append(GameObjectPathKey).Append("\":\"").Append(Escape(parentPath)).Append('"');
                sb.Append(",\"").Append(GameObjectIdKey).Append("\":").Append(InstanceId.ToJson(parentGo));
            }

            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// Resolve a handle to a live <see cref="UnityEngine.Object"/> using the
        /// priority-ordered locator chain. Returns null and sets <paramref name="error"/>
        /// with agent-actionable guidance when all locators fail.
        /// </summary>
        public static UnityEngine.Object Resolve(
            long instanceId,
            string typeName,
            string name,
            string path,
            string assetPath,
            string assetGuid,
            out string error,
            string gameObjectPath = null,
            long gameObjectId = 0)
        {
            return ObjectReferenceResolver.Resolve(new ObjectReference
            {
                InstanceId = instanceId,
                TypeName = typeName,
                Name = name,
                HierarchyPath = path,
                AssetPath = assetPath,
                AssetGuid = assetGuid,
                GameObjectPath = gameObjectPath,
                GameObjectId = gameObjectId,
            }, out error);
        }

        /// <summary>
        /// Resolve from a raw JSON handle string (e.g. an arg passed by the LLM).
        /// </summary>
        public static UnityEngine.Object ResolveJson(string handleJson, out string error)
        {
            if (string.IsNullOrEmpty(handleJson) || handleJson.Trim() == "null")
            {
                error = "Object handle is null.";
                return null;
            }

            // Bare integer → instance ID shorthand.
            var trimmed = handleJson.Trim();
            if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bareId))
            {
                return Resolve(bareId, null, null, null, null, null, out error);
            }

            var instanceId = JsonBody.GetLongFlexible(handleJson, ObjectIdKey, 0);
            if (instanceId == 0)
                instanceId = JsonBody.GetLongFlexible(handleJson, "instanceId", 0);
            // Selector aliasing (feedback-fable-31-07 §8): accept the snake_case
            // spellings used across the typed surface so a handle emitted as
            // {"objectId": N} can be fed back in as {"instance_id": N} or
            // {"object_id": N} without renaming.
            if (instanceId == 0)
                instanceId = JsonBody.GetLongFlexible(handleJson, "instance_id", 0);
            if (instanceId == 0)
                instanceId = JsonBody.GetLongFlexible(handleJson, "object_id", 0);

            var typeName = JsonBody.GetString(handleJson, TypeKey);
            if (typeName == null)
                typeName = JsonBody.GetString(handleJson, "$type");

            var name = JsonBody.GetString(handleJson, NameKey);
            var path = JsonBody.GetString(handleJson, PathKey);
            var assetPath = JsonBody.GetString(handleJson, AssetPathKey);
            var assetGuid = JsonBody.GetString(handleJson, AssetGuidKey);
            var gameObjectPath = JsonBody.GetString(handleJson, GameObjectPathKey);
            var gameObjectId = JsonBody.GetLongFlexible(handleJson, GameObjectIdKey, 0);
            var reference = new ObjectReference
            {
                InstanceId = instanceId,
                GlobalId = JsonBody.GetString(handleJson, GlobalIdKey),
                TypeName = typeName,
                Name = name,
                HierarchyPath = path,
                AssetPath = assetPath,
                AssetGuid = assetGuid,
                FileId = JsonBody.GetLongFlexible(handleJson, FileIdKey, 0),
                GameObjectPath = gameObjectPath,
                GameObjectId = gameObjectId,
            };
            return ObjectReferenceResolver.Resolve(reference, out error);
        }

        /// <summary>
        /// Check whether a parsed arg value looks like a serialised object handle.
        /// </summary>
        public static bool LooksLikeHandle(object value)
        {
            if (!(value is string s)) return false;
            var trimmed = s.TrimStart();
            return trimmed.StartsWith("{") && trimmed.Contains(ObjectIdKey);
        }

        private static bool IsNullGlobalId(GlobalObjectId globalId)
        {
            try
            {
                // identifierType is an int (0 = Null) in current Unity, so
                // comparing its string form with "Null" never matched and every
                // handle carried an unresolvable GlobalObjectId_V1-0-... blob.
                var property = typeof(GlobalObjectId).GetProperty(
                    "identifierType",
                    System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Instance);
                var value = property?.GetValue(globalId);
                if (value == null) return true;
                try { return System.Convert.ToInt64(value) == 0; }
                catch { return value.ToString() == "Null"; }
            }
            catch
            {
                return false;
            }
        }

        private static string GetHierarchyPath(GameObject go)
        {
            if (go == null) return "";
            var t = go.transform;
            if (t.parent == null) return go.name;
            var sb = new StringBuilder(64);
            sb.Append(go.name);
            var p = t.parent;
            while (p != null)
            {
                sb.Insert(0, '/');
                sb.Insert(0, p.name);
                p = p.parent;
            }
            return sb.ToString();
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder(s.Length + 4);
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append($"\\u{(int)c:X4}");
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
