using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// Moves the maze doors to new positions every N seconds (default 30). It finds the
    /// doors by the Door_[color] name prefix. By default the doors just swap among their
    /// own starting spots; if you assign a "Door Positions" object, the doors are placed
    /// at random distinct children of it instead.
    ///
    /// Attach to the maze scene root (e.g. maze_1_room_8). It only moves doors — nothing
    /// else about the maze changes.
    /// </summary>
    public class MazeDoorShuffler : MonoBehaviour
    {
        [SerializeField] private string doorPrefix = "Door_";
        [Tooltip("Optional: object whose children are candidate door spots. If empty, " +
                 "doors just swap among their own starting positions.")]
        [SerializeField] private Transform doorPositions;
        [SerializeField] private float interval = 30f;

        private readonly List<Transform> _doors = new List<Transform>();
        private readonly List<Vector3> _slots = new List<Vector3>();

        private void Start()
        {
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith(doorPrefix)) _doors.Add(t);

            if (doorPositions != null)
                foreach (Transform child in doorPositions) _slots.Add(child.position);
            else
                foreach (var d in _doors) _slots.Add(d.position); // their own spots

            if (_doors.Count == 0)
                Debug.LogWarning($"MazeDoorShuffler on '{name}': found no '{doorPrefix}' doors.");

            StartCoroutine(Loop());
        }

        private IEnumerator Loop()
        {
            while (true)
            {
                yield return new WaitForSeconds(interval);
                ShuffleDoors();
            }
        }

        private void ShuffleDoors()
        {
            if (_doors.Count == 0 || _slots.Count == 0) return;

            var slots = new List<Vector3>(_slots);
            Shuffle(slots);

            for (int i = 0; i < _doors.Count && i < slots.Count; i++)
            {
                var d = _doors[i];
                if (d == null) continue;
                d.position = new Vector3(slots[i].x, d.position.y, slots[i].z); // keep the door's height
            }
        }

        private static void Shuffle(IList<Vector3> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
