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
        AudioSource pulse;
        AudioClip score;
        int lastTick;
        float pulseLevel;

        public static IEnumerable<string> Wave2Keys { get; } = System.Array.AsReadOnly(new[] {
            "afterimage_whoosh", "shot_enemy", "talent_pick", "menu_confirm",
            "street_alley_tension", "layer_combat_pulse"
        });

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
                    Bind(cue);
                }
            // This sibling Resources folder travels with Runtime/Audio in a
            // fresh stage. Rebuilding the original nine-cue bank cannot drop it.
            foreach (string key in Wave2Keys)
            {
                var clip = Resources.Load<AudioClip>("Wave2/" + key);
                if (!clip || clip.name != key) throw new KeyNotFoundException("Missing Wave2/" + key);
                Bind(clip);
            }
            router = new CueRouter(Play, clips.ContainsKey);
            pulse = gameObject.AddComponent<AudioSource>();
            pulse.playOnAwake = false;
            pulse.loop = true;
            pulse.clip = clips["layer_combat_pulse"];
            pulse.volume = 0;
        }

        void Bind(AudioClip clip)
        {
            if (clips.ContainsKey(clip.name))
                throw new System.InvalidOperationException("Duplicate cue: " + clip.name);
            clips.Add(clip.name, clip);
        }

        void Play(string cue, float gain) => effects.PlayOneShot(clips[cue], bank.effectsVolume * gain);

        public void PlayCue(string cue) => Play(cue, 1);

        public void BeginRun()
        {
            router.BeginRun();
            score = null;
            lastTick = 0;
            pulseLevel = 0;
            pulse.Stop();
            music.Stop();
            effects.Stop();
        }

        public void Sync(Frame frame, IReadOnlyList<SimEvent> events, bool muted)
        {
            AudioListener.pause = frame.Paused;
            // Drop active one-shot tails too. Unmuting must not resurrect old cues.
            bool silent = muted || frame.Paused;
            if (silent && !effects.mute) effects.Stop();
            effects.mute = silent;
            music.mute = pulse.mute = muted;
            router.Flush(frame, events, muted);
            // Street and drum loops are 48s and 16s. Start them together and
            // mix by simulation ticks so pausing or muting never retriggers a cue.
            bool street = frame.Phase == RunPhase.Combat && frame.Room > 0 && frame.Room < 12 && !router.Siege;
            var next = router.Siege ? bank.siege : street ? clips["street_alley_tension"] : null;
            bool change = score != next;
            if (change)
            {
                music.Stop();
                pulse.Stop();
                score = next;
                pulseLevel = 0;
            }
            int elapsed = frame.Paused || change ? 0 : System.Math.Max(0, frame.Tick - lastTick);
            lastTick = frame.Tick;
            if (street) pulseLevel = Mathf.MoveTowards(pulseLevel, router.Pressure ? 1 : 0,
                elapsed / (router.Pressure ? 18f : 30f));
            float gain = bank.musicVolume * (router.Duck ? .3f : 1);
            music.volume = gain * (street ? .72f : 1);
            pulse.volume = gain * .28f * pulseLevel;
            // Only a score change starts playback. The siege track ends once.
            if (!change || !score) return;
            music.clip = score;
            music.loop = street;
            music.Play();
            if (street) pulse.Play();
        }

        public void Sync(Phase before, GateRun run)
        {
            AudioListener.pause = run.Paused;
            if (before == run.Stage) return;
            if (run.Stage == Phase.Defend) music.Play();
            else music.Stop();
        }

        void OnDisable()
        {
            AudioListener.pause = false;
            if (effects) effects.Stop();
            if (music) music.Stop();
            if (pulse) pulse.Stop();
            score = null;
        }
    }
}
