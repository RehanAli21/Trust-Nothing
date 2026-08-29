using UnityEngine;
using UnityEngine.SceneManagement;

namespace TrustNothing
{
    /// <summary>
    /// Manager for the whisper room. After a delay (default 5s) it spawns the monster
    /// directly behind the player, facing them — so when the player turns around, it's
    /// there. Attach to the whisper room root and assign the monster prefab.
    /// </summary>
    public class WhisperRoomManager : MonoBehaviour
    {
        [SerializeField] private GameObject monsterPrefab;
        [Tooltip("Seconds after the room loads before the monster appears.")]
        [SerializeField] private float spawnDelay = 5f;
        [Tooltip("How far behind the player the monster spawns.")]
        [SerializeField] private float distanceBehind = 4f;
        [SerializeField] private bool facePlayer = true;
        [Tooltip("Restart the room when the monster lands a hit on the player.")]
        [SerializeField] private bool restartOnHit = true;

        private float _timer;
        private bool _spawned;
        private ThirdPersonController _player;

        private void Update()
        {
            if (_spawned) return;

            _timer += Time.deltaTime;
            if (_timer < spawnDelay) return;

            if (_player == null) _player = FindAnyObjectByType<ThirdPersonController>();
            if (_player == null) return; // wait until we can find the player

            SpawnMonster();
        }

        private void SpawnMonster()
        {
            _spawned = true;

            if (monsterPrefab == null)
            {
                Debug.LogWarning($"WhisperRoomManager on '{name}': no monster prefab assigned.");
                return;
            }

            Transform p = _player.transform;
            Vector3 behind = p.position - p.forward * distanceBehind;
            behind.y = p.position.y; // keep it on the floor

            Quaternion rot = Quaternion.identity;
            if (facePlayer)
            {
                Vector3 toPlayer = p.position - behind;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.0001f) rot = Quaternion.LookRotation(toPlayer);
            }

            var monster = Instantiate(monsterPrefab, behind, rot);
            // Keep it in this room's scene so it unloads with the room.
            SceneManager.MoveGameObjectToScene(monster, gameObject.scene);

            // Restart the room when the monster hits the player.
            if (restartOnHit)
            {
                var mc = monster.GetComponentInChildren<MonsterController>();
                if (mc != null) mc.onAttack.AddListener(RestartRoom);
            }
        }

        private void RestartRoom()
        {
            if (GameManager.Instance != null) GameManager.Instance.RestartRoom();
        }
    }
}
