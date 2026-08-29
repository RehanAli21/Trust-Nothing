using System;
using System.Collections;
using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// Background music that changes per room: the dark track plays in whisper and
    /// large rooms, the light track plays everywhere else (and the menu), and the
    /// plain room plays nothing. Crossfades between tracks.
    ///
    /// Put this on an object in the persistent base_scene and call it from the
    /// GameManager on each room load (already wired).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [Tooltip("Plays in whisper and large rooms.")]
        [SerializeField] private AudioClip darkBackground;
        [Tooltip("Plays in all other rooms (and the menu).")]
        [SerializeField] private AudioClip lightBackground;
        [Tooltip("Rooms whose name contains one of these use the dark track.")]
        [SerializeField] private string[] darkKeywords = { "whisper", "large" };
        [Tooltip("Rooms whose name contains one of these play no audio.")]
        [SerializeField] private string[] silentKeywords = { "plain" };

        [Range(0f, 1f)] [SerializeField] private float volume = 0.6f;
        [SerializeField] private float fadeDuration = 0.6f;

        private AudioSource _source;
        private AudioClip _currentClip;
        private Coroutine _fade;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            _source = GetComponent<AudioSource>();
            _source.loop = true;
            _source.playOnAwake = false;
            _source.volume = volume;
        }

        /// <summary>Switch the background music to the track for this room.</summary>
        public void PlayForRoom(string sceneName)
        {
            AudioClip target = ResolveClip(sceneName);

            // Already on the right track (and it's playing, or it's meant to be silent).
            if (target == _currentClip && (target == null || _source.isPlaying)) return;
            _currentClip = target;

            if (_fade != null) StopCoroutine(_fade);
            _fade = StartCoroutine(Crossfade(target));
        }

        private AudioClip ResolveClip(string sceneName)
        {
            if (Matches(sceneName, silentKeywords)) return null;       // plain: silence
            if (Matches(sceneName, darkKeywords)) return darkBackground; // whisper, large
            return lightBackground;                                    // everything else
        }

        private IEnumerator Crossfade(AudioClip target)
        {
            yield return FadeVolume(0f);
            _source.Stop();

            if (target != null)
            {
                _source.clip = target;
                _source.Play();
                yield return FadeVolume(volume);
            }
            _fade = null;
        }

        private IEnumerator FadeVolume(float to)
        {
            if (fadeDuration <= 0f) { _source.volume = to; yield break; }
            float from = _source.volume;
            float t = 0f;
            while (t < fadeDuration)
            {
                t += Time.unscaledDeltaTime;
                _source.volume = Mathf.Lerp(from, to, t / fadeDuration);
                yield return null;
            }
            _source.volume = to;
        }

        private static bool Matches(string name, string[] keywords)
        {
            if (keywords == null) return false;
            foreach (var kw in keywords)
                if (!string.IsNullOrEmpty(kw) && name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
