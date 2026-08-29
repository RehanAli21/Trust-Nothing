using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// A door the player walks through. Its colour comes from its object name
    /// (e.g. "Door_Red" → "Red"). Walking through it tells the <see cref="GameManager"/>,
    /// which uses the colour to advance the pattern.
    ///
    /// Added automatically to any object named Door_[color] by the GameManager when a
    /// room loads. A trigger BoxCollider is added so the player is detected.
    /// </summary>
    public class Door : MonoBehaviour
    {
        private string _color;
        private bool _used;

        public void Setup(string color)
        {
            _color = color;

            // Use/add a BoxCollider trigger (leaves any existing solid collider intact,
            // and avoids the "non-convex mesh collider can't be a trigger" problem).
            var box = GetComponent<BoxCollider>();
            if (box == null) box = gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_used) return;
            if (other.GetComponentInParent<ThirdPersonController>() == null) return;

            _used = true; // prevent double-fire; the room changes right after
            if (GameManager.Instance != null)
                GameManager.Instance.OnDoorEntered(_color);
        }
    }
}
