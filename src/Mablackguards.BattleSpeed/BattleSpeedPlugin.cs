using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace Mablackguards.BattleSpeed
{
    [BepInPlugin("qol.mablackguards.battlespeed", "Blackguards 2 Battle Speed", "0.1.0")]
    public class BattleSpeedPlugin : BaseUnityPlugin
    {
        private static readonly float[] Steps = new float[] { 1f, 2f, 3f };

        private ConfigEntry<float> timeScale;
        private int stepIndex;

        private void Awake()
        {
            timeScale = Config.Bind("General", "TimeScale", 1f, "Current game time scale. F8 cycles 1x, 2x, and 3x.");
            stepIndex = IndexOfStep(timeScale.Value);
            ApplyTimeScale();
            Logger.LogInfo("Battle speed plugin loaded. Press F8 to cycle 1x/2x/3x. Current scale: " + timeScale.Value);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                stepIndex = (stepIndex + 1) % Steps.Length;
                timeScale.Value = Steps[stepIndex];
                ApplyTimeScale();
                Logger.LogInfo("Time scale set to " + timeScale.Value + "x");
            }
            else if (Time.timeScale != timeScale.Value)
            {
                ApplyTimeScale();
            }
        }

        private void OnGUI()
        {
            if (timeScale == null || timeScale.Value == 1f)
                return;

            GUI.Label(new Rect(12f, 12f, 180f, 24f), "Speed " + timeScale.Value + "x");
        }

        private void ApplyTimeScale()
        {
            Time.timeScale = timeScale.Value;
        }

        private static int IndexOfStep(float value)
        {
            for (int i = 0; i < Steps.Length; i++)
            {
                if (Steps[i] == value)
                    return i;
            }
            return 0;
        }
    }
}
