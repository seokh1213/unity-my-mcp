using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityOpenMcpBridge.ObjectRefs;
using UnityOpenMcpBridge.TypedTools;

namespace UnityOpenMcpBridge.MetaTools
{
    public sealed class RestrictedSceneObjectSnapshot
    {
        internal RestrictedSceneObjectSnapshot(GameObject gameObject)
        {
            Name = gameObject.name;
            Path = TypedTargets.HierarchyPath(gameObject);
            ScenePath = gameObject.scene.path;
            ObjectId = InstanceId.Of(gameObject).ToString(CultureInfo.InvariantCulture);
            ActiveSelf = gameObject.activeSelf;
            ActiveInHierarchy = gameObject.activeInHierarchy;
            Tag = gameObject.tag;
            Layer = gameObject.layer;
            ComponentTypes = gameObject.GetComponents<Component>()
                .Where(component => component != null)
                .Select(component => component.GetType().FullName ?? component.GetType().Name)
                .Take(64).ToArray();
        }

        public string Name { get; }
        public string Path { get; }
        public string ScenePath { get; }
        public string ObjectId { get; }
        public bool ActiveSelf { get; }
        public bool ActiveInHierarchy { get; }
        public string Tag { get; }
        public int Layer { get; }
        public string[] ComponentTypes { get; }
    }

    public sealed class RestrictedComponentSnapshot
    {
        internal RestrictedComponentSnapshot(Component component)
        {
            var type = component.GetType();
            Type = type.FullName ?? type.Name;
            GameObjectName = component.gameObject.name;
            GameObjectPath = TypedTargets.HierarchyPath(component.gameObject);
            ScenePath = component.gameObject.scene.path;
            ObjectId = InstanceId.Of(component).ToString(CultureInfo.InvariantCulture);
            Enabled = component is Behaviour behaviour ? behaviour.enabled : (bool?)null;
        }

        public string Type { get; }
        public string GameObjectName { get; }
        public string GameObjectPath { get; }
        public string ScenePath { get; }
        public string ObjectId { get; }
        public bool? Enabled { get; }
    }

    public sealed class RestrictedAssetSnapshot
    {
        internal RestrictedAssetSnapshot(string guid, string path, Type type)
        {
            Guid = guid;
            Path = path;
            Name = System.IO.Path.GetFileNameWithoutExtension(path);
            Type = type?.FullName ?? type?.Name;
        }

        public string Guid { get; }
        public string Path { get; }
        public string Name { get; }
        public string Type { get; }
    }

    public sealed class RestrictedSelectionSnapshot
    {
        internal RestrictedSelectionSnapshot(UnityEngine.Object target)
        {
            Name = target.name;
            Type = target.GetType().FullName ?? target.GetType().Name;
            ObjectId = InstanceId.Of(target).ToString(CultureInfo.InvariantCulture);
            AssetPath = AssetDatabase.GetAssetPath(target);
            HierarchyPath = target is GameObject gameObject
                ? TypedTargets.HierarchyPath(gameObject)
                : target is Component component
                    ? TypedTargets.HierarchyPath(component.gameObject)
                    : null;
        }

        public string Name { get; }
        public string Type { get; }
        public string ObjectId { get; }
        public string AssetPath { get; }
        public string HierarchyPath { get; }
    }

    public sealed class RestrictedEditorSnapshot
    {
        internal RestrictedEditorSnapshot()
        {
            IsPlaying = EditorApplication.isPlaying;
            IsPaused = EditorApplication.isPaused;
            IsCompiling = EditorApplication.isCompiling;
            UnityVersion = Application.unityVersion;
            ActiveScenePath = SceneManager.GetActiveScene().path;
            var scenes = new List<string>();
            for (var index = 0; index < SceneManager.sceneCount; index++)
            {
                var scene = SceneManager.GetSceneAt(index);
                if (scene.isLoaded) scenes.Add(scene.path);
            }
            OpenScenePaths = scenes.ToArray();
        }

