using System;
using System.Collections.Generic;

namespace UnityOpenMcpBridge.ObjectRefs
{
    /// <summary>
    /// The one rule set for tool arguments that name an asset the call will
    /// create or overwrite. Reference lookups may be lenient (a bare
    /// "Materials/Foo.mat" can be understood as Assets/Materials/Foo.mat), but a
    /// write must land exactly where the caller said, so the Assets/ root is
    /// required here instead of being implied.
    /// </summary>
    public static class AssetWritePath
    {
        public const string AssetsRoot = "Assets/";

        public static bool TryNormalize(
            string input,
            string requiredExtension,
            out string normalized,
            out string error)
        {
            normalized = null;
            error = null;

            if (string.IsNullOrWhiteSpace(input))
            {
                error = "asset_path is required.";
                return false;
            }

            var raw = input.Trim().Replace('\\', '/');
            if (raw.StartsWith("/", StringComparison.Ordinal)
                || (raw.Length > 1 && raw[1] == ':'))
            {
                error = $"asset_path must be project-relative under Assets/: '{raw}'.";
                return false;
            }

            if (!raw.StartsWith(AssetsRoot, StringComparison.OrdinalIgnoreCase))
            {
                error = $"asset_path must start with 'Assets/': '{raw}'.";
                return false;
            }

            var segments = raw.Substring(AssetsRoot.Length).Split('/');
            var kept = new List<string>(segments.Length);
            foreach (var segment in segments)
            {
                if (segment.Length == 0 || segment == ".") continue;
                if (segment == "..")
                {
                    error = $"asset_path must not contain '..': '{raw}'.";
                    return false;
                }
                kept.Add(segment);
            }

            if (kept.Count == 0)
            {
                error = $"asset_path must name a file under Assets/: '{raw}'.";
                return false;
            }

            var candidate = AssetsRoot + string.Join("/", kept);

            // Callers keep using the string they passed after validation, so
            // accepted input must already be canonical (no "." or empty
            // segments, no backslashes, no surrounding spaces). Otherwise the
            // write would land at a different path than the one that was
            // checked.
            if (!string.Equals(candidate, input, StringComparison.Ordinal))
            {
                error = $"asset_path must be a normalized path; use '{candidate}'.";
                return false;
            }

            if (!string.IsNullOrEmpty(requiredExtension)
                && !candidate.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase))
            {
                error = $"asset_path must end with '{requiredExtension}': '{candidate}'.";
                return false;
            }

            normalized = candidate;
            return true;
        }

        /// <summary>
        /// True when the declared mutation scope actually contains the asset.
        /// A hint may name the asset itself or a folder above it; anything else
        /// means the gate would validate a different part of the project than
        /// the one this call writes.
        /// </summary>
        public static bool ScopeCovers(string[] pathsHint, string normalizedAssetPath)
        {
            if (pathsHint == null || pathsHint.Length == 0) return false;
            foreach (var hint in pathsHint)
            {
                if (string.IsNullOrWhiteSpace(hint)) continue;
                var scope = hint.Trim().Replace('\\', '/').TrimEnd('/');
                if (scope.Length == 0) continue;
                if (string.Equals(scope, normalizedAssetPath, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (normalizedAssetPath.StartsWith(scope + "/", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
