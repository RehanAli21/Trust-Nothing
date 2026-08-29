using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TrustNothing.EditorTools
{
    /// <summary>
    /// Combines all the wall cubes inside a maze container into a single mesh,
    /// preserving their exact current positions (so any manual edits are kept).
    /// This drops the maze from hundreds of draw calls / colliders to one each —
    /// important for the WebGL / low-memory target.
    ///
    /// The combined mesh is saved as an asset so it serializes into the prefab.
    /// One MeshCollider replaces the individual box colliders, so collision is
    /// unchanged.
    ///
    /// How to run:
    ///   1. Open room_8_maze_room in Prefab Mode (double-click the prefab).
    ///   2. Optionally select a single maze_# to combine just that one; otherwise
    ///      all four are combined.
    ///   3. Menu: Tools > Trust Nothing > Combine Maze Meshes.
    ///   4. Save the prefab (Ctrl+S). Re-bake lighting afterwards if you lightmap it.
    /// </summary>
    public static class MazeMeshCombiner
    {
        private const string MeshFolder = "Assets/3d_Models/Rooms/models/maze_meshes";

        [MenuItem("Tools/Trust Nothing/Combine Maze Meshes")]
        public static void Combine()
        {
            var mazes = ResolveMazeContainers();
            if (mazes == null || mazes.Count == 0)
            {
                Debug.LogError("MazeMeshCombiner: no maze containers found. Open room_8_maze_room " +
                               "in Prefab Mode (or select a maze_# / the room), then run again.");
                return;
            }

            if (!Directory.Exists(MeshFolder))
            {
                Directory.CreateDirectory(MeshFolder);
                AssetDatabase.Refresh();
            }

            int done = 0;
            foreach (var maze in mazes)
                if (CombineOne(maze)) done++;

            AssetDatabase.SaveAssets();
            if (mazes.Count > 0) MarkDirty(mazes[0]);
            Debug.Log($"MazeMeshCombiner: combined {done} maze(s). Save the prefab to keep the result.");
        }

        private static bool CombineOne(Transform maze)
        {
            var filters = new List<MeshFilter>();
            foreach (var mf in maze.GetComponentsInChildren<MeshFilter>(includeInactive: false))
                if (mf.sharedMesh != null) filters.Add(mf);

            if (filters.Count == 0)
            {
                Debug.LogWarning($"MazeMeshCombiner: '{maze.name}' has no meshes to combine, skipping.");
                return false;
            }

            // Grab a material to reuse (all wall cubes share one).
            Material material = null;
            var firstRenderer = filters[0].GetComponent<MeshRenderer>();
            if (firstRenderer != null) material = firstRenderer.sharedMaterial;

            // Build combine instances in the maze container's local space so the
            // merged object can sit at identity and still line up exactly.
            Matrix4x4 toLocal = maze.worldToLocalMatrix;
            var instances = new List<CombineInstance>(filters.Count);
            foreach (var mf in filters)
            {
                instances.Add(new CombineInstance
                {
                    mesh = mf.sharedMesh,
                    transform = toLocal * mf.transform.localToWorldMatrix,
                });
            }

            var combined = new Mesh
            {
                name = maze.name + "_combined",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, // allow >65k verts
            };
            combined.CombineMeshes(instances.ToArray(), mergeSubMeshes: true, useMatrices: true);
            combined.RecalculateBounds();

            // Every source cube shares the same [0,1] lightmap UVs, so after combining
            // they all overlap the same atlas region and the bake bleeds. Regenerate a
            // packed, non-overlapping lightmap UV set (uv2) for the merged mesh.
            var uvParams = new UnwrapParam
            {
                hardAngle = 88f,   // treat cube edges as hard seams
                angleError = 0.08f,
                areaError = 0.15f,
                packMargin = 0.01f, // gap between charts so they don't bleed into each other
            };
            Unwrapping.GenerateSecondaryUVSet(combined, uvParams);

            // Save the mesh as an asset so the prefab can reference it.
            string path = $"{MeshFolder}/{maze.name}_combined.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                // Overwrite in place so references survive a re-run.
                existing.Clear();
                EditorUtility.CopySerialized(combined, existing);
                combined = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(combined, path);
            }

            // Replace the children with a single combined object.
            for (int i = maze.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(maze.GetChild(i).gameObject);

            var go = new GameObject(maze.name + "_combined",
                typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            go.transform.SetParent(maze, worldPositionStays: false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.GetComponent<MeshFilter>().sharedMesh = combined;
            if (material != null) go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.GetComponent<MeshCollider>().sharedMesh = combined; // non-convex: fine for static walls
            go.isStatic = true;

            return true;
        }

        // --- Which containers to operate on -----------------------------------

        private static List<Transform> ResolveMazeContainers()
        {
            var result = new List<Transform>();

            // If a single maze_# is selected, just do that one.
            var sel = Selection.activeGameObject;
            if (sel != null && sel.name.StartsWith("maze_") && sel.name.Length <= 7)
            {
                result.Add(sel.transform);
                return result;
            }

            Transform root = FindRoom(sel);
            if (root == null) return result;

            for (int i = 1; i <= 4; i++)
            {
                var m = root.Find("maze_" + i);
                if (m != null) result.Add(m);
            }
            return result;
        }

        private static Transform FindRoom(GameObject sel)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.prefabContentsRoot.transform.Find("maze_1") != null)
                return stage.prefabContentsRoot.transform;

            if (sel != null)
            {
                Transform t = sel.transform;
                while (t != null)
                {
                    if (t.Find("maze_1") != null) return t;
                    t = t.parent;
                }
            }

            var byName = GameObject.Find("room_8_maze_room");
            return byName != null ? byName.transform : null;
        }

        private static void MarkDirty(Transform any)
        {
            EditorUtility.SetDirty(any.gameObject);
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) EditorSceneManager.MarkSceneDirty(stage.scene);
            else if (any.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(any.gameObject.scene);
        }
    }
}
