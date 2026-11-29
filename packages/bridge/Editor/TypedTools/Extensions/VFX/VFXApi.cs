// M20 Plan 7 / T20.7.2 — reflection surface over Unity.VisualEffectGraph.
//
// VFX Graph's editing API (UnityEditor.VFX: VFXGraph, VFXContext, VFXBlock,
// VFXSlot) is largely internal and the public surface is thinner than Shader
// Graph's. Rather than bind to one version's shape at compile time, this
// helper resolves the types/methods by reflection at call time and returns
// structured success/failure. The read paths (list / block summary) work over
// UnityEngine.VFX.VisualEffectAsset (a public runtime type), which makes them
// version-stable; the mutate path (block_edit) reflects over the editor graph
// model and degrades to a `vfx_api_unavailable` error when the surface differs.
//
// Every public tool method in VFXTools delegates here, so a future version
// change is fixed in ONE place. The helper never throws out of the tool path —
// exceptions are caught and converted.
//
// Unity-version dependency: tested against com.unity.visualeffectgraph as
// shipped with Unity 6. The runtime VisualEffectAsset type and its
// VisualEffectAssetInfo surface (name / bounds / culling) are stable; the
// editor graph model is internal and varies more.
#if UNITY_OPEN_MCP_EXT_VFX
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;
using UnityOpenMcpBridge;
using Object = UnityEngine.Object;

namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    // Reflection wrapper over Unity.VisualEffectGraph. All members are static
    // and best-effort; failures surface as (false, errorCode) tuples.
    internal static class VFXApi
    {
        // Cached assembly / type lookups. The VFX Graph package compiles to:
        //   runtime  → Unity.VisualEffectGraph.Runtime (VisualEffectAsset lives here)
        //   editor   → Unity.VisualEffectGraph.Editor (graph model lives here)
        private static readonly Assembly EditorAssembly = LoadEditorAssembly();
        // The VFX Graph editor window (internal to the package).
        private static readonly Type ViewWindowType =
            ResolveEditor("UnityEditor.VFX.UI.VFXViewWindow");

        private const BindingFlags AnyInstance =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const BindingFlags AnyStatic =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private static readonly Type VfxGraphType =
            ResolveEditor("UnityEditor.VFX.VFXGraph");

        private static Assembly LoadEditorAssembly()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name == "Unity.VisualEffectGraph.Editor") return asm;
            }
            // Fall back to a name-contains search in case the simple name differs.
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var n = asm.GetName().Name;
                if (n != null &&
                    (n.IndexOf("VisualEffectGraph", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("VFXGraph", StringComparison.OrdinalIgnoreCase) >= 0))
                    return asm;
            }
            return null;
        }

        private static Type ResolveEditor(string fullName)
        {
            if (EditorAssembly == null) return null;
            return EditorAssembly.GetType(fullName);
        }

        // =====================================================================
        // list — enumerate .vfx assets (version-stable, runtime types only)
        // =====================================================================

        // Build a list of every VisualEffectGraph (.vfx) asset under Assets/.
        // Uses AssetDatabase.FindAssets + the public runtime VisualEffectAsset
        // type, so this path is stable across package versions (no editor-model
        // reflection needed).
        public static List<VfxAssetInfo> ListVfxAssets(string filter, int maxResults)
        {
            var guids = AssetDatabase.FindAssets("t:VisualEffectAsset");
            var results = new List<VfxAssetInfo>();
            var filterLower = string.IsNullOrEmpty(filter) ? null : filter.ToLowerInvariant();
            for (int i = 0; i < guids.Length; i++)
            {
                if (results.Count >= maxResults) break;
                var assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(assetPath)) continue;
                if (!assetPath.EndsWith(".vfx", StringComparison.OrdinalIgnoreCase)) continue;
                if (filterLower != null &&
                    assetPath.ToLowerInvariant().IndexOf(filterLower, StringComparison.Ordinal) < 0)
                    continue;

                var info = new VfxAssetInfo
                {
                    AssetPath = assetPath,
                    Name = Path.GetFileNameWithoutExtension(assetPath),
                    FileSizeBytes = TryGetFileSize(assetPath),
                };
                // Best-effort: load the asset to read its name. VisualEffectAsset
                // exposes .name via UnityEngine.Object. Failure is non-fatal.
                try
                {
                    var asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(assetPath);
                    if (asset != null) info.AssetName = asset.name;
                }
                catch
                {
                    // Asset load can fail on broken/outdated graphs; keep the
                    // path/name from the GUID lookup and continue.
                }
                results.Add(info);
            }
            return results;
        }

        public struct VfxAssetInfo
        {
            public string AssetPath;
            public string Name;
            public string AssetName;
            public long FileSizeBytes;
        }

        private static long TryGetFileSize(string assetPath)
        {
            try
            {
                var fi = new FileInfo(assetPath);
                return fi.Exists ? fi.Length : 0;
            }
            catch
            {
                return 0;
            }
        }

        // =====================================================================
        // open — the VFX Graph editor window
        // =====================================================================

        // The VFX Graph windows showing the graph at `assetPath`.
        public static List<EditorWindow> OpenWindows(string assetPath)
        {
            var windows = new List<EditorWindow>();
            if (ViewWindowType == null || string.IsNullOrEmpty(assetPath)) return windows;
            IEnumerable all = null;
            try { all = ViewWindowType.GetMethod("GetAllWindows", AnyStatic, null, Type.EmptyTypes, null)?.Invoke(null, null) as IEnumerable; }
            catch { /* fall back to the loaded windows */ }
            all ??= Resources.FindObjectsOfTypeAll(ViewWindowType);
            foreach (var o in all)
            {
                var w = o as EditorWindow;
                if (w == null) continue;
                if (DisplayedPath(w) == assetPath) windows.Add(w);
            }
            return windows;
        }

        // The .vfx path a window currently displays (null when none).
        private static string DisplayedPath(object window)
        {
            var displayed = ViewWindowType?.GetProperty("displayedResource", AnyInstance);
            if (displayed == null || window == null) return null;
            try { return ResourcePath(displayed.GetValue(window)); }
            catch { return null; }
        }

        // The .vfx path of a window's VisualEffectResource (null when none).
        private static string ResourcePath(object resource)
        {
            if (resource == null) return null;
            if (resource is Object unityObject && unityObject != null)
            {
                var path = AssetDatabase.GetAssetPath(unityObject);
                if (!string.IsNullOrEmpty(path)) return path;
            }
            var asset = resource.GetType().GetProperty("asset", AnyInstance)?.GetValue(resource) as Object;
            return asset != null ? AssetDatabase.GetAssetPath(asset) : null;
        }

        // Open the graph in its VFX Graph window, or focus the window that
        // already shows it — what double-clicking the asset does
        // (AssetDatabase.OpenAsset runs the package's OnOpenAsset handler).
        // There are no Editor windows in batch mode, so it refuses there.
        public static bool TryOpenWindow(string assetPath, out bool reused, out EditorWindow window,
            out string error, out string message)
        {
            reused = false;
            window = null;
            error = null;
            message = null;
            if (Application.isBatchMode)
            {
                error = "editor_window_unavailable";
                message = "The Editor runs in batch mode and has no windows.";
                return false;
            }
            if (ViewWindowType == null)
            {
                error = "vfx_api_unavailable";
                message = "The installed com.unity.visualeffectgraph has no VFXViewWindow.";
                return false;
            }
            var before = OpenWindows(assetPath);
            reused = before.Count > 0;
            var asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
            try
            {
                // Unity 6.6 stopped routing AssetDatabase.OpenAsset into the VFX
                // window, so ask the package first and fall back to the generic
                // open for older versions.
                var opened = OpenWindowForAsset(asset);
                if (opened == null)
                {
                    AssetDatabase.OpenAsset(asset);
                }
                else if (DisplayedPath(opened) == null)
                {
                    LoadAssetInto(opened, asset);
                }
            }
            catch (Exception e)
            {
                foreach (var w in OpenWindows(assetPath))
                    if (!before.Contains(w)) w.Close();
                error = "window_open_failed";
                message = (e is TargetInvocationException t && t.InnerException != null ? t.InnerException : e).Message;
                return false;
            }
            var after = OpenWindows(assetPath);
            if (after.Count == 0)
            {
                error = "window_open_failed";
                message = "AssetDatabase.OpenAsset returned, but no VFX Graph window shows the graph.";
                return false;
            }
            window = after.Find(w => !before.Contains(w)) ?? after[0];
            window.Focus();
            return true;
        }

        // The package's own open path: GetWindow(VisualEffectAsset,
        // createIfNeeded: true), what the asset inspector's edit button calls.
        // It returns the window it found or created, or null when the package
        // has no such overload.
        private static object OpenWindowForAsset(Object asset)
        {
            if (ViewWindowType == null || asset == null) return null;
            foreach (var method in ViewWindowType.GetMethods(AnyStatic))
            {
                if (method.Name != "GetWindow") continue;
                var parameters = method.GetParameters();
                if (parameters.Length != 2 || parameters[0].ParameterType != asset.GetType()
                    || parameters[1].ParameterType != typeof(bool)) continue;
                try { return method.Invoke(null, new object[] { asset, true }); }
                catch { return null; }
            }
            return null;
        }

        // A freshly created window's displayedResource stays null until the
        // graph is loaded into it — the inspector's edit button calls exactly
        // this before the window shows anything.
        private static void LoadAssetInto(object window, Object asset)
        {
            if (window == null || asset == null) return;
            foreach (var method in window.GetType().GetMethods(AnyInstance))
            {
                if (method.Name != "LoadAsset") continue;
                var parameters = method.GetParameters();
                if (parameters.Length != 2
                    || !parameters[0].ParameterType.IsInstanceOfType(asset)) continue;
                try { method.Invoke(window, new[] { asset, null }); }
                catch { /* the resource loads on the next frame instead */ }
                return;
            }
        }

        // Close the graph's windows. The VFX window does not ask about unsaved
        // edits when it closes (they would be lost), so a window whose graph is
        // dirty is refused instead.
        public static bool TryCloseWindows(string assetPath, out int closed, out string error)
        {
            closed = 0;
            error = null;
            var windows = OpenWindows(assetPath);
            foreach (var w in windows)
            {
                if (HasUnsavedChanges(w))
                {
                    error = "graph_has_unsaved_changes";
                    return false;
                }
            }
            foreach (var w in windows)
            {
                w.Close();
                closed++;
            }
            return true;
        }

        // The window's graph is dirty (the window marks its title with '*').
        private static bool HasUnsavedChanges(EditorWindow window)
        {
            if (window.hasUnsavedChanges) return true;
            try
            {
                var view = window.GetType().GetProperty("graphView", AnyInstance)?.GetValue(window);
                var controller = view?.GetType().GetProperty("controller", AnyInstance)?.GetValue(view);
                if (controller?.GetType().GetProperty("graph", AnyInstance)?.GetValue(controller) is Object graph && graph != null)
                    return EditorUtility.IsDirty(graph);
            }
            catch { /* fall back to the title */ }
            var title = window.titleContent?.text;
            return title != null && title.EndsWith("*", StringComparison.Ordinal);
        }

        // =====================================================================
        // block summary — parsed from the .vfx asset's metadata (stable read)
        // =====================================================================

        // Build a structured summary (block/context counts, exposed properties)
        // for a .vfx asset. Reads the asset via the public runtime type where
        // possible and falls back to a lightweight scan of the serialized graph
        // text. This read path is version-stable: VisualEffectAsset is public,
        // and the serialized file format is the editor's own round-trip.
        public static void BuildBlockSummary(
            string assetPath,
            out int contextCount,
            out int blockCount,
            out int propertyCount,
            out string propertiesJson,
            out string parseWarning)
        {
            contextCount = 0;
            blockCount = 0;
            propertyCount = 0;
            propertiesJson = "[]";
            parseWarning = null;

            // Exposed properties + exact context / block counts come from the
            // editor graph model. The text scan below is the fallback for when
            // that model cannot be reached: VisualEffectAsset exposes no
            // reflectable property catalogue (the `info`/`m_AssetInfo` probe
            // never resolved on any shipped version, so every graph reported
            // propertyCount 0), and the parameter nodes live in the editor model.
            try
            {
                ScanGraphStructure(assetPath, out contextCount, out blockCount);
                if (VFXGraphAccess.TryLoad(assetPath, out _, out var graph, out _))
                {
                    var models = VFXGraphAccess.EnumerateModels(graph).ToArray();
                    contextCount = models.Count(model =>
                        VFXGraphAccess.ContextType.IsInstanceOfType(model));
                    blockCount = models.Count(model =>
                        VFXGraphAccess.BlockType.IsInstanceOfType(model));
                    propertiesJson = VFXGraphAccess.BuildExposedPropertiesJson(
                        graph, out propertyCount);
                }
            }
            catch (Exception e)
            {
                if (parseWarning == null)
                    parseWarning = $"Block/context scan failed: {e.Message}";
            }
        }

        // Lightweight scan of the serialized .vfx for block/context markers.
        // The serialized graph stores blocks and contexts as JSON entries with
        // stable type-name fragments; counting them gives an approximate
        // structural read.
        private static void ScanGraphStructure(
            string assetPath, out int contextCount, out int blockCount)
        {
            contextCount = 0;
            blockCount = 0;
            if (!File.Exists(assetPath)) return;
            string text;
            try { text = File.ReadAllText(assetPath); }
            catch { return; }

            // Count type-name fragments. The serialized graph uses "VFXContext"
            // and "VFXBlock" class-name strings; contexts are the outer nodes
            // (kVFXContextType*), blocks the inner (kVFXBlockType*). Counting
            // occurrences of the serialized type markers is approximate but
            // stable across versions.
            contextCount = CountOccurrences(text, "\"VFXContext\"");
            blockCount = CountOccurrences(text, "\"VFXBlock\"");
        }

        private static int CountOccurrences(string haystack, string needle)
        {
            int count = 0;
            int idx = 0;
            while (true)
            {
                idx = haystack.IndexOf(needle, idx, StringComparison.Ordinal);
                if (idx < 0) break;
                count++;
                idx += needle.Length;
            }
            return count;
        }

        // =====================================================================
        // block_edit (mutation — reflection over the editor graph model)
        // =====================================================================

        // Attempt a narrow block-property patch. VFX Graph's editor graph model
        // (VFXGraph → VFXContext → VFXBlock → VFXSlot) is internal, but
        // VFXGraphAccess loads it through VisualEffectResource and persists it
        // with the package's own write path, so no VFX Graph window is needed.
        // The selector picks the first block whose type name contains the
        // fragment; vfx_block_set_property with an exact block_id is stricter.
        public static bool TryEditBlock(
            string assetPath,
            string block_selector,
            string property,
            string value_json,
            out string error)
        {
            return VFXBlockApi.TryEditFirstMatching(
                assetPath, block_selector, property, value_json, out error, out _);
        }
    }
}
#endif
