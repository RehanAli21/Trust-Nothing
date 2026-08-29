using TMPro;
using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// Puts messages on the maze walls as 3D TextMeshPro (the text mesh is generated
    /// from a font at runtime — no baking, no per-sentence mesh assets).
    ///
    /// You place empty "spot" objects on the walls, named text_1, text_2, … (positioned
    /// on the wall face and rotated so the text faces the corridor), group them under one
    /// object, and assign it to Text Spots. Sentences are assigned in order by the spot's
    /// number: text_1 → the 1st sentence, text_2 → the 2nd, and so on.
    ///
    /// Attach to the maze scene root (maze_1_room_8).
    /// </summary>
    public class MazeWallText : MonoBehaviour
    {
        [Tooltip("Parent whose children (text_1, text_2, …) are the wall spots.")]
        [SerializeField] private Transform textSpots;

        [Tooltip("The messages, in order. text_1 uses the first, text_2 the second, …")]
        [TextArea] [SerializeField] private string[] sentences;

        [Header("Spot naming")]
        [SerializeField] private string spotPrefix = "text_";
        [Tooltip("On: text_1 → first sentence. Off: text_0 → first sentence.")]
        [SerializeField] private bool oneBased = true;

        [Header("Look")]
        [Tooltip("TMP font asset. Leave empty to use TMP's default (import TMP Essentials).")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private float fontSize = 8f;
        [SerializeField] private Color textColor = Color.white;
        [Tooltip("World size of each text block (width, height).")]
        [SerializeField] private Vector2 blockSize = new Vector2(6f, 3f);

        private void Start()
        {
            if (textSpots == null || sentences == null || sentences.Length == 0) return;

            foreach (Transform spot in textSpots)
            {
                int number = ParseNumber(spot.name);
                if (number < 0) continue;

                int index = oneBased ? number - 1 : number;
                if (index < 0 || index >= sentences.Length)
                {
                    Debug.LogWarning($"MazeWallText: no sentence for '{spot.name}' (needs index {index}).");
                    continue;
                }
                CreateLabel(spot, sentences[index]);
            }
        }

        // Parses the number after the prefix, e.g. "text_12" -> 12.
        private int ParseNumber(string name)
        {
            if (!name.StartsWith(spotPrefix)) return -1;
            string rest = name.Substring(spotPrefix.Length);
            int end = 0;
            while (end < rest.Length && char.IsDigit(rest[end])) end++;
            if (end == 0) return -1;
            return int.TryParse(rest.Substring(0, end), out int n) ? n : -1;
        }

        private void CreateLabel(Transform spot, string message)
        {
            var go = new GameObject("wall_text", typeof(TextMeshPro));
            go.transform.SetParent(spot, false); // inherits the spot's position + rotation

            var tmp = go.GetComponent<TextMeshPro>();
            if (font != null) tmp.font = font;
            tmp.text = message;
            tmp.fontSize = fontSize;
            tmp.color = textColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = blockSize;
        }
    }
}
