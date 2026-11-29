#if UNITY_OPEN_MCP_EXT_VFX
using UnityEditor;

namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    internal static class VFXGraphAssetApi
    {
        internal static bool TryClose(
            string assetPath, bool saveFirst, out string error, out int closedCount)
        {
            error = null;
            closedCount = 0;
            if (!VFXGraphAccess.TryLoad(assetPath, out _, out _, out error)) return false;
            if (saveFirst && !VFXGraphAccess.TrySave(assetPath, out error)) return false;
            // Windows are matched by asset path, not by resource identity: the
            // resource a window displays is not the instance TryLoad hands back,
            // so an identity check finds no window and closes nothing.
            return VFXApi.TryCloseWindows(assetPath, out closedCount, out error);
        }
    }
}
#endif
