using System.Collections;
using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// Shakes the camera to sell an impact (e.g. an exploding ball throwing the
    /// player). Put this on the player's camera. Call <see cref="Shake"/> to trigger.
    /// It offsets local position around wherever the camera currently sits, so it
    /// works alongside the controller's look rotation.
    /// </summary>
    public class CameraShake : MonoBehaviour
    {
        private Vector3 _baseLocalPos;
        private Coroutine _running;

        private void Awake() => _baseLocalPos = transform.localPosition;

        public void Shake(float duration = 0.5f, float magnitude = 0.3f)
        {
            if (_running != null) StopCoroutine(_running);
            _running = StartCoroutine(DoShake(duration, magnitude));
        }

        private IEnumerator DoShake(float duration, float magnitude)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                float damper = 1f - (elapsed / duration);          // ease out
                transform.localPosition = _baseLocalPos + Random.insideUnitSphere * (magnitude * damper);
                elapsed += Time.deltaTime;
                yield return null;
            }
            transform.localPosition = _baseLocalPos;
            _running = null;
        }
    }
}
