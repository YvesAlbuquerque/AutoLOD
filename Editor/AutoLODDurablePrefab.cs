using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine;
using UnityObject = UnityEngine.Object;

namespace Unity.AutoLOD
{
    partial class AutoLOD
    {
        static readonly int durableMainThreadId = Thread.CurrentThread.ManagedThreadId;

        internal sealed class SavedPrefabReceipt
        {
            internal string PrefabPath, MeshPath, PrefabHash, MeshHash;
            internal int MeshCount;
        }

        static string HashSavedFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
            {
                if (stream.Length == 0) throw new IOException("Empty saved asset: " + path);
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            }
        }

        static void ValidateDurableMesh(Mesh mesh)
        {
            if (!mesh || mesh.vertexCount == 0 || mesh.subMeshCount == 0)
                throw new InvalidOperationException("Empty generated mesh");
            foreach (var v in mesh.vertices)
                if (float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                    float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z))
                    throw new InvalidOperationException("Nonfinite generated vertex");
            var indexCount = 0L;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                var indices = mesh.GetIndices(i);
                if (mesh.GetTopology(i) != MeshTopology.Triangles || indices.Length % 3 != 0 ||
                    indices.Any(index => index < 0 || index >= mesh.vertexCount))
                    throw new InvalidOperationException("Invalid generated triangle indices");
                indexCount += indices.Length;
            }
            if (indexCount == 0) throw new InvalidOperationException("Empty generated triangles");
        }

        static void ValidateSourceMeshes(GameObject prefab)
        {
            // Restrict to static mesh authoring; no arbitrary ExecuteAlways callbacks or other component side effects.
            if (prefab.GetComponentsInChildren<Component>(true).Any(c => !c || !(c is Transform || c is MeshFilter || c is MeshRenderer)))
                throw new InvalidOperationException("Only static Transform/MeshFilter/MeshRenderer components supported");
            var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (filters.Length == 0 || filters.Length != renderers.Length ||
                renderers.Any(r => !(r is MeshRenderer) || !r.enabled || !r.GetComponent<MeshFilter>()))
                throw new InvalidOperationException("Requires active static MeshFilter/MeshRenderer pairs only");
            foreach (var filter in filters)
            {
                for (var t = filter.transform; t != null; t = t.parent)
                {
                    if (!t.gameObject.activeSelf)
                        throw new InvalidOperationException("Inactive MeshFilter is unsupported");
                    if (t == prefab.transform) break;
                }
                var mesh = filter.sharedMesh;
                if (!filter.GetComponent<MeshRenderer>() || !mesh || !mesh.isReadable ||
                    mesh.blendShapeCount != 0 || mesh.bindposes.Length != 0 || mesh.boneWeights.Length != 0 ||
                    System.Text.Encoding.UTF8.GetByteCount(mesh.name) > 112)
                    throw new InvalidOperationException("Requires readable static mesh without skinning or blend shapes");
                var uvDimensions = new int[4];
                for (int c = 0; c < uvDimensions.Length; c++)
                {
                    var attribute = (UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + c);
                    if (mesh.HasVertexAttribute(attribute)) uvDimensions[c] = mesh.GetVertexAttributeDimension(attribute);
                }
                DurablePrefabEligibility.RequireSourceMesh(EditorUtility.IsPersistent(mesh), EditorUtility.IsDirty(mesh), uvDimensions);
                for (int c = 4; c < 8; c++)
                {
                    var values = new List<Vector4>(); mesh.GetUVs(c, values);
                    if (values.Count != 0) throw new InvalidOperationException("Unsupported UV5-UV8 on source mesh");
                }
                ValidateDurableMesh(mesh);
            }
            var authoredNames = prefab.GetComponentsInChildren<Transform>(true).Select(t => t.name);
            var generatedNames = filters.SelectMany(filter => Enumerable.Range(1, Math.Max(0, autoLODSettingsData.MaxLOD))
                .Select(level => string.Format("{0} LOD{1}", filter.sharedMesh.name, level)));
            DurablePrefabEligibility.RequireUniqueHierarchyNames(authoredNames, generatedNames);
        }

        static string RequireEditablePrefabPath(GameObject prefab)
        {
            var path = AssetDatabase.GetAssetPath(prefab);
            var root = Directory.GetParent(Application.dataPath).FullName;
            var full = DurablePrefabEligibility.RequireCanonicalAssetPath(root, path);
            DurablePrefabEligibility.RequireCanonicalAssetPath(root, path + ".meta");
            if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) || !File.Exists(full) ||
                !File.Exists(full + ".meta") || (File.GetAttributes(full) & FileAttributes.ReadOnly) != 0 ||
                (File.GetAttributes(full + ".meta") & FileAttributes.ReadOnly) != 0 || !AssetDatabase.IsOpenForEdit(path) ||
                prefab.GetComponentsInChildren<Component>(true).Any(c => !c || EditorUtility.IsDirty(c)) ||
                prefab.GetComponentsInChildren<Transform>(true).Any(t => EditorUtility.IsDirty(t.gameObject)))
                throw new InvalidOperationException("Requires editable Assets prefab: " + path);
            DurablePrefabEligibility.Require(AssetDatabase.LoadMainAssetAtPath(path) == prefab,
                prefab.GetComponentsInChildren<LODGroup>(true).Length);
            return path;
        }

        static void RequireUnusedMeshPath(string path)
        {
            var root = Directory.GetParent(Application.dataPath).FullName;
            var full = DurablePrefabEligibility.RequireCanonicalAssetPath(root, path);
            DurablePrefabEligibility.RequireCanonicalAssetPath(root, path + ".meta");
            DurablePrefabEligibility.RequireUnusedSidecar(full, AssetDatabase.AssetPathToGUID(path));
        }

        static void RequireUnchangedPrefab(GameObject prefab,string path,string hash,string meta)
        {
            if (RequireEditablePrefabPath(prefab) != path || EditorUtility.IsDirty(prefab) ||
                HashSavedFile(path) != hash || HashSavedFile(path + ".meta") != meta)
                throw new InvalidOperationException("Prefab changed during generation: " + path);
            ValidateSourceMeshes(prefab);
        }

        // Explicit opt-in, first-generation regular prefab only. No enclosing asset
        // editing transaction (imports must not be deferred), no scene object or
        // model importer changes. Partial output after a failed write is reported,
        // never deleted automatically. The caller must not run inside an asset-edit scope.
        internal static SavedPrefabReceipt GenerateAndSavePrefab(GameObject prefab)
        {
            if (Thread.CurrentThread.ManagedThreadId != durableMainThreadId)
                throw new InvalidOperationException("Must run on Unity editor main thread");
#if ENABLE_UNITYMESHSIMPLIFIER && UNITY_2020_3_OR_NEWER
            if (autoLODSettingsData.MeshSimplifierType != typeof(QuadricMeshSimplifier))
                throw new InvalidOperationException("Only CPU Quadric qualified for explicit path");
#else
            throw new NotSupportedException("Explicit saved path requires Quadric and scoped SaveAssetIfDirty");
#endif
            if (!prefab || PrefabUtility.GetPrefabAssetType(prefab) != PrefabAssetType.Regular ||
                !EditorUtility.IsPersistent(prefab) || EditorUtility.IsDirty(prefab))
                throw new InvalidOperationException("Requires clean regular prefab without LODs");
            var prefabPath = RequireEditablePrefabPath(prefab);
            var originalHash = HashSavedFile(prefabPath);
            var originalMeta = HashSavedFile(prefabPath + ".meta");
            ValidateSourceMeshes(prefab);
            var meshPath = GetLODAssetPath(prefab).Replace('\\', '/');
            RequireUnusedMeshPath(meshPath);

            var meshes = new List<Mesh>();
            GameObject instance = null;
            var preview = default(Scene);
            var stage = "instantiate";
            try
            {
                preview = EditorSceneManager.NewPreviewScene();
                if (!preview.IsValid()) throw new InvalidOperationException("Preview scene creation failed");
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, preview);
                if (!instance || instance.scene != preview) throw new InvalidOperationException("Prefab preview-scene instantiation failed");
                // No authored LODGroups may be silently removed. Recheck the actual instance.
                DurablePrefabEligibility.Require(true, instance.GetComponentsInChildren<LODGroup>(true).Length);
                ValidateSourceMeshes(instance);
                stage = "generate/apply";
                GenerateLODsCore(instance, meshes);
                if (meshes.Count == 0) throw new InvalidOperationException("No generated meshes");
                foreach (var mesh in meshes) ValidateDurableMesh(mesh);
                // First serialization follows mesh application rather than scheduling.
                stage = "pre-create recheck";
                RequireUnchangedPrefab(prefab,prefabPath,originalHash,originalMeta);
                RequireUnusedMeshPath(meshPath);
                stage = "create generated asset";
                AssetDatabase.CreateAsset(meshes[0], meshPath);
                stage = "add generated subassets";
                foreach (var mesh in meshes.Skip(1)) AssetDatabase.AddObjectToAsset(mesh, meshPath);
                foreach (var mesh in meshes)
                {
                    ValidateDurableMesh(mesh);
                    if (AssetDatabase.GetAssetPath(mesh) != meshPath ||
                        !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh, out string guid, out long localId) ||
                        string.IsNullOrEmpty(guid) || localId == 0)
                        throw new IOException("Generated mesh identity missing");
                    EditorUtility.SetDirty(mesh);
                }
