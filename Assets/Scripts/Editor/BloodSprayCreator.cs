using System.IO;
using UnityEditor;
using UnityEngine;

namespace TrustNothing.EditorTools
{
    /// <summary>
    /// Builds a blood-spray particle effect and saves it as a prefab. Droplets are
    /// thrown in one direction (the object's forward / +Z) in a narrow cone, then
    /// gravity pulls them into an arc and down — like arterial spray from a cut neck.
    /// Simulated in world space, so the spray flies out and falls independently of the
    /// character moving. Uses mesh (sphere) droplets with an opaque red material so it
    /// renders reliably in URP.
    ///
    /// Run: Tools > Trust Nothing > Create Blood Spray. Aim it by rotating the object
    /// it's on (spray goes along its blue +Z axis).
    /// </summary>
    public static class BloodSprayCreator
    {
        private const string Folder = "Assets/3d_Models/Effects";
        private const string PrefabPath = Folder + "/BloodSpray.prefab";
        private const string MatPath = Folder + "/BloodSpray_Mat.mat";

        [MenuItem("Tools/Trust Nothing/Create Blood Spray")]
        public static void Create()
        {
            if (!Directory.Exists(Folder))
            {
                Directory.CreateDirectory(Folder);
                AssetDatabase.Refresh();
            }

            // Dark red material.
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var mat = new Material(shader) { name = "BloodSpray_Mat" };
            var blood = new Color(0.5f, 0.02f, 0.02f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", blood);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", blood);
            var savedMat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (savedMat != null) { EditorUtility.CopySerialized(mat, savedMat); mat = savedMat; }
            else AssetDatabase.CreateAsset(mat, MatPath);

            // Sphere mesh for the droplets.
            var tempSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var dropletMesh = tempSphere.GetComponent<MeshFilter>().sharedMesh;

            var go = new GameObject("BloodSpray");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true; // continuous arterial spray
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 13f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
            main.startColor = new Color(0.55f, 0.03f, 0.03f);
            main.gravityModifier = 1.2f;       // arc up then fall
            main.simulationSpace = ParticleSystemSimulationSpace.World; // stays in the world
            main.maxParticles = 600;

            var emission = ps.emission;
            emission.rateOverTime = 140f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;    // narrow stream
            shape.radius = 0.05f;
            // Cone emits along the system's local +Z, so aim the object's forward.

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.6f)));

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.6f, 0.03f, 0.03f), 0f),
                        new GradientColorKey(new Color(0.25f, 0.0f, 0.0f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            colorOverLife.color = grad;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = dropletMesh;
            renderer.sharedMaterial = mat;

            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(tempSphere);
            AssetDatabase.SaveAssets();

            Debug.Log($"Created blood spray at {PrefabPath}. Spray goes along the object's " +
                      "forward (+Z) — rotate it to aim. It loops; stop or destroy it to end the spray.");
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        }
    }
}
