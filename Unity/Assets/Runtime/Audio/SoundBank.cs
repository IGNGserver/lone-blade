using UnityEngine;

namespace Westward
{
    [CreateAssetMenu(menuName = "Westward Watch/Sound Bank")]
    public sealed class SoundBank : ScriptableObject
    {
        public AudioClip siege;
        public AudioClip[] cues;
        [Range(0, 1)] public float musicVolume = .35f;
        [Range(0, 1)] public float effectsVolume = .65f;
    }
}
