using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TrustNothing
{
    /// <summary>
    /// Add this to a bouncing ball that should EXPLODE when it touches the player.
    /// Balls without this component just bounce off harmlessly.
    ///
    /// On contact with the character it: throws the character with an explosion
    /// force (the player really feels it), plays an optional effect, and restarts
    /// the room after a short delay (default 2s).
    ///
    /// Room restart: by default it reloads the current scene. If you build a room
    /// manager, subscribe to <see cref="RoomRestartRequested"/> and it will call
    /// that instead of reloading the scene directly.
    /// </summary>
    public class ExplodingBall : MonoBehaviour
    {
        [Header("Explosion force on the player")]
        [SerializeField] private float explosionForce = 15f;
        [SerializeField] private float explosionRadius = 10f;
        [SerializeField] private float upwardModifier = 1f;

        [Header("Camera shake felt by the player")]
        [SerializeField] private float shakeDuration = 0.6f;
        [SerializeField] private float shakeMagnitude = 0.4f;

        [Header("Restart")]
        [SerializeField] private float restartDelay = 2f;

        [Header("Optional")]
        [Tooltip("Effect spawned at the explosion point (particles etc.). Can be left empty.")]
        [SerializeField] private GameObject explosionEffect;
        [Tooltip("Sound played when the ball explodes.")]
        [SerializeField] private AudioClip explodeAudio;
        [Range(0f, 1f)] [SerializeField] private float explodeVolume = 1f;

        /// <summary>
        /// Raise-point for a room manager to handle the restart itself. If nothing is
        /// subscribed, the ball reloads the active scene.
        /// </summary>
        public static event Action RoomRestartRequested;

        private bool _exploded;
        private static bool _restartScheduled;

        /// <summary>Set the explosion effect from a spawner that adds this at runtime.</summary>
        public void SetExplosionEffect(GameObject effect) => explosionEffect = effect;

        /// <summary>Set the explode sound from a spawner that adds this at runtime.</summary>
        public void SetExplodeAudio(AudioClip clip, float volume)
        {
            explodeAudio = clip;
            explodeVolume = volume;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_exploded) return;

            var player = collision.collider.GetComponentInParent<ThirdPersonController>();
            if (player == null) return; // only explodes on the character

            Explode(player);
        }

        private void Explode(ThirdPersonController player)
        {
            _exploded = true;

            // Explosion sound first (independent source, so it finishes even though the
            // ball is hidden right after).
            if (explodeAudio != null)
                AudioSource.PlayClipAtPoint(explodeAudio, transform.position, explodeVolume);

            // Throw the character. The controller normally overwrites velocity every
            // physics step, so disable it first — otherwise the knockback is wiped.
            player.enabled = false;
            var playerRb = player.GetComponent<Rigidbody>();
            if (playerRb != null)
            {
                playerRb.AddExplosionForce(explosionForce, transform.position,
                    explosionRadius, upwardModifier, ForceMode.Impulse);
            }

            // Make the player feel the hit with a camera shake.
            var shake = player.GetComponentInChildren<CameraShake>();
            if (shake != null) shake.Shake(shakeDuration, shakeMagnitude);

            if (explosionEffect != null)
                Instantiate(explosionEffect, transform.position, Quaternion.identity);

            // Stop this ball and hide it (keep the object alive to run the timer).
            var mover = GetComponent<BouncingBall>();
            if (mover != null) mover.enabled = false;
            var rb = GetComponent<Rigidbody>();
            if (rb != null) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
            var rend = GetComponentInChildren<Renderer>();
            if (rend != null) rend.enabled = false;

            // Schedule exactly one restart even if several balls explode at once.
            if (!_restartScheduled)
            {
                _restartScheduled = true;
                StartCoroutine(RestartAfterDelay());
            }
        }

        private IEnumerator RestartAfterDelay()
        {
            yield return new WaitForSeconds(restartDelay);
            _restartScheduled = false;

            // Restart the room additively via the manager so the persistent base scene
            // (and the character) survive; fall back to a scene reload if none.
            if (GameManager.Instance != null)
                GameManager.Instance.RestartRoom();
            else if (RoomRestartRequested != null)
                RoomRestartRequested.Invoke();
            else
            {
                SceneManager.sceneLoaded += ClearGuardOnLoad;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }
        }

        private static void ClearGuardOnLoad(Scene scene, LoadSceneMode mode)
        {
            _restartScheduled = false;
            SceneManager.sceneLoaded -= ClearGuardOnLoad;
        }
    }
}