        public bool IsPlaying { get; }
        public bool IsPaused { get; }
        public bool IsCompiling { get; }
        public string UnityVersion { get; }
        public string ActiveScenePath { get; }
        public string[] OpenScenePaths { get; }
    }

    public sealed class RestrictedCSharpQueryContext
    {
        private const int MaximumRowsPerSource = 1000;
        private const int MaximumRowsPerQuery = 2000;
        private int remainingRows = MaximumRowsPerQuery;

        public IReadOnlyList<RestrictedSceneObjectSnapshot> SceneObjects(
            string nameContains = null, int maxResults = 200)
        {
            var limit = Reserve(maxResults);
            if (limit == 0) return Array.Empty<RestrictedSceneObjectSnapshot>();
            var result = new List<RestrictedSceneObjectSnapshot>(limit);
            VisitSceneObjects(gameObject =>
            {
                if (!Contains(gameObject.name, nameContains)) return true;
                result.Add(new RestrictedSceneObjectSnapshot(gameObject));
                return result.Count < limit;
            });
            return result;
        }

        public IReadOnlyList<RestrictedComponentSnapshot> Components(
            string typeContains, int maxResults = 200)
        {
            var limit = Reserve(maxResults);
            if (limit == 0) return Array.Empty<RestrictedComponentSnapshot>();
            var result = new List<RestrictedComponentSnapshot>(limit);
            VisitSceneObjects(gameObject =>
            {
                foreach (var component in gameObject.GetComponents<Component>())
                {
                    if (component == null) continue;
                    var type = component.GetType();
                    if (!Contains(type.FullName ?? type.Name, typeContains)) continue;
                    result.Add(new RestrictedComponentSnapshot(component));
                    if (result.Count >= limit) return false;
                }
                return true;
            });
            return result;
        }

        public IReadOnlyList<RestrictedAssetSnapshot> Assets(
            string filter, int maxResults = 200)
        {
            var limit = Reserve(maxResults);
            if (limit == 0) return Array.Empty<RestrictedAssetSnapshot>();
            if (string.IsNullOrWhiteSpace(filter)) filter = "t:Object";
            var guids = AssetDatabase.FindAssets(filter);
            var result = new List<RestrictedAssetSnapshot>(Math.Min(limit, guids.Length));
            foreach (var guid in guids.Take(limit))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                result.Add(new RestrictedAssetSnapshot(
                    guid, path, AssetDatabase.GetMainAssetTypeAtPath(path)));
            }
            return result;
        }

        public IReadOnlyList<RestrictedSelectionSnapshot> Selection(int maxResults = 200)
        {
            var limit = Reserve(maxResults);
            if (limit == 0) return Array.Empty<RestrictedSelectionSnapshot>();
            return UnityEditor.Selection.objects.Where(target => target != null)
                .Take(limit).Select(target => new RestrictedSelectionSnapshot(target))
                .ToArray();
        }

        public RestrictedEditorSnapshot EditorState()
        {
            return new RestrictedEditorSnapshot();
        }

        private int Reserve(int requested)
        {
            var limit = Math.Max(1, Math.Min(requested, MaximumRowsPerSource));
            limit = Math.Min(limit, remainingRows);
            remainingRows -= limit;
            return Math.Max(0, limit);
        }

        private static bool Contains(string value, string filter)
        {
            return string.IsNullOrWhiteSpace(filter)
                || value.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void VisitSceneObjects(Func<GameObject, bool> visitor)
        {
            for (var sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                var scene = SceneManager.GetSceneAt(sceneIndex);
                if (!scene.isLoaded) continue;
                var stack = new Stack<Transform>(scene.GetRootGameObjects()
                    .Reverse().Select(root => root.transform));
                while (stack.Count > 0)
                {
                    var current = stack.Pop();
                    if (!visitor(current.gameObject)) return;
                    for (var child = current.childCount - 1; child >= 0; child--)
                        stack.Push(current.GetChild(child));
                }
            }
        }
    }
}
