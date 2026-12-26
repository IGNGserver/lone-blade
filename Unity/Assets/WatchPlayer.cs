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
        public Font hudFont;
        public Data.GameRulesAsset campaign;
        public bool useLegacy;
        public Contracts.CampaignMode Mode => Contracts.GameEntry.Select(useLegacy, useLegacy ? 0 : campaign.Revision);

        GateRun run;
        SliceSession slice;
        WatchHudV2 presenter;
        bool interrupted;
        System.Func<Rect, Vector2, byte> pickAt;

        System.Func<Rect, Vector2, byte> menuAt;
        System.Action<Contracts.HudModel> send;

        [UnityEngine.Scripting.Preserve]
        public void MenuClick(int command) => slice?.MenuClick(command);

        byte NativeMenu(Rect field, Vector2 screen)
        {
            int index = presenter.MenuIndexAt(field, screen);
            if (index >= 0) slice.MenuClick(slice.MenuPageCode + index);
            return 0;
        }

        void Start()
        {
            Application.targetFrameRate = 60;
            var mode = Mode;
            if (mode == Contracts.CampaignMode.Legacy)
            {
                run = new GateRun { Sound = sound.PlayCue };
                return;
            }
            if (mode == Contracts.CampaignMode.TwoRoomFixture)
                throw new System.NotSupportedException("Watch requires a campaign book.");

            // Keep the serialized V1 HUD reference and its GUID intact.
            hud.enabled = false;
            presenter = hud.GetComponent<WatchHudV2>() ?? hud.gameObject.AddComponent<WatchHudV2>();
            pickAt = WatchHudV2.PickAt;
            menuAt = NativeMenu;
            send = input.PresentV4;
            // Compile validates the authored book before opening a profile.
            slice = new SliceSession(20261222, campaign.Compile(), OpenProfile(),
                mode == Contracts.CampaignMode.Round3 ? new SaveSession(new Storage(), Debug.LogWarning) : null);
            battlefield.Render(new Contracts.Frame { Phase = Contracts.RunPhase.Title, Room = 1 });
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern string WatchLoadProfile();
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void WatchSaveProfile(string json);
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern string WatchLoadSaves();
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int WatchSaveCatalog(string json);
#else
        static string WatchLoadSaves() => PlayerPrefs.GetString(Contracts.RunSaveCatalog.StorageKey, "");
        static int WatchSaveCatalog(string json)
        {
            PlayerPrefs.SetString(Contracts.RunSaveCatalog.StorageKey, json);
            PlayerPrefs.Save();
            return 1;
        }

        const string ProfileKey = "gufeng.profile.v1";
        static string WatchLoadProfile() => PlayerPrefs.GetString(ProfileKey, "");
        static void WatchSaveProfile(string json)
        {
            PlayerPrefs.SetString(ProfileKey, json);
            PlayerPrefs.Save();
        }
#endif
        sealed class Storage : Contracts.ISaveStorage
        {
            public string Load() => WatchLoadSaves() ?? throw new System.InvalidOperationException();
            public bool Save(string json) => WatchSaveCatalog(json) == 1;
        }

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

            bool round2 = slice.Mode == Contracts.CampaignMode.Round2;
            bool round3 = slice.Mode == Contracts.CampaignMode.Round3;
            var pick = slice.Picking ? pickAt : null;
            if (round3 && (slice.Sim == null || slice.Sim.Frame.Paused)) pick = menuAt;
            var raw = round3 ? input.SampleV4(slice.Overlay, pick) :
                round2 ? input.SampleV3(slice.Overlay, pick) : input.SampleV2(slice.Overlay, pick);
            bool wasPlaying = slice.Sim != null;
            if (slice.Display(raw, lost, Time.unscaledDeltaTime))
            {
                battlefield.BeginRun();
                sound.BeginRun();
            }
            var sim = slice.Sim;
            if (sim != null)
            {
                sound.Sync(sim.Frame, sim.Events, slice.Settings.mute);
                battlefield.Render(sim.Frame, sim.Events, round2 || round3 ? null : sim.Markers,
                    slice.Settings.reducedFlash, sim.Blueprint, slice.Settings.noShake);
            }
            else if (wasPlaying)
            {
                sound.BeginRun();
                AudioListener.pause = false;
                battlefield.BeginRun();
                battlefield.Render(new Contracts.Frame { Phase = Contracts.RunPhase.Title, Room = 1 });
            }
            if (round3) presenter.PresentV4(slice.Hud, send);
            else if (round2) presenter.PresentV3(slice.Hud, input);
            else presenter.Present(slice.Hud, input.Hosted);
            sim?.ClearEvents();
        }
    }
}