stage = "scoped generated asset save";
#if UNITY_2020_3_OR_NEWER
                foreach (var mesh in meshes) AssetDatabase.SaveAssetIfDirty(mesh);
#endif
                if (meshes.Any(mesh => EditorUtility.IsDirty(mesh)))
                    throw new IOException("Generated asset remained dirty");
                var meshHash = HashSavedFile(meshPath);
                HashSavedFile(meshPath + ".meta");
                stage = "pre-prefab-save recheck";
                RequireUnchangedPrefab(prefab,prefabPath,originalHash,originalMeta);
                stage = "prefab save";
                var saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath, out bool success);
                if (!success || !saved || EditorUtility.IsDirty(saved))
                    throw new IOException("Prefab save failed or remained dirty");
                if (HashSavedFile(meshPath) != meshHash)
                    throw new IOException("Generated asset changed during prefab save");
                return new SavedPrefabReceipt { PrefabPath = prefabPath, MeshPath = meshPath,
                    PrefabHash = HashSavedFile(prefabPath), MeshHash = meshHash, MeshCount = meshes.Count };
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Durable prefab operation failed at " + stage + "; prefab=" + prefabPath + "; generated=" + meshPath + "; any partial output retained", ex);
            }
            finally
            {
                try
                {
                    if (instance) UnityObject.DestroyImmediate(instance);
                }
                finally
                {
                    try
                    {
                        if (preview.IsValid() && !EditorSceneManager.ClosePreviewScene(preview))
                            throw new InvalidOperationException("Durable cleanup failed: preview scene; prefab=" + prefabPath + "; generated=" + meshPath);
                    }
                    finally
                    {
                        foreach (var mesh in meshes)
                            if (mesh && !EditorUtility.IsPersistent(mesh)) UnityObject.DestroyImmediate(mesh);
                    }
                }
            }
        }

        // Cancellation only at item boundaries; never assert rollback. Independent
        // restart/hash/semantic validation is still required to qualify saved receipts.
        internal static void RunDurablePrefabBatch(Func<GameObject[]> getItems,
            Func<GameObject, int, int, bool> shouldCancel, Action<GameObject> beforeItem,
            List<SavedPrefabReceipt> receipts, out DurablePrefabBatchOutcome outcome)
        {
            DurablePrefabBatchRunner.Run(getItems, shouldCancel,
                item => { beforeItem?.Invoke(item); receipts.Add(GenerateAndSavePrefab(item)); },
                EditorUtility.ClearProgressBar, out outcome);
        }
    }
}
