using System;
using System.IO;
using System.Collections.Generic;

namespace Unity.AutoLOD
{
    internal static class DurablePrefabEligibility
    {
        // Adapter supplies exact main-asset equality and GetComponentsInChildren(true).
        // This is deliberately fail-closed even for empty or disabled LODGroups.
        internal static void Require(bool isMainAsset, int existingLodGroups)
        {
            if (!isMainAsset)
                throw new InvalidOperationException("Requires the main prefab asset root");
            if (existingLodGroups != 0)
                throw new InvalidOperationException("Requires prefab without any existing LODGroup, including inactive children");
        }
        // The adapter supplies actual persistent/dirty state and UV1–4 dimensions (0 if absent).
        internal static void RequireSourceMesh(bool persistent, bool dirty, int[] uvDimensions)
        {
            if (!persistent || dirty)
                throw new InvalidOperationException("Requires a persisted clean source sharedMesh; save or discard changes first");
            if (uvDimensions == null || uvDimensions.Length != 4)
                throw new InvalidOperationException("Expected four source UV dimensions");
            foreach (var dimension in uvDimensions)
                if (dimension < 0 || dimension > 2)
                    throw new InvalidOperationException("Source UV1-UV4 dimensions greater than two are unsupported");
        }

        // Prefab replacement resolves GameObjects by name. Be conservative across the entire hierarchy,
        // including inactive objects, and reject any collision with the planned generated children.
        internal static void RequireUniqueHierarchyNames(IEnumerable<string> authored, IEnumerable<string> generated)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var name in authored)
                if (string.IsNullOrEmpty(name) || !names.Add(name))
                    throw new InvalidOperationException("Ambiguous duplicate or empty prefab hierarchy name: " + name);
            foreach (var name in generated)
                if (string.IsNullOrEmpty(name) || !names.Add(name))
                    throw new InvalidOperationException("Ambiguous generated LOD hierarchy name: " + name);
        }

        internal static string RequireCanonicalAssetPath(string projectRoot, string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                assetPath.Contains("\\") || assetPath.Split('/').AnySegmentUnsafe())
                throw new InvalidOperationException("Requires canonical Assets path: " + assetPath);
            var root = Path.GetFullPath(projectRoot);
            var assets = Path.GetFullPath(Path.Combine(root, "Assets"));
            var full = Path.GetFullPath(Path.Combine(root, assetPath));
            if (!full.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Asset path escapes project Assets: " + assetPath);
            for (var current = full; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                if (HasReparseAttribute(current))
                    throw new InvalidOperationException("Reparse point in asset path: " + current);
            }
            return full;
        }

        static bool HasReparseAttribute(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        static bool AnySegmentUnsafe(this string[] segments)
        {
            foreach (var s in segments)
                if (string.IsNullOrEmpty(s) || s == "." || s == ".." || s.EndsWith(".") || s.EndsWith(" ") ||
                    s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return true;
            return false;
        }

        internal static void RequireUnusedSidecar(string fullPath, string guid)
        {
            if (File.Exists(fullPath) || Directory.Exists(fullPath) ||
                File.Exists(fullPath + ".meta") || Directory.Exists(fullPath + ".meta") ||
                !string.IsNullOrEmpty(guid))
                throw new InvalidOperationException("Generated asset already exists: " + fullPath);
        }
    }
}
