using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TrustNothing.EditorTools
{
    /// <summary>
    /// Procedurally fills the four empty maze containers (maze_1..maze_4) inside
    /// room_8_maze_room with four DIFFERENT mazes. Each maze is a "perfect" maze
    /// (every cell reachable from every other), and openings are carved so that the
    /// player spawn, the pattern_paper spot, and every door are all connected.
    ///
    /// Geometry (floor size, door / paper / spawn positions) is read from the actual
    /// objects, so nothing is hard-coded — re-run it any time the room changes.
    ///
    /// How to run:
    ///   1. Double-click room_8_maze_room.prefab to open it in Prefab Mode
    ///      (or drop an instance in the scene and select it).
    ///   2. Menu: Tools > Trust Nothing > Build Maze Room Mazes.
    ///   3. Save the prefab (Ctrl+S).
    /// Use "Clear Maze Room Mazes" to empty the containers again.
    /// </summary>
    public static class MazeRoomBuilder
    {
        // Tunables. Adjust here and re-run.
        private const float CellSize = 8f;    // corridor width and wall thickness
        private const float WallHeight = 8f;  // tall enough that you can't see over
        private const float Inset = 6f;        // gap kept from the perimeter walls

        [MenuItem("Tools/Trust Nothing/Build Maze Room Mazes")]
        public static void Build()
        {
            var root = FindRoom();
            if (root == null) return;

            Transform floor = root.Find("floor");
            if (floor == null || floor.GetComponent<Renderer>() == null)
            {
                Debug.LogError("MazeRoomBuilder: could not find a 'floor' child with a Renderer.");
                return;
            }

            Bounds area = floor.GetComponent<Renderer>().bounds;
            float minX = area.min.x + Inset, maxX = area.max.x - Inset;
            float minZ = area.min.z + Inset, maxZ = area.max.z - Inset;
            float floorTop = area.max.y;

            int cols = MakeOdd(Mathf.FloorToInt((maxX - minX) / CellSize));
            int rows = MakeOdd(Mathf.FloorToInt((maxZ - minZ) / CellSize));
            if (cols < 5 || rows < 5)
            {
                Debug.LogError($"MazeRoomBuilder: maze area too small for cell size {CellSize} (cols={cols}, rows={rows}).");
                return;
            }

            Material wallMat = FindWallMaterial(root);

            // Points every maze must connect: spawn, the paper, and each door.
            var connectPoints = new List<Vector3>();
            AddPoint(connectPoints, root.Find("player_spwan_pos"));
            AddPoint(connectPoints, root.Find("pattern_paper"));
            Transform doors = root.Find("doors");
            if (doors != null)
                foreach (Transform d in doors) connectPoints.Add(d.position);

            for (int i = 1; i <= 4; i++)
            {
                Transform maze = root.Find("maze_" + i);
                if (maze == null)
                {
                    Debug.LogWarning($"MazeRoomBuilder: 'maze_{i}' not found, skipping.");
                    continue;
                }

                ClearChildren(maze);
                bool[,] wall = GenerateMaze(cols, rows, seed: i * 7919);
                CarveConnections(wall, cols, rows, connectPoints, minX, minZ);
                InstantiateWalls(maze, wall, cols, rows, minX, minZ, floorTop, wallMat);
            }

            MarkDirty(root);
            Debug.Log("MazeRoomBuilder: built 4 mazes " +
                      $"({cols}x{rows} cells, cell size {CellSize}). Save the prefab to keep them.");
        }

        [MenuItem("Tools/Trust Nothing/Clear Maze Room Mazes")]
        public static void Clear()
        {
            var root = FindRoom();
            if (root == null) return;
            for (int i = 1; i <= 4; i++)
            {
                Transform maze = root.Find("maze_" + i);
                if (maze != null) ClearChildren(maze);
            }
            MarkDirty(root);
            Debug.Log("MazeRoomBuilder: cleared maze_1..maze_4.");
        }

        // --- Maze generation (recursive backtracker) --------------------------

        // Returns a grid where true = wall. Passage cells sit on odd indices; the
        // outer ring stays solid (openings are carved later for doors/spawn).
        private static bool[,] GenerateMaze(int cols, int rows, int seed)
        {
            var rng = new System.Random(seed);
            var wall = new bool[cols, rows];
            for (int x = 0; x < cols; x++)
                for (int z = 0; z < rows; z++)
                    wall[x, z] = true;

            var visited = new bool[cols, rows];
            var stack = new Stack<Vector2Int>();
            var start = new Vector2Int(1, 1);
            wall[start.x, start.y] = false;
            visited[start.x, start.y] = true;
            stack.Push(start);

            var dirs = new[] { new Vector2Int(2, 0), new Vector2Int(-2, 0), new Vector2Int(0, 2), new Vector2Int(0, -2) };

            while (stack.Count > 0)
            {
                Vector2Int c = stack.Peek();
                // Shuffle directions.
                for (int i = dirs.Length - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (dirs[i], dirs[j]) = (dirs[j], dirs[i]);
                }

                bool advanced = false;
                foreach (var d in dirs)
                {
                    var n = c + d;
                    if (n.x < 1 || n.x >= cols - 1 || n.y < 1 || n.y >= rows - 1) continue;
                    if (visited[n.x, n.y]) continue;

                    wall[c.x + d.x / 2, c.y + d.y / 2] = false; // knock out the wall between
                    wall[n.x, n.y] = false;
                    visited[n.x, n.y] = true;
                    stack.Push(n);
                    advanced = true;
                    break;
                }
                if (!advanced) stack.Pop();
            }
            return wall;
        }

        // Ensures each important point is joined to the (single) maze network by
        // opening a straight path from the point's cell to the nearest open cell.
        private static void CarveConnections(bool[,] wall, int cols, int rows,
            List<Vector3> points, float minX, float minZ)
        {
            foreach (var p in points)
            {
                int gx = Mathf.Clamp(Mathf.RoundToInt((p.x - minX) / CellSize - 0.5f), 0, cols - 1);
                int gz = Mathf.Clamp(Mathf.RoundToInt((p.z - minZ) / CellSize - 0.5f), 0, rows - 1);

                if (!wall[gx, gz]) continue; // already open

                Vector2Int near = NearestOpen(wall, cols, rows, gx, gz);
                // Straight L-shaped carve: along X, then along Z.
                int sx = (int)Mathf.Sign(near.x - gx);
                for (int x = gx; x != near.x; x += sx == 0 ? 1 : sx) { wall[x, gz] = false; if (sx == 0) break; }
                wall[near.x, gz] = false;
                int sz = (int)Mathf.Sign(near.y - gz);
                for (int z = gz; z != near.y; z += sz == 0 ? 1 : sz) { wall[near.x, z] = false; if (sz == 0) break; }
                wall[near.x, near.y] = false;
            }
        }

        private static Vector2Int NearestOpen(bool[,] wall, int cols, int rows, int gx, int gz)
        {
            Vector2Int best = new Vector2Int(1, 1);
            int bestDist = int.MaxValue;
            for (int x = 1; x < cols - 1; x++)
                for (int z = 1; z < rows - 1; z++)
                {
                    if (wall[x, z]) continue;
                    int dist = Mathf.Abs(x - gx) + Mathf.Abs(z - gz);
                    if (dist < bestDist) { bestDist = dist; best = new Vector2Int(x, z); }
                }
            return best;
        }

        // --- Instantiation ----------------------------------------------------

        private static void InstantiateWalls(Transform maze, bool[,] wall, int cols, int rows,
            float minX, float minZ, float floorTop, Material mat)
        {
            for (int x = 0; x < cols; x++)
            {
                for (int z = 0; z < rows; z++)
                {
                    if (!wall[x, z]) continue;

                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = "maze_wall";
                    go.transform.SetParent(maze, worldPositionStays: false);
                    go.transform.localScale = new Vector3(CellSize, WallHeight, CellSize);
                    go.transform.position = new Vector3(
                        minX + (x + 0.5f) * CellSize,
                        floorTop + WallHeight * 0.5f,
                        minZ + (z + 0.5f) * CellSize);
                    if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
                    go.isStatic = true;
                }
            }
        }

        // --- Helpers ----------------------------------------------------------

        private static Transform FindRoom()
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.prefabContentsRoot.name.Contains("maze"))
                return stage.prefabContentsRoot.transform;

            if (Selection.activeGameObject != null)
            {
                Transform t = Selection.activeGameObject.transform;
                while (t != null)
                {
                    if (t.name.Contains("maze_room") || t.Find("maze_1") != null) return t;
                    t = t.parent;
                }
            }

            var byName = GameObject.Find("room_8_maze_room");
            if (byName != null) return byName.transform;

            Debug.LogError("MazeRoomBuilder: open room_8_maze_room in Prefab Mode (double-click it) " +
                           "or select it in the scene, then run this again.");
            return null;
        }

        private static Material FindWallMaterial(Transform root)
        {
            Transform walls = root.Find("walls");
            if (walls != null)
            {
                var r = walls.GetComponentInChildren<Renderer>();
                if (r != null) return r.sharedMaterial;
            }
            return null;
        }

        private static void AddPoint(List<Vector3> list, Transform t)
        {
            if (t != null) list.Add(t.position);
        }

        private static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        private static int MakeOdd(int n) => (n % 2 == 0) ? n - 1 : n;

        private static void MarkDirty(Transform root)
        {
            EditorUtility.SetDirty(root.gameObject);
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
                EditorSceneManager.MarkSceneDirty(stage.scene);
            else if (root.gameObject.scene.IsValid())
                EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
        }
    }
}
