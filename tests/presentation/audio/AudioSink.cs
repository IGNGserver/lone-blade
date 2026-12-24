#if AUDIO_CHECKS
// A recording sink for WatchAudio's Unity calls. No audio is decoded or generated.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object item) => item != null;
    }

    public class ScriptableObject : Object { }
    public class MonoBehaviour : Object { public GameObject gameObject = new GameObject(); }
    public sealed class GameObject
    {
        public AudioSource Extra;
        public T AddComponent<T>() where T : AudioSource, new() { var c = new T(); Extra = c; return c; }
    }

    public class CreateAssetMenuAttribute : Attribute { public string menuName; }
    public class RangeAttribute : Attribute { public RangeAttribute(float min, float max) { } }
    public class AudioClip : Object { public string name; }
    public class AudioSource : Object
    {
        public readonly List<(string name, float gain)> Heard = new List<(string, float)>();
        public AudioClip clip;
        public bool playOnAwake = true, loop, mute;
        public float volume;
        public int Starts, Stops;
        public void Play() { Starts++; }
        public void Stop() { Stops++; }
        public void PlayOneShot(AudioClip cue, float gain)
        {
            if (mute || AudioListener.pause || gain <= 0 || gain > 1)
                throw new Exception($"Silent, stopped or clipped: {cue.name}");
            Heard.Add((cue.name, gain));
        }
    }

    public static class AudioListener { public static bool pause; }
    public static class Resources
    {
        public static readonly Dictionary<string, AudioClip> Sounds = new Dictionary<string, AudioClip>();
        public static T Load<T>(string resource) where T : Object =>
            Sounds.TryGetValue(resource, out var clip) ? clip as T : null;
    }

    public static class Mathf
    {
        public static float MoveTowards(float from, float to, float maxDelta) =>
            from + Math.Clamp(to - from, -maxDelta, maxDelta);
    }
}
#endif
