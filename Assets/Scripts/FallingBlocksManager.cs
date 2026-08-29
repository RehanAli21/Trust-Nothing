using System.Collections.Generic;
using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// Manager for room_5 (falling blocks). At load it attaches a <see cref="FallingBlock"/>
    /// to every cell in the "fall" group, so each of those blocks drops away when the
    /// player touches it. The "No_fall" blocks are left alone (the safe path).
    ///
    /// When the player drops below the floor (through a gap), the room restarts.
    ///
    /// Attach to the room_5 root, or anywhere above the "fall" and "floor" objects.
    /// </summary>
    public class FallingBlocksManager : MonoBehaviour
    {
        [Tooltip("Name of the group whose child blocks can fall.")]
        [SerializeField] private string fallGroupName = "fall";
        [SerializeField] private string floorName = "floor";

        [Header("How many of the fall group actually fall")]
        [Range(0f, 1f)] [SerializeField] private float fallFractionMin = 0.3f;
        [Range(0f, 1f)] [SerializeField] private float fallFractionMax = 0.5f;

        [Header("Fall motion")]
        [SerializeField] private float fallSpeed = 8f;
        [Tooltip("How far a block sinks before it is switched off.")]
        [SerializeField] private float dropDistance = 20f;

        [Header("Fall audio")]
        [Tooltip("Sound played when the player touches a falling block.")]
        [SerializeField] private AudioClip fallAudio;
        [Range(0f, 1f)] [SerializeField] private float fallVolume = 1f;

        [Header("Player fall")]
        [Tooltip("How far below the floor top counts as 'fell through' and respawns the player.")]
        [SerializeField] private float killDropBelowFloor = 3f;
        [SerializeField] private string spawnName = "player_spwan_pos";

        private float _killY;
        private ThirdPersonController _player;
        private Vector3 _spawnPos;
        private Quaternion _spawnRot;
        private bool _hasSpawn;

        private void Start()
        {
            var fall = FindDeepChild(transform.root, fallGroupName);
            if (fall != null)
            {
                // Only a random 30–50% of the group actually fall; the rest stay solid.
                var blocks = new List<Collider>(fall.GetComponentsInChildren<Collider>(true));
                Shuffle(blocks);
                float fraction = Random.Range(fallFractionMin, fallFractionMax);
                int fallCount = Mathf.RoundToInt(blocks.Count * fraction);

                for (int i = 0; i < fallCount; i++)
                {
                    var col = blocks[i];
                    var block = col.GetComponent<FallingBlock>();
                    if (block == null) block = col.gameObject.AddComponent<FallingBlock>();
                    block.Configure(fallSpeed, dropDistance, fallAudio, fallVolume);
                    // Must not be static, or the block can't be moved at runtime.
                    col.gameObject.isStatic = false;
                }
            }
            else
            {
                Debug.LogWarning($"FallingBlocksManager on '{name}': no '{fallGroupName}' group found.");
            }

            var floor = FindDeepChild(transform.root, floorName);
            var floorRend = floor != null ? floor.GetComponent<Renderer>() : null;
            float floorTop = floorRend != null ? floorRend.bounds.max.y : transform.position.y;
            _killY = floorTop - killDropBelowFloor;

            var spawn = FindDeepChild(transform.root, spawnName);
            if (spawn != null)
            {
                _spawnPos = spawn.position;
                _spawnRot = spawn.rotation;
                _hasSpawn = true;
            }
            else
            {
                Debug.LogWarning($"FallingBlocksManager on '{name}': no '{spawnName}' found for respawn.");
            }

            _player = FindAnyObjectByType<ThirdPersonController>();
        }

        private void Update()
        {
            if (_player == null)
            {
                _player = FindAnyObjectByType<ThirdPersonController>();
                return;
            }

            if (_hasSpawn && _player.transform.position.y < _killY)
                Respawn();
        }

        // Send the player back to the room's spawn point (no room restart).
        private void Respawn()
        {
            var rb = _player.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.position = _spawnPos;
                rb.rotation = _spawnRot;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            _player.transform.SetPositionAndRotation(_spawnPos, _spawnRot);
        }

        private static void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private static Transform FindDeepChild(Transform root, string childName)
        {
            foreach (Transform child in root)
            {
                if (child.name == childName) return child;
                var found = FindDeepChild(child, childName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
