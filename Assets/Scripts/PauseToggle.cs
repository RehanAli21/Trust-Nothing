using UnityEngine;
using UnityEngine.InputSystem;

namespace TrustNothing
{
    /// <summary>
    /// Editor-only screenshot pause: press P to freeze the game (Time.timeScale = 0)
    /// and P again to resume. Does nothing in a build. Attach to any always-present
    /// object (e.g. in base_scene).
    /// </summary>
    public class PauseToggle : MonoBehaviour
    {
        private bool _paused;

        private void Update()
        {
#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
            {
                _paused = !_paused;
                Time.timeScale = _paused ? 0f : 1f;
                Debug.Log(_paused ? "Paused (P to resume)" : "Resumed");
            }
#endif
        }

        private void OnDisable()
        {
            // Don't leave the game frozen if this object is removed / play stops.
            if (_paused) Time.timeScale = 1f;
        }
    }
}
