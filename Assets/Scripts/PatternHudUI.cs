using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace TrustNothing
{
    /// <summary>
    /// After a delay (default 3 minutes), shows the whole colour pattern as text at the
    /// top-right (e.g. "red, red, yellow, ..."). Colours the player has already passed
    /// are shown in green; the ones not yet reached are white. Reads the pattern and
    /// progress from <see cref="GameManager"/>.
    ///
    /// Put this on an object in the persistent base_scene.
    /// </summary>
    public class PatternHudUI : MonoBehaviour
    {
        [SerializeField] private float showAfterSeconds = 180f;
        [SerializeField] private Color passedColor = new Color(0.2f, 0.9f, 0.25f); // green
        [SerializeField] private Color pendingColor = Color.white;
        [SerializeField] private int fontSize = 30;

        private float _timer;
        private bool _built;
        private Text _text;

        private void Update()
        {
            _timer += Time.deltaTime;

            if (!_built)
            {
                if (_timer < showAfterSeconds) return;
                if (GameManager.Instance == null || GameManager.Instance.Pattern == null ||
                    GameManager.Instance.Pattern.Count == 0) return;
                BuildHud();
            }

            UpdateText();
        }

        private void BuildHud()
        {
            var canvasGo = new GameObject("PatternHUD", typeof(Canvas), typeof(CanvasScaler));
            // Built while a room scene is active — keep it alive across room changes.
            DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100; // stay above the loading screen
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var go = new GameObject("PatternText", typeof(Text));
            var rt = (RectTransform)go.transform;
            rt.SetParent(canvasGo.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f); // top-right
            rt.anchoredPosition = new Vector2(-20f, -20f);
            rt.sizeDelta = new Vector2(800f, 100f);

            _text = go.GetComponent<Text>();
            _text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _text.fontSize = fontSize;
            _text.alignment = TextAnchor.UpperRight;
            _text.horizontalOverflow = HorizontalWrapMode.Overflow;
            _text.verticalOverflow = VerticalWrapMode.Overflow;
            _text.supportRichText = true;

            _built = true;
        }

        private void UpdateText()
        {
            var gm = GameManager.Instance;
            if (gm == null || _text == null) return;

            var pattern = gm.Pattern;
            int progress = gm.Progress;
            string passedHex = ColorUtility.ToHtmlStringRGB(passedColor);
            string pendingHex = ColorUtility.ToHtmlStringRGB(pendingColor);

            var sb = new StringBuilder();
            for (int i = 0; i < pattern.Count; i++)
            {
                string hex = i < progress ? passedHex : pendingHex;
                sb.Append("<color=#").Append(hex).Append('>').Append(pattern[i]).Append("</color>");
                if (i < pattern.Count - 1) sb.Append(", ");
            }
            _text.text = sb.ToString();
        }
    }
}
