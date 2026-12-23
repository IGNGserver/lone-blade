using System.Collections.Generic;
using UnityEngine;
using Westward.Contracts;

namespace Westward
{
    public sealed class WatchAudio : MonoBehaviour
    {
        public SoundBank bank;
        public AudioSource music;
        public AudioSource effects;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        CueRouter router;

        void Awake()
        {
            if (!bank || !bank.siege || bank.siege.name != "gate_siege_45s")
                throw new KeyNotFoundException("Missing music: gate_siege_45s");
            music.clip = bank.siege;
            music.loop = false;
            music.volume = bank.musicVolume;
            if (bank.cues != null)
                foreach (var cue in bank.cues)
                {
                    if (!cue) continue; // The router names the missing binding.
                    if (clips.ContainsKey(cue.name))
                        throw new System.InvalidOperationException("Duplicate cue: " + cue.name);
                    clips.Add(cue.name, cue);
                }
            router = new CueRouter(Play, clips.ContainsKey);
        }

        void Play(string cue, float gain) => effects.PlayOneShot(clips[cue], bank.effectsVolume * gain);

        public void PlayCue(string cue) => Play(cue, 1);

        public void BeginRun()
        {
            router.BeginRun();
            music.Stop();
            effects.Stop();
        }

        public void Sync(Frame frame, IReadOnlyList<SimEvent> events, bool muted)
        {
            AudioListener.pause = frame.Paused;
            // Drop active one-shot tails too. Unmuting must not resurrect old cues.
            if (muted && !effects.mute) effects.Stop();
            effects.mute = music.mute = muted;
            bool before = router.Siege;
            router.Flush(frame, events, muted);
            music.volume = bank.musicVolume * (router.Duck ? .3f : 1);
            // Only transition on a simulation signal. Natural track end never restarts it.
            if (before == router.Siege) return;
            if (router.Siege) music.Play();
            else music.Stop();
        }

        public void Sync(Phase before, GateRun run)
        {
            AudioListener.pause = run.Paused;
            if (before == run.Stage) return;
            if (run.Stage == Phase.Defend) music.Play();
            else music.Stop();
        }

        void OnDisable() => AudioListener.pause = false;
    }
}
