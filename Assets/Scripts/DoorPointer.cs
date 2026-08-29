using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TrustNothing
{
    /// <summary>
    /// The maze "map" reward. Sitting in the maze it's a pickup; when the player touches
    /// it, the object disappears and a top-centre hint tells them the way to the CORRECT
    /// door for the current pattern colour (from GameManager) relative to where they're
    /// facing — "move straight / move left / move right / go back".
    ///
    /// Put this on the map object (it needs a Collider; it's made a trigger).
    /// </summary>
    public class DoorPointer : MonoBehaviour
    {
        [SerializeField] private string doorPrefix = "Door_";
        [SerializeField] private int fontSize = 40;

        private readonly List<Transform> _doors = new List<Transform>();
        private ThirdPersonController _player;
        private bool _pickedUp;
        private Text _text;

        private void Start()
        {
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith(doorPrefix)) _doors.Add(t);

            BuildHud();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_pickedUp) return;
            var player = other.GetComponentInParent<ThirdPersonController>();
            if (player == null) return;

            _pickedUp = true;
            _player = player;

            // Remove the object visually (keep it alive to drive the hint).
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

            if (_text != null) _text.gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_pickedUp || _text == null || _player == null) return;

            string needed = GameManager.Instance != null ? GameManager.Instance.CurrentColor : null;
            if (string.IsNullOrEmpty(needed)) { _text.text = ""; return; }

            Transform target = FindDoorOfColor(needed);
            if (target == null) { _text.text = ""; return; }

            Vector3 dir = target.position - _player.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude <= 0.0001f) return;
            dir.Normalize();

            float forwardDot = Vector3.Dot(dir, _player.transform.forward);
            float rightDot = Vector3.Dot(dir, _player.transform.right);
            float angle = Mathf.Atan2(rightDot, forwardDot) * Mathf.Rad2Deg;

            _text.text = $"{needed} door — {DirectionWord(angle)}";
        }

        private static string DirectionWord(float angle)
        {
            if (Mathf.Abs(angle) <= 45f) return "move straight";
            if (angle > 45f && angle <= 135f) return "move right";
            if (angle < -45f && angle >= -135f) return "move left";
            return "go back";
        }

        private Transform FindDoorOfColor(string color)
        {
            foreach (var d in _doors)
            {
                if (d == null) continue;
                if (string.Equals(ColorName(d.name), color, StringComparison.OrdinalIgnoreCase))
                    return d;
            }
            return null;
        }

        private string ColorName(string doorName)
        {
            string rest = doorName.Substring(Mathf.Min(doorPrefix.Length, doorName.Length));
            int cut = rest.IndexOfAny(new[] { ' ', '(', '_', '.' });
            return cut >= 0 ? rest.Substring(0, cut) : rest;
        }

        private void BuildHud()
        {
            var canvasGo = new GameObject("MapHUD", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var go = new GameObject("MapText", typeof(Text));
            var rt = (RectTransform)go.transform;
            rt.SetParent(canvasGo.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f); // top-centre
            rt.anchoredPosition = new Vector2(0, -40);
            rt.sizeDelta = new Vector2(900, 80);

            _text = go.GetComponent<Text>();
            _text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _text.fontSize = fontSize;
            _text.alignment = TextAnchor.UpperCenter;
            _text.color = Color.white; // always white
            _text.gameObject.SetActive(false);
        }
    }
}
