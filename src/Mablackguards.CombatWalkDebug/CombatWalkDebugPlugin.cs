using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace Mablackguards.CombatWalkDebug
{
    [BepInPlugin("qol.mablackguards.combatwalkdebug", "Blackguards 2 Combat Walk Debug", "0.1.0")]
    public class CombatWalkDebugPlugin : BaseUnityPlugin
    {
        private ConfigEntry<bool> showOverlay;
        private ConfigEntry<float> moveEpsilon;
        private bool overlayVisible;
        private bool wasInBattle;
        private bool wasOpen;
        private float windowOpenedAt;
        private string lastMusicSnapshot;

        private void Awake()
        {
            showOverlay = Config.Bind("General", "ShowOverlay", true, "Show the combat-walk debug overlay. F9 toggles it.");
            moveEpsilon = Config.Bind("General", "MoveEpsilon", 0.01f, "Minimum per-frame movement that counts as a combat walk.");
            overlayVisible = showOverlay.Value;
            lastMusicSnapshot = "";
            Logger.LogInfo("Combat walk debug plugin loaded. This sketch only logs the walk window. F9 toggles the overlay.");
        }

        private void Start()
        {
            Logger.LogInfo("Combat walk type probe: " + CombatWalkWindow.DescribeTypes());
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9))
            {
                overlayVisible = !overlayVisible;
                Logger.LogInfo("Combat walk overlay " + (overlayVisible ? "shown" : "hidden"));
            }

            CombatWalkWindow.Tick(moveEpsilon.Value);
            CombatWalkSnapshot state = CombatWalkWindow.Current;

            if (state.InBattle && !wasInBattle)
            {
                Logger.LogInfo("Battle enter signal=" + state.BattleSignal + " types: " + CombatWalkWindow.DescribeTypes());
                LogMusicSnapshot("battle-enter");
            }
            else if (!state.InBattle && wasInBattle)
            {
                Logger.LogInfo("Battle exit");
                LogMusicSnapshot("battle-exit");
            }

            if (state.IsOpen && !wasOpen)
            {
                windowOpenedAt = Time.realtimeSinceStartup;
                Logger.LogInfo("Walk window open walker=" + state.WalkerName
                    + " movers=" + state.MovingUnitCount
                    + " battleSignal=" + state.BattleSignal
                    + " walkSignal=" + state.WalkSignal);
                LogMusicSnapshot("walk-open");
            }
            else if (!state.IsOpen && wasOpen)
            {
                float duration = Time.realtimeSinceStartup - windowOpenedAt;
                Logger.LogInfo("Walk window closed duration=" + duration.ToString("0.00") + "s");
                LogMusicSnapshot("walk-close");
            }

            wasInBattle = state.InBattle;
            wasOpen = state.IsOpen;
        }

        private void OnGUI()
        {
            if (!overlayVisible)
                return;

            CombatWalkSnapshot state = CombatWalkWindow.Current;
            string line = "Walk window " + (state.IsOpen ? "OPEN" : "closed")
                + " battle=" + state.InBattle
                + " paused=" + state.Paused
                + " walking=" + state.Walking;
            GUI.Label(new Rect(12f, 40f, 520f, 24f), line);

            if (state.IsOpen)
            {
                GUI.Label(new Rect(12f, 62f, 520f, 24f),
                    "Walker " + state.WalkerName + " movers=" + state.MovingUnitCount
                    + " via " + state.WalkSignal);
            }
        }

        private void LogMusicSnapshot(string reason)
        {
            UnityEngine.Object[] objects = FindObjectsOfType(typeof(AudioSource));
            if (objects == null)
                objects = new UnityEngine.Object[0];

            int playing = 0;
            string snapshot = "";
            for (int i = 0; i < objects.Length; i++)
            {
                AudioSource source = objects[i] as AudioSource;
                if (source == null || !source.isPlaying)
                    continue;

                playing++;
                string clipName = source.clip != null ? source.clip.name : "(no clip)";
                snapshot += " [" + clipName
                    + " pitch=" + source.pitch.ToString("0.00")
                    + " vol=" + source.volume.ToString("0.00")
                    + " t=" + source.time.ToString("0.00")
                    + "]";
            }

            string line = "Music snapshot reason=" + reason + " playing=" + playing + snapshot;
            if (line == lastMusicSnapshot)
                return;

            lastMusicSnapshot = line;
            Logger.LogInfo(line);
        }
    }
}
