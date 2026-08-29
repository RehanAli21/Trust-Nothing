using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TrustNothing
{
    /// <summary>
    /// Manager for balls_room. When the room loads it spawns a ball at each spawn
    /// position, and each ball randomly either gets the <see cref="ExplodingBall"/>
    /// component (dangerous) or not (harmless). The balls look identical, so the
    /// player can't tell which will explode — that's the trap.
    ///
    /// Attach to the balls_room root, assign the ball prefab, and point it at the
    /// object whose children mark the spawn positions.
    /// </summary>
    public class BallsRoomManager : MonoBehaviour
    {
        [Tooltip("Ball to spawn. Should have a Rigidbody, a Collider, and BouncingBall " +
                 "(but NOT ExplodingBall — that is added randomly at spawn time).")]
        [SerializeField] private GameObject ballPrefab;

        [Tooltip("Name of the object whose children are the ball spawn positions. " +
                 "It is found automatically under this room.")]
        [SerializeField] private string spawnPositionsName = "ball_spwan_positions";

        [Range(0f, 1f)]
        [Tooltip("Chance each ball is an exploding one.")]
        [SerializeField] private float explodingChance = 0.5f;

        [Tooltip("Explosion particle prefab, spawned only when an exploding ball is " +
                 "touched. Do NOT parent this to the ball prefab.")]
        [SerializeField] private GameObject explosionEffect;
        [Tooltip("Sound played when an exploding ball explodes.")]
        [SerializeField] private AudioClip explodeAudio;
        [Range(0f, 1f)] [SerializeField] private float explodeVolume = 1f;

        [Tooltip("Spawn automatically when the room loads.")]
        [SerializeField] private bool spawnOnStart = true;

        private readonly List<GameObject> _spawned = new List<GameObject>();

        private void Start()
        {
            if (spawnOnStart) SpawnBalls();
        }

        /// <summary>Clears the current balls and spawns a fresh randomized set.</summary>
        public void SpawnBalls()
        {
            if (ballPrefab == null)
            {
                Debug.LogWarning($"BallsRoomManager on '{name}': no ball prefab assigned.");
                return;
            }

            ClearBalls();

            foreach (Transform point in GetSpawnPoints())
            {
                if (point == null) continue;

                var ball = Instantiate(ballPrefab, point.position, Quaternion.identity);
                // Keep the ball in this room's scene so it unloads with the room on
                // restart (otherwise it can land in the persistent base scene and pile up).
                SceneManager.MoveGameObjectToScene(ball, gameObject.scene);

                // Randomly decide whether this ball explodes.
                if (Random.value < explodingChance && ball.GetComponent<ExplodingBall>() == null)
                {
                    var exploding = ball.AddComponent<ExplodingBall>();
                    exploding.SetExplosionEffect(explosionEffect);
                    exploding.SetExplodeAudio(explodeAudio, explodeVolume);
                }

                _spawned.Add(ball);
            }
        }

        /// <summary>Destroys every ball this manager spawned.</summary>
        public void ClearBalls()
        {
            foreach (var b in _spawned)
                if (b != null) Destroy(b);
            _spawned.Clear();
        }

        private List<Transform> GetSpawnPoints()
        {
            var list = new List<Transform>();

            Transform parent = FindDeepChild(transform, spawnPositionsName);

            if (parent == null)
            {
                Debug.LogWarning($"BallsRoomManager on '{name}': could not find a " +
                                 $"'{spawnPositionsName}' object for spawn positions.");
                return list;
            }

            foreach (Transform child in parent)
                list.Add(child);
            return list;
        }

        // Depth-first search for a descendant by name.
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

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            foreach (Transform point in GetSpawnPoints())
                if (point != null) Gizmos.DrawWireSphere(point.position, 0.5f);
        }
    }
}
