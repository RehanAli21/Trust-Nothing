using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TrustNothing
{
    /// <summary>
    /// Ambient voices for room_7 (large room). Every so often it plays ONE voice at a
    /// time (one-shot) from the voice position closest to the player, choosing a random
    /// clip. No two voices overlap — it waits for one to finish before the next.
    ///
    /// Attach to the large room root. Voice positions are the children of the
    /// "voices_positions" object; assign your voice clips to Voices.
    /// </summary>
    public class LargeRoomManager : MonoBehaviour
    {
        [SerializeField] private string voicesParentName = "voices_positions";
        [Tooltip("The voice clips; one is chosen at random each time.")]
        [SerializeField] private AudioClip[] voices;

        [Header("Timing (gap between voices)")]
        [SerializeField] private float minGap = 3f;
        [SerializeField] private float maxGap = 8f;

        [Range(0f, 1f)] [SerializeField] private float volume = 1f;
        [Tooltip("Voices stay at full volume within this distance (raise to make them louder).")]
        [SerializeField] private float voiceMinDistance = 20f;
        [SerializeField] private float voiceMaxDistance = 90f;

        [Header("Monster scare")]
        [Tooltip("Idle monster spawned at the 2nd-nearest voice position; disappears on the next voice.")]
        [SerializeField] private GameObject monsterPrefab;
        [Range(0f, 1f)] [SerializeField] private float monsterChance = 0.5f;

        private readonly List<Transform> _positions = new List<Transform>();
        private ThirdPersonController _player;
        private GameObject _currentMonster;
        private AudioSource _voiceSource;

        private void Start()
        {
            var parent = FindDeepChild(transform.root, voicesParentName);
            if (parent != null)
                foreach (Transform child in parent) _positions.Add(child);
            else
                Debug.LogWarning($"LargeRoomManager on '{name}': no '{voicesParentName}' found.");

            var voiceGo = new GameObject("VoiceSource");
            voiceGo.transform.SetParent(transform, false);
            _voiceSource = voiceGo.AddComponent<AudioSource>();
            _voiceSource.playOnAwake = false;
            _voiceSource.loop = false;
            _voiceSource.spatialBlend = 1f;                 // 3D positional
            _voiceSource.rolloffMode = AudioRolloffMode.Linear;
            _voiceSource.minDistance = voiceMinDistance;    // full volume within this radius
            _voiceSource.maxDistance = voiceMaxDistance;

            StartCoroutine(VoiceLoop());
        }

        private IEnumerator VoiceLoop()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(minGap, maxGap));

                if (voices == null || voices.Length == 0 || _positions.Count == 0) continue;

                if (_player == null) _player = FindAnyObjectByType<ThirdPersonController>();
                if (_player == null) continue;

                Transform pos = ClosestPosition(_player.transform.position);
                AudioClip clip = voices[Random.Range(0, voices.Length)];
                if (pos == null || clip == null) continue;

                // A new voice is playing → the previous scare monster disappears.
                if (_currentMonster != null) { Destroy(_currentMonster); _currentMonster = null; }

                // One-shot at the closest voice position (louder via minDistance).
                _voiceSource.transform.position = pos.position;
                _voiceSource.clip = clip;
                _voiceSource.volume = volume;
                _voiceSource.Play();

                // 50% of the time, an idle monster appears — at the 2nd-nearest position
                // (so the voice and the monster come from different spots).
                if (monsterPrefab != null && Random.value < monsterChance)
                {
                    Transform monsterPos = SecondClosestPosition(_player.transform.position, pos) ?? pos;
                    SpawnIdleMonster(monsterPos.position);
                }

                // Only one at a time: wait until it finishes before considering the next.
                yield return new WaitForSeconds(clip.length);
            }
        }

        private void SpawnIdleMonster(Vector3 position)
        {
            // Face the player if we can.
            Quaternion rot = Quaternion.identity;
            if (_player != null)
            {
                Vector3 toPlayer = _player.transform.position - position;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.01f) rot = Quaternion.LookRotation(toPlayer);
            }

            _currentMonster = Instantiate(monsterPrefab, position, rot);
            SceneManager.MoveGameObjectToScene(_currentMonster, gameObject.scene);

            // No functionality — just the idle animation.
            var mc = _currentMonster.GetComponentInChildren<MonsterController>();
            if (mc != null) mc.enabled = false;
        }

        private Transform ClosestPosition(Vector3 point)
        {
            Transform best = null;
            float bestDist = float.MaxValue;
            foreach (var t in _positions)
            {
                if (t == null) continue;
                float d = (t.position - point).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = t; }
            }
            return best;
        }

        // Nearest position that isn't 'exclude' (used to spawn the monster away from the voice).
        private Transform SecondClosestPosition(Vector3 point, Transform exclude)
        {
            Transform best = null;
            float bestDist = float.MaxValue;
            foreach (var t in _positions)
            {
                if (t == null || t == exclude) continue;
                float d = (t.position - point).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = t; }
            }
            return best;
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
