using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace TrustNothing
{
    /// <summary>
    /// Minimal monster: idle by default. When the player comes within sight range it
    /// follows — playing the walking animation and looping the walking audio. Leaves
    /// the range → back to idle (walk audio stops). Attack behaviour will be added on
    /// top of this later.
    /// </summary>
    public class MonsterController : MonoBehaviour
    {
        [Header("Following")]
        [Tooltip("Turn following on/off.")]
        public bool followEnabled = true;
        [SerializeField] private float sightRange = 15f;
        [SerializeField] private bool requireLineOfSight = false;
        [SerializeField] private float eyeHeight = 1.6f;

        [Header("Respawn when lost")]
        [Tooltip("If the player escapes sight this long, teleport the monster behind them.")]
        [SerializeField] private bool respawnBehindWhenLost = false;
        [SerializeField] private float lostRespawnDelay = 5f;
        [SerializeField] private float respawnDistanceBehind = 4f;

        [Header("Attack range")]
        [Tooltip("When the player is this close, the monster stops all functionality.")]
        [SerializeField] private float attackRange = 2f;

        [Header("Arm hitboxes")]
        [SerializeField] private GameObject leftHand;
        [SerializeField] private GameObject rightHand;

        [Header("Movement")]
        [SerializeField] private float moveSpeed = 3.5f;
        [SerializeField] private float turnSpeed = 360f;

        [Header("Animator")]
        [SerializeField] private Animator animator;
        [SerializeField] private string walkingParam = "walking";
        [SerializeField] private string attackParam = "attack";

        [Header("Audio")]
        [SerializeField] private AudioClip walkAudio;
        [Range(0f, 1f)] [SerializeField] private float walkVolume = 1f;
        [Tooltip("Plays once when the monster reaches attack range.")]
        [SerializeField] private AudioClip preAttackAudio;
        [Tooltip("Played by an animation event when the attack misses.")]
        [SerializeField] private AudioClip missAudio;
        [Tooltip("Played when an arm hits the player.")]
        [SerializeField] private AudioClip hitAudio;
        [Range(0f, 1f)] [SerializeField] private float attackVolume = 1f;

        [Tooltip("Reserved for the attack step (not used yet).")]
        public UnityEvent onAttack;

        private bool _doNothing = false;

        private ThirdPersonController _target;
        private bool _hasWalkParam;
        private bool _hasAttackParam;
        private bool _walking;
        private bool _inAttackRange;
        private bool _hitWindowOpen;
        private bool _armHitLogged;
        private float _timeOutOfSight;
        private AudioSource _walkSource;
        private AudioSource _sfxSource;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            // We move by script, so root motion must be off or the clips drift the body.
            if (animator != null) animator.applyRootMotion = false;
            _hasWalkParam = HasParameter(animator, walkingParam);
            _hasAttackParam = HasParameter(animator, attackParam);

            _walkSource = gameObject.AddComponent<AudioSource>();
            _walkSource.loop = true;
            _walkSource.playOnAwake = false;
            _walkSource.spatialBlend = 1f; // 3D positional
            _walkSource.clip = walkAudio;
            _walkSource.volume = walkVolume;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.loop = false;
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 1f; // 3D positional

            SetupHand(leftHand);
            SetupHand(rightHand);
        }

        private void SetupHand(GameObject hand)
        {
            if (hand == null) return;
            var h = hand.GetComponent<MonsterHand>();
            if (h == null) h = hand.AddComponent<MonsterHand>();
            h.Init(this);
        }

        /// <summary>Called by a MonsterHand while its box overlaps the player.</summary>
        public void OnArmHit(string handName)
        {
            if (!_hitWindowOpen) return;      // only during the attack's hit window
            if (_armHitLogged) return;         // log once per attack
            _armHitLogged = true;

            if (!_doNothing) { return; }
            else
            {
                PlaySfx(hitAudio);
                Debug.Log($"Arm '{handName}' hit the player.");
                if (GameManager.Instance != null) GameManager.Instance.RestartRoom();
            }
        }

        private void Update()
        {
            if (_target == null)
            {
                _target = FindAnyObjectByType<ThirdPersonController>();
                if (_target == null) return;
            }

            if (_doNothing) return;

            Vector3 toTarget = _target.transform.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;

            // Once it reaches attack range it commits: stop all functionality (no
            // following, no movement) and it stays committed even if the player moves
            // away. Pre-attack sound + attack animation fire once on entering.
            if (_inAttackRange || dist <= attackRange)
            {
                _doNothing = true;
                SetWalking(false);
                if (!_inAttackRange)
                {
                    _inAttackRange = true;
                    PlaySfx(preAttackAudio);   // windup sound
                    SetAttacking(true);         // then start the attack animation
                    _hitWindowOpen = true;      // arm hits count from here...
                    _armHitLogged = false;
                }
                return;
            }

            if (!_doNothing && followEnabled && dist <= sightRange && CanSee(dist))
            {
                Vector3 dir = toTarget.normalized;
                transform.position += dir * (moveSpeed * Time.deltaTime);
                FaceDirection(dir);
                SetWalking(true);
                _timeOutOfSight = 0f; // player in sight
            }
            else
            {
                SetWalking(false); // idle

                // Player escaped sight — after a delay, reappear behind them.
                if (respawnBehindWhenLost)
                {
                    _timeOutOfSight += Time.deltaTime;
                    if (_timeOutOfSight >= lostRespawnDelay)
                    {
                        RespawnBehindPlayer();
                        _timeOutOfSight = 0f;
                    }
                }
            }
        }

        private void RespawnBehindPlayer()
        {
            if (_target == null) return;
            Transform p = _target.transform;
            Vector3 behind = p.position - p.forward * respawnDistanceBehind;
            behind.y = p.position.y;
            transform.position = behind;

            Vector3 toPlayer = p.position - behind;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toPlayer);
        }

        private bool CanSee(float dist)
        {
            if (!requireLineOfSight) return true;
            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Vector3 target = _target.transform.position + Vector3.up * 1f;
            Vector3 dir = target - eye;
            if (Physics.Raycast(eye, dir.normalized, out var hit, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
                return hit.collider.GetComponentInParent<ThirdPersonController>() != null;
            return true;
        }

        private void FaceDirection(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return;
            Quaternion look = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
        }

        private void SetWalking(bool walking)
        {
            if (_hasWalkParam) animator.SetBool(walkingParam, walking);

            if (walking == _walking) return; // only act on a change
            _walking = walking;

            if (walkAudio == null || _walkSource == null) return;
            if (walking) _walkSource.Play();
            else _walkSource.Stop();
        }

        private void SetAttacking(bool attacking)
        {
            if (_hasAttackParam) animator.SetBool(attackParam, attacking);
        }

        // --- Animation event hooks --------------------------------------------

        /// <summary>Animation event: closes the hit window and plays the miss-hit audio.</summary>
        public void AnimPlayMissAudio()
        {
            _hitWindowOpen = false; // ...until here
            PlaySfx(missAudio);
        }

        /// <summary>Animation event (end of attack): restart the monster's behaviour.</summary>
        public void AnimEndAttack()
        {
            RestartMonster();
        }

        // Un-commits the monster so it can follow and attack again (after a 2s delay).
        private void RestartMonster()
        {
            SetAttacking(false);
            SetWalking(false);

            StartCoroutine(RestartAfterDelay());
        }

        private IEnumerator RestartAfterDelay()
        {
            yield return new WaitForSeconds(1f);
            _inAttackRange = false; // un-commit so it can follow/attack again
            _doNothing = false;

            Debug.Log("monster restarted");
        }

        private void PlaySfx(AudioClip clip)
        {
            if (clip != null && _sfxSource != null) _sfxSource.PlayOneShot(clip, attackVolume);
        }

        private static bool HasParameter(Animator animator, string paramName)
        {
            if (animator == null || string.IsNullOrEmpty(paramName)) return false;
            foreach (var p in animator.parameters)
                if (p.name == paramName) return true;
            return false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, sightRange);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }
}
