using UnityEngine;
using UnityEngine.InputSystem;

namespace TrustNothing
{
    /// <summary>
    /// Third-person, Rigidbody-driven character controller for the hand-built
    /// Character prefab (Rigidbody + CapsuleCollider on the root, an Animator with
    /// "walking"/"running" bool parameters on the child model, and a camera parented
    /// under the model).
    ///
    /// Movement is relative to where the camera looks; the camera is a child of the
    /// body, so turning the body with the look input turns the view with it. Built
    /// on the new Input System with bindings defined in code, so it works with
    /// keyboard + mouse and a gamepad out of the box — just attach it to the
    /// Character root, no asset wiring needed.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ThirdPersonController : MonoBehaviour
    {
        [Header("Movement (units / second)")]
        [SerializeField] private float walkSpeed = 2.5f;
        [SerializeField] private float runSpeed = 6f;

        [Header("Turning")]
        [Tooltip("Degrees of yaw per pixel of mouse movement.")]
        [SerializeField] private float mouseSensitivity = 0.12f;
        [Tooltip("Degrees of yaw per second at full gamepad stick deflection.")]
        [SerializeField] private float stickTurnSpeed = 180f;

        [Header("Look up/down (pitch)")]
        [SerializeField] private float minPitch = -70f; // looking up
        [SerializeField] private float maxPitch = 70f;  // looking down
        [SerializeField] private bool invertY = false;

        [Header("Camera pitch dolly")]
        [Tooltip("Camera moves this far forward at full look-down. Looking up stays normal.")]
        [SerializeField] private float pitchDollyDistance = 2f;
        [Tooltip("Pitch angle treated as full dolly.")]
        [SerializeField] private float pitchDollyReference = 70f;

        [Header("Jump")]
        [SerializeField] private float jumpHeight = 1.2f;
        [Tooltip("Custom gravity while jumping — stronger than default = snappier rise.")]
        [SerializeField] private float gravity = -30f;
        [Tooltip("Extra gravity multiplier while falling — higher = faster drop.")]
        [SerializeField] private float fallMultiplier = 1.4f;

        [Header("Crouch")]
        [Tooltip("Capsule height while crouching (standing height is read from the collider).")]
        [SerializeField] private float crouchHeight = 1.3f;
        [Range(0.1f, 1f)] [SerializeField] private float crouchSpeedMultiplier = 0.5f;

        [Header("Toggle light (F)")]
        [SerializeField] private string lightBandName = "light_band";
        //[SerializeField] private string lightName = "light";

        [Header("Audio")]
        [SerializeField] private AudioClip walkAudio;
        [Range(0f, 1f)] [SerializeField] private float walkVolume = 1f;
        [SerializeField] private AudioClip runAudio;
        [Range(0f, 1f)] [SerializeField] private float runVolume = 1f;

        [Header("References (auto-found if left empty)")]
        [SerializeField] private Animator animator;
        [SerializeField] private Transform cameraTransform;

        /// <summary>Multiplies movement speed (e.g. the maze room sets this to 2).</summary>
        public float SpeedMultiplier { get; set; } = 1f;

        /// <summary>Mouse look sensitivity (settable from the options menu).</summary>
        public float MouseSensitivity { get => mouseSensitivity; set => mouseSensitivity = value; }
        /// <summary>Invert vertical look (settable from the options menu).</summary>
        public bool InvertY { get => invertY; set => invertY = value; }

        private Rigidbody _rb;
        private CapsuleCollider _capsule;
        private float _standHeight;
        private Vector3 _standCenter;

        private InputAction _moveAction;
        private InputAction _lookMouseAction;
        private InputAction _lookStickAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _crouchAction;
        private InputAction _toggleLightAction;

        private GameObject _lightBand;
        private GameObject _light;
        private AudioSource _walkSource;
        private bool _walkAudioOn;
        private AudioSource _runSource;
        private bool _runAudioOn;

        private Vector2 _moveInput;
        private bool _sprinting;
        private bool _crouching;
        private bool _jumpQueued;
        private bool _grounded;
        private float _pendingYaw;
        private float _pitch;
        private Quaternion _cameraBaseRotation;
        private Vector3 _cameraBaseLocalPos;

        private static readonly int WalkingHash = Animator.StringToHash("walking");
        private static readonly int RunningHash = Animator.StringToHash("running");
        private static readonly int JumpingHash = Animator.StringToHash("jumping");
        private static readonly int CrouchingHash = Animator.StringToHash("crouching");
        private bool _hasCrouchParam;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.constraints = RigidbodyConstraints.FreezeRotation; // we set yaw ourselves
            _rb.interpolation = RigidbodyInterpolation.Interpolate;

            _capsule = GetComponent<CapsuleCollider>();
            if (_capsule != null)
            {
                _standHeight = _capsule.height;
                _standCenter = _capsule.center;
            }

            if (animator == null) animator = GetComponentInChildren<Animator>();
            _hasCrouchParam = HasParameter(animator, "crouching");

            _walkSource = gameObject.AddComponent<AudioSource>();
            _walkSource.loop = true;
            _walkSource.playOnAwake = false;
            _walkSource.spatialBlend = 0f; // the player's own footsteps (2D)
            _walkSource.clip = walkAudio;
            _walkSource.volume = walkVolume;

            _runSource = gameObject.AddComponent<AudioSource>();
            _runSource.loop = true;
            _runSource.playOnAwake = false;
            _runSource.spatialBlend = 0f;
            _runSource.clip = runAudio;
            _runSource.volume = runVolume;

            _lightBand = FindDeepChild(transform, lightBandName)?.gameObject;
            //_light = FindDeepChild(transform, lightName)?.gameObject;
            if (cameraTransform == null)
            {
                var cam = GetComponentInChildren<Camera>();
                if (cam != null) cameraTransform = cam.transform;
            }
            // Pitch is applied relative to the camera's authored local rotation so we
            // don't clobber how the camera was positioned in the prefab.
            if (cameraTransform != null)
            {
                _cameraBaseRotation = cameraTransform.localRotation;
                _cameraBaseLocalPos = cameraTransform.localPosition;
            }

            BuildInputActions();
        }

