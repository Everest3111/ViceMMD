using System.Linq;
using UnityEngine;

namespace MmdViewer
{
    // Plays the song through a hidden AudioSource, because the editor's own preview player has no volume.
    static class MmdAudio
    {
        static AudioSource source;
        static float volume = 0.3f;

        public static bool IsPlaying => source != null && source.isPlaying;
        public static float Position => source == null ? 0f : (float)source.timeSamples / source.clip.frequency;

        public static float Volume
        {
            get => volume;
            set
            {
                volume = Mathf.Clamp01(value);
                if (source != null) source.volume = Loudness;
            }
        }

        // Squared, so the slider feels even to the ear instead of being loud almost everywhere.
        static float Loudness => volume * volume;

        public static void Play(AudioClip clip, float time)
        {
            Stop();
            var go = new GameObject("MMD Viewer Song") { hideFlags = HideFlags.HideAndDontSave };
            if (!Object.FindObjectsOfType<AudioListener>().Any(l => l.isActiveAndEnabled)) go.AddComponent<AudioListener>();
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.bypassEffects = source.bypassListenerEffects = source.bypassReverbZones = true;
            source.volume = Loudness;
            source.clip = clip;
            source.Play();
            source.timeSamples = Mathf.Clamp(Mathf.RoundToInt(time * clip.frequency), 0, clip.samples - 1);
        }

        public static void Stop()
        {
            if (source != null) Object.DestroyImmediate(source.gameObject);
            source = null;
        }
    }
}
