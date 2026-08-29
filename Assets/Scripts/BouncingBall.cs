using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// Makes a ball bounce around the room forever without losing energy.
    ///
    /// It uses a perfectly elastic, frictionless contact so the physics engine
    /// handles the bounce direction, and then re-normalizes the velocity every
    /// physics step so the speed never drifts down (or up) — energy stays constant.
    ///
    /// Attach to a ball that has a Rigidbody and a Collider (e.g. a Sphere). Gravity
    /// is turned off so it bounces freely in all directions. Spawn one at each of
    /// your spawn positions when the room loads.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BouncingBall : MonoBehaviour
    {
        [Tooltip("Constant speed the ball keeps at all times (units/second).")]
        [SerializeField] private float speed = 8f;

        [Tooltip("Pick a random launch direction. If off, uses Initial Direction.")]
        [SerializeField] private bool randomInitialDirection = true;

        [Tooltip("Launch direction when Random Initial Direction is off.")]
        [SerializeField] private Vector3 initialDirection = Vector3.forward;

        [Tooltip("Keep the ball moving in the horizontal plane only (no up/down bouncing).")]
        [SerializeField] private bool stayOnHorizontalPlane = false;

        [Header("Audio")]
        [Tooltip("Played each time the ball hits something.")]
        [SerializeField] private AudioClip bounceAudio;
        [Range(0f, 1f)] [SerializeField] private float bounceVolume = 1f;

        private Rigidbody _rb;
        private AudioSource _audioSource;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = false;
            _rb.linearDamping = 0f;      // no velocity damping (Unity 6: 'drag')
            _rb.angularDamping = 0f;     // (Unity 6: 'angularDrag')
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // no tunneling at speed
            _rb.constraints = RigidbodyConstraints.FreezeRotation; // keep all energy in movement, not spin

            // Perfectly elastic, frictionless contact so bounces don't bleed energy.
            var col = GetComponent<Collider>();
            if (col != null)
            {
                col.sharedMaterial = new PhysicsMaterial("BouncyBall")
                {
                    bounciness = 1f,
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Maximum,
                };
            }
            else
            {
                Debug.LogWarning($"BouncingBall on '{name}' has no Collider — it won't collide with anything.");
            }

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.loop = false;
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 1f; // 3D positional
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (bounceAudio != null && _audioSource != null)
                _audioSource.PlayOneShot(bounceAudio, bounceVolume);
        }

        private void Start()
        {
            Vector3 dir = randomInitialDirection ? Random.onUnitSphere : initialDirection;
            if (stayOnHorizontalPlane) dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            _rb.linearVelocity = dir.normalized * speed;
        }

        private void FixedUpdate()
        {
            Vector3 v = _rb.linearVelocity;
            if (stayOnHorizontalPlane) v.y = 0f;

            // If it ever stalls (e.g. wedged in a corner), give it a fresh direction.
            if (v.sqrMagnitude < 0.0001f)
            {
                v = stayOnHorizontalPlane
                    ? new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f)
                    : Random.onUnitSphere;
            }

            // Correct any solver drift: hold the speed exactly constant.
            _rb.linearVelocity = v.normalized * speed;
        }

        /// <summary>Optional: set speed/direction from a spawner right after Instantiate.</summary>
        public void Launch(Vector3 direction, float newSpeed)
        {
            speed = newSpeed;
            randomInitialDirection = false;
            initialDirection = direction;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            _rb.linearVelocity = direction.normalized * newSpeed;
        }
    }
}