        private void BuildInputActions()
        {
            // Move: WASD / arrow keys / gamepad left stick.
            _moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            _moveAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _moveAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _moveAction.AddBinding("<Gamepad>/leftStick");

            // Look is split so mouse (frame delta) and stick (rate) can be scaled differently.
            _lookMouseAction = new InputAction("LookMouse", InputActionType.Value, expectedControlType: "Vector2");
            _lookMouseAction.AddBinding("<Mouse>/delta");

            _lookStickAction = new InputAction("LookStick", InputActionType.Value, expectedControlType: "Vector2");
            _lookStickAction.AddBinding("<Gamepad>/rightStick");

            // Sprint: hold Left Shift or press the gamepad left stick.
            _sprintAction = new InputAction("Sprint", InputActionType.Button);
            _sprintAction.AddBinding("<Keyboard>/leftShift");
            _sprintAction.AddBinding("<Gamepad>/leftStickPress");

            // Jump: Space or gamepad South (A / cross).
            _jumpAction = new InputAction("Jump", InputActionType.Button);
            _jumpAction.AddBinding("<Keyboard>/space");
            _jumpAction.AddBinding("<Gamepad>/buttonSouth");

            // Crouch: hold Ctrl or gamepad East (B / circle).
            _crouchAction = new InputAction("Crouch", InputActionType.Button);
            _crouchAction.AddBinding("<Keyboard>/leftCtrl");
            _crouchAction.AddBinding("<Keyboard>/rightCtrl");
            _crouchAction.AddBinding("<Gamepad>/buttonEast");

            // Toggle the character light: F or gamepad North (Y / triangle).
            _toggleLightAction = new InputAction("ToggleLight", InputActionType.Button);
            _toggleLightAction.AddBinding("<Keyboard>/f");
            _toggleLightAction.AddBinding("<Gamepad>/buttonNorth");
        }

        private void OnEnable()
        {
            _moveAction?.Enable();
            _lookMouseAction?.Enable();
            _lookStickAction?.Enable();
            _sprintAction?.Enable();
            _jumpAction?.Enable();
            _crouchAction?.Enable();
            _toggleLightAction?.Enable();
        }

        private void OnDisable()
        {
            _moveAction?.Disable();
            _lookMouseAction?.Disable();
            _lookStickAction?.Disable();
            _sprintAction?.Disable();
            _jumpAction?.Disable();
            _crouchAction?.Disable();
            _toggleLightAction?.Disable();
        }

        private void OnDestroy()
        {
            // Code-created actions must be disposed and cleared, or the Input System
            // keeps them registered after this object is gone, which surfaces as a
            // MissingReferenceException.
            _moveAction?.Dispose();
            _lookMouseAction?.Dispose();
            _lookStickAction?.Dispose();
            _sprintAction?.Dispose();
            _jumpAction?.Dispose();
            _crouchAction?.Dispose();
            _toggleLightAction?.Dispose();
            _moveAction = _lookMouseAction = _lookStickAction = _sprintAction = null;
            _jumpAction = _crouchAction = _toggleLightAction = null;
        }

        private void Update()
        {
            if (_moveAction == null) return; // actions disposed

            _moveInput = _moveAction.ReadValue<Vector2>();
            _sprinting = _sprintAction.IsPressed();

            _crouching = _crouchAction.IsPressed();
            ApplyCrouch();
            if (_jumpAction.WasPressedThisFrame()) _jumpQueued = true;
            if (_toggleLightAction.WasPressedThisFrame()) ToggleLight();

            Vector2 mouse = _lookMouseAction.ReadValue<Vector2>();
            Vector2 stick = _lookStickAction.ReadValue<Vector2>();

            // Yaw (left/right) is accumulated and applied to the body in FixedUpdate.
            _pendingYaw += mouse.x * mouseSensitivity;
            _pendingYaw += stick.x * stickTurnSpeed * Time.deltaTime;

            // Pitch (up/down) rotates the camera only. Positive euler-X looks down,
            // so moving the mouse/stick up should decrease it.
            float sign = invertY ? -1f : 1f;
            _pitch -= sign * mouse.y * mouseSensitivity;
            _pitch -= sign * stick.y * stickTurnSpeed * Time.deltaTime;
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
            if (cameraTransform != null)
            {
                cameraTransform.localRotation = _cameraBaseRotation * Quaternion.Euler(_pitch, 0f, 0f);

                // Dolly the camera forward when looking down (normal when looking up),
                // so the body isn't in view when you look at your feet.
                float t = pitchDollyReference != 0f ? Mathf.Clamp01(_pitch / pitchDollyReference) : 0f;
                Vector3 pos = _cameraBaseLocalPos;
                pos.z += t * pitchDollyDistance;
                cameraTransform.localPosition = pos;
            }

            UpdateAnimator();
        }

