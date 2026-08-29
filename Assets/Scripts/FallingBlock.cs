using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// A floor block that drops away the moment the player touches it. It falls by
    /// lowering its Y (no Rigidbody/gravity, so overlapping blocks don't collide),
    /// and its collider is switched off immediately so the player falls through the
    /// gap right away.
    ///
    /// Added to each cell of the room's "fall" group by <see cref="FallingBlocksManager"/>.
    /// </summary>
    public class FallingBlock : MonoBehaviour
    {
        private float _fallSpeed = 8f;
        private float _dropDistance = 20f;
        private AudioClip _fallAudio;
        private float _fallVolume = 1f;

        private bool _falling;
        private float _dropped;

        public void Configure(float fallSpeed, float dropDistance, AudioClip fallAudio, float fallVolume)
        {
            _fallSpeed = fallSpeed;
            _dropDistance = dropDistance;
            _fallAudio = fallAudio;
            _fallVolume = fallVolume;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_falling) return;
            if (collision.collider.GetComponentInParent<ThirdPersonController>() == null) return;
            StartFalling();
        }

        public void StartFalling()
        {
            if (_falling) return;
            _falling = true;

            // Play the fall sound at the block (independent source, so it finishes even
            // after the block is switched off).
            if (_fallAudio != null)
                AudioSource.PlayClipAtPoint(_fallAudio, transform.position, _fallVolume);

            // Drop the player through immediately; the visual keeps sinking for effect.
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = false;
        }

        private void Update()
        {
            if (!_falling) return;

            float step = _fallSpeed * Time.deltaTime;
            transform.position += Vector3.down * step;
            _dropped += step;
            if (_dropped >= _dropDistance) gameObject.SetActive(false);
        }
    }
}
