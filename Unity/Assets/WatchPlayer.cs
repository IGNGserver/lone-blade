using UnityEngine;
using Westward.Content;

namespace Westward
{
    public sealed class WatchPlayer : MonoBehaviour
    {
        public WatchInput input;
        public BattlefieldView battlefield;
        public WatchAudio sound;
        public WatchHud hud;
        public Data.GameRulesAsset campaign;
        public bool useLegacy;

        GateRun run;
        SliceSession slice;
        WatchHudV2 presenter;
        bool interrupted;
        System.Func<Rect, Vector2, byte> pickAt;

        void Start()
        {
            Application.targetFrameRate = 60;
            if (useLegacy)
            {
                run = new GateRun { Sound = sound.PlayCue };
                return;
            }

            // Keep the serialized V1 HUD reference and its GUID intact.
            hud.enabled = false;
            presenter = hud.GetComponent<WatchHudV2>() ?? hud.gameObject.AddComponent<WatchHudV2>();
            pickAt = WatchHudV2.PickAt;
            var report = campaign.Validate();
            if (!report.Ok) throw new System.InvalidOperationException(string.Join("\n", report.Errors));
            slice = new SliceSession(20261222, campaign.Compile(), OpenProfile());
            battlefield.Render(new Contracts.Frame { Phase = Contracts.RunPhase.Title, Room = 1 });
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern string WatchLoadProfile();
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void WatchSaveProfile(string json);
#else
        const string ProfileKey = "gufeng.profile.v1";
        static string WatchLoadProfile() => PlayerPrefs.GetString(ProfileKey, "");
        static void WatchSaveProfile(string json)
        {
            PlayerPrefs.SetString(ProfileKey, json);
            PlayerPrefs.Save();
        }
#endif
        static ProfileSession OpenProfile()
        {
            try
            {
                string json = WatchLoadProfile();
                var data = string.IsNullOrEmpty(json) ? new ProfileData() : JsonUtility.FromJson<ProfileData>(json);
                if (data != null && data.Valid())
                    return new ProfileSession(data, next => WatchSaveProfile(JsonUtility.ToJson(next)));
            }
            catch (System.ArgumentException) { }
            Debug.LogWarning("Profile unavailable. Keeping this session in memory.");
            return new ProfileSession(new ProfileData());
        }

        [UnityEngine.Scripting.Preserve]
        public void SetVisuals(int flags)
        {
            if (slice != null) slice.SetOptions(slice.Settings.mute, (flags & 1) != 0, (flags & 2) != 0);
        }

        // Web/boot.js forwards the saved setting and subsequent changes.
        [UnityEngine.Scripting.Preserve]
        public void SetMuted(int value)
        {
            if (slice != null) slice.SetOptions(value != 0, slice.Settings.reducedFlash, slice.Settings.noShake);
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) interrupted = true;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) interrupted = true;
        }

        void Update()
        {
            bool lost = interrupted;
            interrupted = false;
            if (run != null)
            {
                var controls = input.Sample(run.Menu || run.Paused);
                controls.Interrupt |= lost;
                var before = run.Stage;
                run.Step(controls, Time.unscaledDeltaTime);
                sound.Sync(before, run);
                battlefield.Render(run);
                hud.Present(run, input.Hosted);
                return;
            }

            var raw = input.SampleV2(slice.Overlay, slice.Picking ? pickAt : null);
            if (slice.Display(raw, lost, Time.unscaledDeltaTime))
            {
                battlefield.BeginRun();
                sound.BeginRun();
            }
            var sim = slice.Sim;
            if (sim != null)
            {
                sound.Sync(sim.Frame, sim.Events, slice.Settings.mute);
                battlefield.Render(sim.Frame, sim.Events, sim.Markers, slice.Settings.reducedFlash);
            }
            presenter.Present(slice.Hud, input.Hosted);
            sim?.ClearEvents();
        }
    }
}