        private void FixedUpdate()
        {
            // Apply accumulated yaw (camera is a child, so it turns with the body).
            if (Mathf.Abs(_pendingYaw) > 0.0001f)
            {
                _rb.MoveRotation(_rb.rotation * Quaternion.Euler(0f, _pendingYaw, 0f));
                _pendingYaw = 0f;
            }

            // Move relative to the direction the camera is facing (flattened to the ground).
            Vector3 forward = cameraTransform != null ? cameraTransform.forward : transform.forward;
            Vector3 right = cameraTransform != null ? cameraTransform.right : transform.right;
            forward.y = 0f; right.y = 0f;
            forward.Normalize(); right.Normalize();

            Vector3 dir = right * _moveInput.x + forward * _moveInput.y;
            if (dir.sqrMagnitude > 1f) dir.Normalize();

            float speed = (_crouching
                ? walkSpeed * crouchSpeedMultiplier
                : (_sprinting ? runSpeed : walkSpeed)) * SpeedMultiplier;
            Vector3 target = dir * speed;

            // Set horizontal velocity, leave vertical to gravity.
            Vector3 velocity = _rb.linearVelocity;
            velocity.x = target.x;
            velocity.z = target.z;

            _grounded = IsGrounded();

            // Snappy jump: add gravity on top of the Rigidbody's built-in gravity so
            // the total matches our custom (stronger) gravity, and fall even faster.
            float targetGravity = velocity.y < 0f ? gravity * fallMultiplier : gravity;
            velocity.y += (targetGravity - Physics.gravity.y) * Time.fixedDeltaTime;

            // Jump only when grounded and standing.
            if (_jumpQueued && _grounded && !_crouching)
                velocity.y = Mathf.Sqrt(2f * jumpHeight * -gravity);
            _jumpQueued = false;

            _rb.linearVelocity = velocity;
        }

        private bool IsGrounded()
        {
            if (_capsule == null) return true;
            // Ray from the capsule centre down to just past the feet. Starting inside
            // the capsule means it won't hit the player's own collider.
            Vector3 origin = transform.position + _capsule.center;
            float distance = _capsule.height * 0.5f + 0.15f;
            return Physics.Raycast(origin, Vector3.down, distance, ~0, QueryTriggerInteraction.Ignore);
        }

        private void ApplyCrouch()
        {
            if (_capsule == null) return;
            float targetHeight = _crouching ? crouchHeight : _standHeight;
            if (Mathf.Approximately(_capsule.height, targetHeight)) return;

            float feet = _standCenter.y - _standHeight * 0.5f; // keep the feet fixed
            _capsule.height = targetHeight;
            var c = _standCenter;
            c.y = feet + targetHeight * 0.5f;
            _capsule.center = c;
        }

        private void UpdateAnimator()
        {
            if (animator == null) return;
            bool moving = _moveInput.sqrMagnitude > 0.01f;
            // In the air we only want the jump animation, not walk/run.
            bool running = _grounded && moving && _sprinting && !_crouching;
            bool walking = _grounded && moving && !running;

            animator.SetBool(JumpingHash, !_grounded);
            animator.SetBool(RunningHash, running);
            animator.SetBool(WalkingHash, walking);
            SetWalkAudio(walking);
            SetRunAudio(running);
            if (_hasCrouchParam) animator.SetBool(CrouchingHash, _crouching);
        }

        private void SetWalkAudio(bool on)
        {
            if (on == _walkAudioOn) return; // only on a change
            _walkAudioOn = on;

            if (walkAudio == null || _walkSource == null) return;
            if (on) _walkSource.Play();  // walking animation activated
            else _walkSource.Stop();      // walking animation deactivated
        }

        private void SetRunAudio(bool on)
        {
            if (on == _runAudioOn) return; // only on a change
            _runAudioOn = on;

            if (runAudio == null || _runSource == null) return;
            if (on) _runSource.Play();  // running animation activated
            else _runSource.Stop();      // running animation deactivated
        }

        private void ToggleLight()
        {
            if (_lightBand != null) _lightBand.SetActive(!_lightBand.activeSelf);
            //if (_light != null) _light.SetActive(!_light.activeSelf);
        }

        private static bool HasParameter(Animator animator, string paramName)
        {
            if (animator == null) return false;
            foreach (var p in animator.parameters)
                if (p.name == paramName) return true;
            return false;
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
