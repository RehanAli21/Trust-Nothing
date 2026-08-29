using System.IO;
using UnityEditor;
using UnityEngine;

namespace TrustNothing.EditorTools
{
    /// <summary>
    /// Builds a self-destroying explosion particle effect and saves it as a prefab you
    /// can drop into ExplodingBall's "Explosion Effect" field. It uses mesh (cube)
    /// particles with an opaque URP material so it renders reliably in URP (textured
    /// transparent particle materials often show up magenta under URP).
    ///
    /// Run: Tools > Trust Nothing > Create Ball Explosion Effect.
    /// </summary>
    public static class ExplosionEffectCreator
    {
        private const string Folder = "Assets/3d_Models/Effects";
        private const string PrefabPath = Folder + "/BallExplosion.prefab";
        private const string MatPath = Folder + "/BallExplosion_Mat.mat";

        [MenuItem("Tools/Trust Nothing/Create Ball Explosion Effect")]
        public static void Create()
        {
            if (!Directory.Exists(Folder))
            {
                Directory.CreateDirectory(Folder);
                AssetDatabase.Refresh();
            }

            // Material (opaque URP Unlit, bright orange).
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var mat = new Material(shader) { name = "BallExplosion_Mat" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(1f, 0.45f, 0.1f));
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(1f, 0.45f, 0.1f));
            var savedMat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (savedMat != null) { EditorUtility.CopySerialized(mat, savedMat); mat = savedMat; }
            else AssetDatabase.CreateAsset(mat, MatPath);

            // Grab the built-in cube mesh for the particles.
            var tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cubeMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;

            // Build the particle system.
            var go = new GameObject("BallExplosion");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startColor = new Color(1f, 0.5f, 0.15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.25f;
            main.maxParticles = 200;
            main.stopAction = ParticleSystemStopAction.Destroy; // clean itself up

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 60) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f))); // shrink to nothing

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.75f, 0.2f), 0f),
                        new GradientColorKey(new Color(0.5f, 0.1f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            colorOverLife.color = grad;

            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.4f; // air drag so they slow as they spread

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = cubeMesh;
            renderer.sharedMaterial = mat;

            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(tempCube);
            AssetDatabase.SaveAssets();

            Debug.Log($"Created explosion effect at {PrefabPath}. Assign it to ExplodingBall's " +
                      "'Explosion Effect' field (or the ball prefab).");
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        }
    }
}
