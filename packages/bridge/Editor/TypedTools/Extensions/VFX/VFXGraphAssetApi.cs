#if UNITY_OPEN_MCP_EXT_VFX
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    internal static class VFXGraphAssetApi
    {
        internal static bool TryClose(
            string assetPath, bool saveFirst, out string error, out int closedCount)
        {
            error = null;
            closedCount = 0;
            if (!VFXGraphAccess.TryLoad(assetPath, out var resource, out _, out error))
                return false;
            try
            {
                if (saveFirst && !VFXGraphAccess.TrySave(assetPath, out error))
                    return false;
                var type = VFXGraphAccess.ResolveEditor("UnityEditor.VFX.VFXViewWindow");
                if (type == null) return true;
                foreach (var window in FindWindows(type, resource))
                {
                    ((EditorWindow)window).Close();
                    closedCount++;
                }
                return true;
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_close_failed", exception, out error);
            }
        }

        private static IEnumerable<UnityEngine.Object> FindWindows(Type type, object resource)
        {
            foreach (var candidate in Resources.FindObjectsOfTypeAll(type))
            {
                var displayed = VFXGraphAccess.FindProperty(type, "displayedResource")
                    ?.GetValue(candidate);
                if (ReferenceEquals(displayed, resource)) yield return candidate;
            }
        }
    }
}
#endif
