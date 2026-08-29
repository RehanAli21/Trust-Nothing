using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TrustNothing
{
    /// <summary>
    /// A moving hazard wall for lazor_room — a green "wall of chain". Two types:
    ///   • Sweep    — sweeps across the room from a side (left→right or right→left),
    ///                either crossing fully or stopping partway.
    ///   • Rotating — a wall through the centre of the room that spins around, so the
    ///                player has to time their run to reach any door.
    /// Touching the wall restarts the room.
    ///
    /// Attach to an empty GameObject under the lazor_room root. The wall mesh,
    /// collider and green material are built at runtime and sized to the room (read
    /// from the floor/ceiling). Assign your chain material to Wall Material any time.
    /// </summary>
    public class LazorWall : MonoBehaviour
    {
        public enum LazorType { Sweep, Rotating, Lines, MovingLines, Random }
        public enum SweepDirection { LeftToRight, RightToLeft, Random }
        public enum EndBehaviour { StopAtEnd, PingPong, Loop }

        [Header("Type")]
        [Tooltip("Random picks a side sweep, the rotating centre wall, or the lines grid.")]
        [SerializeField] private LazorType type = LazorType.Random;

        [Header("Sweep (from the sides)")]
        [SerializeField] private SweepDirection sweepDirection = SweepDirection.Random;
        [SerializeField] private EndBehaviour endBehaviour = EndBehaviour.PingPong;
        [SerializeField] private float sweepSpeed = 12f;
        [SerializeField] private bool randomizeTravel = true;
        [Range(0.05f, 1f)] [SerializeField] private float minTravel = 0.4f;
        [Range(0.05f, 1f)] [SerializeField] private float travelPercent = 1f; // used if not randomized

        [Header("Rotating (centre of room)")]
        [Tooltip("Degrees per second the centre wall spins.")]
        [SerializeField] private float rotateSpeed = 60f;

        [Header("Lines (random beams across the room)")]
        [Tooltip("How many lazor lines to place across the room.")]
        [SerializeField] private int lineCount = 8;
        [Tooltip("Thickness of each lazor line.")]
        [SerializeField] private float lineWidth = 0.3f;
        [Tooltip("Line endpoint height above the floor (min).")]
        [SerializeField] private float lineMinHeight = 0f;
        [Tooltip("Line endpoint height above the floor (max).")]
        [SerializeField] private float lineMaxHeight = 5f;
        [Tooltip("Lines stay at least this many degrees away from perfectly vertical/horizontal.")]
        [SerializeField] private float lineAngleMargin = 15f;

        [Header("Moving lines mode")]
        [Tooltip("How far each moving line travels up/down. Uses half of Line Count.")]
        [SerializeField] private float movingLineRange = 3f;
        [SerializeField] private float movingLineSpeed = 2f;

        [Header("Wall look / size")]
        [SerializeField] private float thickness = 1f;
        [SerializeField] private float inset = 1.5f; // keep clear of the perimeter walls
        [SerializeField] private Material wallMaterial; // optional; green generated if empty

        [Header("Audio")]
        [Tooltip("Looping sound played by each lazor object (3D positional).")]
        [SerializeField] private AudioClip lazorAudio;
        [Range(0f, 1f)] [SerializeField] private float lazorVolume = 1f;

        [Header("Restart")]
        [SerializeField] private float restartDelay = 1f;

        [Header("Room lookup")]
        [SerializeField] private string floorName = "floor";
        [SerializeField] private string ceilingName = "ceiling";

        private Vector3 _start, _end;
        private bool _forward = true;
        private bool _hit;
        private bool _rotating;
        private Mesh _cubeMesh;
        private Material _greenMaterial;
        private List<Transform> _movingLines;
        private List<Vector3> _movingLineBase;

        private void Start()
        {
            Bounds b = ComputeRoomBounds();

            // Random chance between a side sweep, the rotating centre wall, or lines.
            LazorType chosen = type;
            if (type == LazorType.Random)
            {
                int r = Random.Range(0, 3);
                chosen = r == 0 ? LazorType.Sweep : r == 1 ? LazorType.Rotating : LazorType.Lines;
            }

            if (chosen == LazorType.Rotating) SetupRotating(b);
            else if (chosen == LazorType.Lines) SetupLines(b);
            else if (chosen == LazorType.MovingLines) SetupMovingLines(b);
            else SetupSweep(b);
        }

        private void Update()
        {
            if (_rotating)
                transform.Rotate(0f, rotateSpeed * Time.deltaTime, 0f, Space.World);

            if (_movingLines != null)
            {
                for (int i = 0; i < _movingLines.Count; i++)
                {
                    if (_movingLines[i] == null) continue;
                    float offset = Mathf.Sin(Time.time * movingLineSpeed + i) * (movingLineRange * 0.5f);
                    _movingLines[i].position = _movingLineBase[i] + Vector3.up * offset;
                }
            }
        }

        // --- Sweep ------------------------------------------------------------

        private void SetupSweep(Bounds b)
        {
            b.Expand(-2f * inset); // keep clear of the perimeter walls

            SweepDirection dir = sweepDirection == SweepDirection.Random
                ? (Random.value < 0.5f ? SweepDirection.LeftToRight : SweepDirection.RightToLeft)
                : sweepDirection;

            // Wall stands upright, spanning depth (Z) and height (Y), thin along X.
            BuildVisual(new Vector3(thickness, b.size.y, b.size.z));

            float travel = randomizeTravel ? Random.Range(minTravel, 1f) : travelPercent;
            float half = thickness * 0.5f;
            if (dir == SweepDirection.LeftToRight)
            {
                float sx = b.min.x + half, ex = sx + travel * (b.size.x - thickness);
                _start = new Vector3(sx, b.center.y, b.center.z);
                _end = new Vector3(ex, b.center.y, b.center.z);
            }
            else
            {
                float sx = b.max.x - half, ex = sx - travel * (b.size.x - thickness);
                _start = new Vector3(sx, b.center.y, b.center.z);
                _end = new Vector3(ex, b.center.y, b.center.z);
            }

            transform.position = _start;
            StartCoroutine(MoveSweep());
        }

        private IEnumerator MoveSweep()
        {
            while (true)
            {
                Vector3 target = _forward ? _end : _start;
                while ((transform.position - target).sqrMagnitude > 0.0001f)
                {
                    transform.position = Vector3.MoveTowards(transform.position, target, sweepSpeed * Time.deltaTime);
                    yield return null;
                }

                switch (endBehaviour)
                {
                    case EndBehaviour.StopAtEnd:
                        yield break;
                    case EndBehaviour.Loop:
                        transform.position = _start;
                        break;
                    default: // PingPong
                        _forward = !_forward;
                        break;
                }
            }
        }

        // --- Rotating ---------------------------------------------------------

        private void SetupRotating(Bounds b)
        {
            b.Expand(-2f * inset); // keep clear of the perimeter walls

            // A long upright bar through the centre. Length spans the wider floor axis
            // so its ends sweep the room; the player passes when it points away.
            float length = Mathf.Max(b.size.x, b.size.z);
            BuildVisual(new Vector3(length, b.size.y, thickness));

            transform.position = b.center;
            _rotating = true;
        }

        // --- Lines ------------------------------------------------------------

        private void SetupLines(Bounds b)
        {
            float floorTop = PrepareLineContainer(out Material mat);
            for (int i = 0; i < lineCount; i++)
                CreateOneLine(b, floorTop, mat);
        }

        private void SetupMovingLines(Bounds b)
        {
            float floorTop = PrepareLineContainer(out Material mat);
            int count = Mathf.Max(1, lineCount / 2); // half the given count

            _movingLines = new List<Transform>(count);
            _movingLineBase = new List<Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                var go = CreateOneLine(b, floorTop, mat);
                if (go == null) continue;
                _movingLines.Add(go.transform);
                _movingLineBase.Add(go.transform.position);
            }
        }

        // Adds the shared kinematic Rigidbody (so child triggers report here), picks
        // the material, and returns the floor-top height used to place the lines.
        private float PrepareLineContainer(out Material mat)
        {
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            mat = wallMaterial != null ? wallMaterial : GreenMaterial();

            var floor = FindDeepChild(transform.root, floorName);
            var floorRend = floor != null ? floor.GetComponent<Renderer>() : null;
            return floorRend != null ? floorRend.bounds.max.y : 0f;
        }

        // Creates one beam that runs from a point on one wall to a point on another
        // wall, each end at its own height, avoiding axis-aligned directions.
        private GameObject CreateOneLine(Bounds b, float floorTop, Material mat)
        {
            Vector3 a = Vector3.zero, dir = Vector3.zero;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                int wallA = Random.Range(0, 4);
                int wallB = (wallA + 1 + Random.Range(0, 3)) % 4; // a different wall
                a = PointOnWall(wallA, b, floorTop + Random.Range(lineMinHeight, lineMaxHeight));
                Vector3 bPt = PointOnWall(wallB, b, floorTop + Random.Range(lineMinHeight, lineMaxHeight));
                dir = bPt - a;
                if (dir.sqrMagnitude > 0.01f && !IsNearAxis(dir)) break;
            }

            float length = dir.magnitude;
            Vector3 center = a + dir * 0.5f;
            Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            return CreateBeam(new Vector3(lineWidth, lineWidth, length), center, rot, mat);
        }

        // Point on one of the four perimeter walls (0=west,1=east,2=south,3=north).
        private static Vector3 PointOnWall(int wall, Bounds b, float y)
        {
            switch (wall)
            {
                case 0: return new Vector3(b.min.x, y, Random.Range(b.min.z, b.max.z));
                case 1: return new Vector3(b.max.x, y, Random.Range(b.min.z, b.max.z));
                case 2: return new Vector3(Random.Range(b.min.x, b.max.x), y, b.min.z);
                default: return new Vector3(Random.Range(b.min.x, b.max.x), y, b.max.z);
            }
        }

        private bool IsNearAxis(Vector3 dir)
        {
            float a = Mathf.Repeat(Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 180f);
            return a < lineAngleMargin
                || Mathf.Abs(a - 90f) < lineAngleMargin
                || a > 180f - lineAngleMargin;
        }

        private GameObject CreateBeam(Vector3 worldSize, Vector3 worldPos, Quaternion worldRot, Material mat)
        {
            var go = new GameObject("lazor_line");
            go.transform.SetParent(transform, false);

            Vector3 ps = transform.lossyScale;
            go.transform.localScale = new Vector3(worldSize.x / ps.x, worldSize.y / ps.y, worldSize.z / ps.z);
            go.transform.position = worldPos;
            go.transform.rotation = worldRot;

            go.AddComponent<MeshFilter>().sharedMesh = CubeMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            ConfigureLighting(mr);

            var col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;

            AddLazorAudio(go);
            return go;
        }

        // Make a runtime trap object receive baked lighting from the probe volume
        // (the runtime equivalent of "Receive Global Illumination = Light Probes").
        private static void ConfigureLighting(MeshRenderer mr)
        {
            mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        // --- Shared build -----------------------------------------------------

        private void BuildVisual(Vector3 worldSize)
        {
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(
                worldSize.x / parentScale.x, worldSize.y / parentScale.y, worldSize.z / parentScale.z);

            if (GetComponent<MeshFilter>() == null)
            {
                gameObject.AddComponent<MeshFilter>().sharedMesh = CubeMesh();
                var mr = gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterial = wallMaterial != null ? wallMaterial : GreenMaterial();
                ConfigureLighting(mr);
            }

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = true; // a lazor kills on touch, it doesn't block

            var rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            AddLazorAudio(gameObject);
        }

        private void AddLazorAudio(GameObject go)
        {
            if (lazorAudio == null) return;
            var src = go.AddComponent<AudioSource>();
            src.clip = lazorAudio;
            src.loop = true;
            src.playOnAwake = true;
            src.spatialBlend = 1f; // 3D positional
            src.volume = lazorVolume;
            src.Play();
        }

        private Material GreenMaterial()
        {
            if (_greenMaterial != null) return _greenMaterial;
            // Lit (not Unlit) so it responds to light probes / scene lighting — that
            // shading gradient is what restores depth perception.
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            _greenMaterial = new Material(shader);
            var green = new Color(0.1f, 1f, 0.2f);
            if (_greenMaterial.HasProperty("_BaseColor")) _greenMaterial.SetColor("_BaseColor", green);
            if (_greenMaterial.HasProperty("_Color")) _greenMaterial.SetColor("_Color", green);
            return _greenMaterial;
        }

        private Mesh CubeMesh()
        {
            if (_cubeMesh != null) return _cubeMesh;
            var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _cubeMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
            return _cubeMesh;
        }

        // --- Hit & helpers ----------------------------------------------------

        private void OnTriggerEnter(Collider other)
        {
            if (_hit) return;
            if (other.GetComponentInParent<ThirdPersonController>() == null) return;

            _hit = true;
            StartCoroutine(HitThenRestart());
        }

        private IEnumerator HitThenRestart()
        {
            yield return new WaitForSeconds(restartDelay);

            // Restart the room additively via the manager so the persistent base scene
            // (and the character) survive. Fall back to a scene reload only if there's
            // no manager.
            if (GameManager.Instance != null)
                GameManager.Instance.RestartRoom();
            else
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private Bounds ComputeRoomBounds()
        {
            Transform root = transform.root;
            var floor = FindDeepChild(root, floorName);
            var ceiling = FindDeepChild(root, ceilingName);

            Bounds b;
            var floorRend = floor != null ? floor.GetComponent<Renderer>() : null;
            if (floorRend != null) b = floorRend.bounds;
            else b = new Bounds(root.position, new Vector3(50, 20, 50)); // fallback

            var ceilRend = ceiling != null ? ceiling.GetComponent<Renderer>() : null;
            if (ceilRend != null) b.Encapsulate(ceilRend.bounds);
            return b;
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
