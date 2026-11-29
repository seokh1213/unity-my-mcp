using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityOpenMcpBridge.ObjectRefs
{
    public sealed class ObjectReference
    {
        public long InstanceId;
        public string GlobalId;
        public string TypeName;
        public string Name;
        public string HierarchyPath;
        public string AssetPath;
        public string AssetGuid;
        public long FileId;
        public string GameObjectPath;
        public long GameObjectId;
    }

    /// <summary>Single resolution and asset-path vocabulary shared by typed tools.</summary>
    public static class ObjectReferenceResolver
    {
        public static UnityEngine.Object Resolve(ObjectReference reference, out string error)
        {
            if (reference == null)
            {
                error = "Object reference is null.";
                return null;
            }

            var attempts = new List<string>();
            var targetType = ResolveType(reference.TypeName);
            var resolved = ResolveStableLocators(reference, targetType, attempts);
            if (resolved != null)
            {
                error = null;
                return resolved;
            }

            resolved = ResolveSceneLocators(reference, targetType, attempts);
            if (resolved != null)
            {
                error = null;
                return resolved;
            }

            error = "Object reference is stale or could not be resolved. Tried: " +
                (attempts.Count == 0 ? "no usable locator" : string.Join("; ", attempts)) +
                ". Re-acquire the object after a domain reload and retry.";
            return null;
        }

        public static bool TryNormalizeAssetPath(
            string input,
            string requiredExtension,
            out string normalized,
            out string error)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(input))
            {
                error = "Asset path is empty.";
                return false;
            }

            var raw = input.Trim().Replace('\\', '/');
            if (raw.StartsWith("/", StringComparison.Ordinal) ||
                (raw.Length > 1 && char.IsLetter(raw[0]) && raw[1] == ':'))
            {
                error = $"Asset path must be project-relative: '{raw}'.";
                return false;
            }
            if (raw.StartsWith("./", StringComparison.Ordinal)) raw = raw.Substring(2);
            var candidate = raw.Trim('/');
            var segments = candidate.Split('/');
            foreach (var segment in segments)
            {
                if (segment == "..")
                {
                    error = $"Asset path must not contain '..': '{candidate}'.";
                    return false;
                }
            }

            if (candidate.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
            {
                error = $"Asset path must be writable under Assets/: '{candidate}'.";
                return false;
            }
            if (!candidate.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                candidate = "Assets/" + candidate;
            else
                candidate = "Assets/" + candidate.Substring("Assets/".Length);

            if (!string.IsNullOrEmpty(requiredExtension) &&
                !candidate.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase))
            {
                error = $"Asset path must end with '{requiredExtension}': '{candidate}'.";
                return false;
            }

            normalized = candidate;
            error = null;
            return true;
        }

        private static UnityEngine.Object ResolveStableLocators(
            ObjectReference reference,
            Type targetType,
            List<string> attempts)
        {
            if (reference.InstanceId != 0)
            {
                attempts.Add($"instanceId={reference.InstanceId}");
                var byInstance = InstanceId.ToObject(reference.InstanceId);
                if (Matches(byInstance, targetType)) return byInstance;
            }

            // GUID + local file id is the most precise locator: it names one
            // sub-asset, while a global id can resolve to the main asset. Try
            // it before the global id so an atlas sprite comes back as the
            // sprite rather than its texture.
            var byGuid = ResolveGuid(reference, targetType, attempts);
            if (byGuid != null) return byGuid;

            if (!string.IsNullOrEmpty(reference.GlobalId))
            {
                attempts.Add($"globalId='{reference.GlobalId}'");
                if (GlobalObjectId.TryParse(reference.GlobalId, out var globalId))
                {
                    var byGlobal = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(globalId);
                    if (Matches(byGlobal, targetType)) return byGlobal;
                }
            }

            if (!string.IsNullOrEmpty(reference.AssetPath))
            {
                attempts.Add($"assetPath='{reference.AssetPath}'");
                if (TryNormalizeAssetPath(reference.AssetPath, null, out var path, out _))
                {
                    var byPath = LoadAsset(path, targetType);
                    if (byPath != null) return byPath;
                }
            }

            return null;
        }

        // A locator that resolves a different type means the handle is stale or
        // describes a sub-asset; falling through to the next locator beats
        // returning the wrong object.
        private static bool Matches(UnityEngine.Object candidate, Type targetType)
        {
            if (candidate == null) return false;
            return targetType == null || targetType.IsInstanceOfType(candidate);
        }

        private static UnityEngine.Object ResolveGuid(
            ObjectReference reference,
            Type targetType,
            List<string> attempts)
        {
            if (string.IsNullOrEmpty(reference.AssetGuid)) return null;
            attempts.Add(reference.FileId == 0
                ? $"assetGuid='{reference.AssetGuid}'"
                : $"assetGuid='{reference.AssetGuid}', fileId={reference.FileId}");
            var path = AssetDatabase.GUIDToAssetPath(reference.AssetGuid);
            if (string.IsNullOrEmpty(path)) return null;
            if (reference.FileId == 0) return LoadAsset(path, targetType);

            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long fileId) &&
                    fileId == reference.FileId &&
                    (targetType == null || targetType.IsInstanceOfType(asset)))
                    return asset;
            }
            return null;
        }

        private static UnityEngine.Object ResolveSceneLocators(
            ObjectReference reference,
            Type targetType,
            List<string> attempts)
        {
            if (!string.IsNullOrEmpty(reference.HierarchyPath))
            {
                attempts.Add($"hierarchyPath='{reference.HierarchyPath}'");
                var gameObject = FindByPath(reference.HierarchyPath);
                if (gameObject != null && (targetType == null || targetType == typeof(GameObject)))
                    return gameObject;
            }

            if (targetType != null && typeof(Component).IsAssignableFrom(targetType))
            {
                var parent = InstanceId.ToObject(reference.GameObjectId) as GameObject;
                if (parent == null && !string.IsNullOrEmpty(reference.GameObjectPath))
                    parent = FindByPath(reference.GameObjectPath);
                attempts.Add("component parent");
                if (parent != null) return parent.GetComponent(targetType);
            }

            if (!string.IsNullOrEmpty(reference.Name))
            {
                attempts.Add($"name='{reference.Name}'");
                var gameObject = FindByName(reference.Name);
                if (gameObject != null && (targetType == null || targetType == typeof(GameObject)))
                    return gameObject;
            }
            return null;
        }

        private static UnityEngine.Object LoadAsset(string path, Type targetType)
        {
            return targetType == null
                ? AssetDatabase.LoadMainAssetAtPath(path)
                : AssetDatabase.LoadAssetAtPath(path, targetType);
        }

        private static Type ResolveType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (UnityOpenMcpBridge.MetaTools.ExecuteCSharpTool.IsSnippetAssembly(assembly)) continue;
                try
                {
                    var type = assembly.GetType(typeName);
                    if (type != null) return type;
                }
                catch { }
            }
            return null;
        }

        private static GameObject FindByPath(string path)
        {
            var segments = path.Trim('/').Split('/');
            if (segments.Length == 0) return null;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name != segments[0]) continue;
                    var resolved = WalkPath(root.transform, segments, 1);
                    if (resolved != null) return resolved;
                }
            }
            return null;
        }

        private static GameObject WalkPath(Transform current, string[] segments, int index)
        {
            if (index >= segments.Length) return current.gameObject;
            foreach (Transform child in current)
            {
                if (child.name != segments[index]) continue;
                var resolved = WalkPath(child, segments, index + 1);
                if (resolved != null) return resolved;
            }
            return null;
        }

        private static GameObject FindByName(string name)
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    var found = FindNamedChild(root, name);
                    if (found != null) return found;
                }
            }
            return null;
        }

        private static GameObject FindNamedChild(GameObject gameObject, string name)
        {
            if (gameObject.name == name) return gameObject;
            foreach (Transform child in gameObject.transform)
            {
                var found = FindNamedChild(child.gameObject, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
