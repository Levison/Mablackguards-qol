using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using Mablackguards.CombatWalkDebug;
using UnityEngine;

namespace Mablackguards.CombatWalkSpeed
{
    [BepInPlugin("qol.mablackguards.combatwalkspeed", "Blackguards 2 Combat Walk Speed", "0.3.0")]
    public class CombatWalkSpeedPlugin : BaseUnityPlugin
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private ConfigEntry<bool> speedEnabled;
        private ConfigEntry<float> walkSpeed;
        private ConfigEntry<float> moveEpsilon;
        private ConfigEntry<bool> showOverlay;
        private readonly Dictionary<int, AppliedSpeed> applied = new Dictionary<int, AppliedSpeed>();
        private Type mobileObjectType;
        private Type objectAnimatorType;
        private FieldInfo speedField;
        private FieldInfo turnSpeedField;
        private FieldInfo speedScaleField;
        private MethodInfo multiplySpeedScales;
        private CombatWalkOptionsMenu optionsMenu;
        private bool overlayVisible;
        private bool wasOpen;
        private float windowOpenedAt;
        private string lastMusicSnapshot;

        private void Awake()
        {
            speedEnabled = Config.Bind("General", "Enabled", true, "Legacy On/Off flag. Off is migrated to WalkSpeed 1. Use Options > Game to change walk speed.");
            walkSpeed = Config.Bind("General", "WalkSpeed", 2f, "Walk, turn, and walk-animation multiplier used only while a combat walk window is open. Options > Game sets this with a logarithmic slider: 1x at 25%, 15x at maximum.");
            moveEpsilon = Config.Bind("General", "MoveEpsilon", 0.01f, "Minimum per-frame movement that counts as a combat walk.");
            showOverlay = Config.Bind("General", "ShowOverlay", true, "Show the combat-walk speed overlay. F9 toggles it.");
            if (!speedEnabled.Value)
            {
                walkSpeed.Value = 1f;
                speedEnabled.Value = true;
            }
            overlayVisible = showOverlay.Value;
            lastMusicSnapshot = "";
            optionsMenu = new CombatWalkOptionsMenu(walkSpeed, Logger);
            Logger.LogInfo("Combat walk speed plugin loaded. Options > Game sets walk speed. Current multiplier: " + CurrentMultiplier().ToString("0.00"));
        }

        private void Start()
        {
            ResolveGameTypes();
            optionsMenu.Start();
            Logger.LogInfo("Combat walk speed hooks: MobileObject=" + Found(mobileObjectType)
                + " speedField=" + Found(speedField)
                + " turnSpeedField=" + Found(turnSpeedField)
                + " speedScaleField=" + Found(speedScaleField)
                + " ObjectAnimator=" + Found(objectAnimatorType)
                + " MultiplySpeedScales=" + Found(multiplySpeedScales));
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9))
            {
                overlayVisible = !overlayVisible;
                Logger.LogInfo("Combat walk speed overlay " + (overlayVisible ? "shown" : "hidden"));
            }

            optionsMenu.Tick();
            CombatWalkWindow.Tick(moveEpsilon.Value);
            CombatWalkSnapshot state = CombatWalkWindow.Current;
            float multiplier = CurrentMultiplier();

            if (state.IsOpen && !wasOpen)
                windowOpenedAt = Time.realtimeSinceStartup;

            if (state.IsOpen && Math.Abs(multiplier - 1f) > 0.001f)
                ApplyToWalkers(multiplier);
            else
                RestoreAll("window-closed");

            HoldAppliedSpeeds();

            if (state.IsOpen && !wasOpen)
            {
                Logger.LogInfo("Walk speed window open walker=" + state.WalkerName
                    + " movers=" + state.MovingUnitCount
                    + " multiplier=" + multiplier.ToString("0.00")
                    + " applied=" + applied.Count
                    + " timeScale=" + Time.timeScale.ToString("0.00"));
                LogMusicSnapshot("walk-open");
            }
            else if (!state.IsOpen && wasOpen)
            {
                float duration = Time.realtimeSinceStartup - windowOpenedAt;
                Logger.LogInfo("Walk speed window closed duration=" + duration.ToString("0.00")
                    + "s restored=" + (applied.Count == 0 ? "yes" : "no")
                    + " timeScale=" + Time.timeScale.ToString("0.00"));
                LogMusicSnapshot("walk-close");
            }

            wasOpen = state.IsOpen;
        }

        private void LateUpdate()
        {
            HoldAppliedSpeeds();
        }

        private void FixedUpdate()
        {
            HoldAppliedSpeeds();
        }

        private void OnDestroy()
        {
            RestoreAll("plugin-destroy");
        }

        private void OnGUI()
        {
            if (!overlayVisible)
                return;

            CombatWalkSnapshot state = CombatWalkWindow.Current;
            string line = "Walk speed " + CurrentMultiplier().ToString("0.00") + "x"
                + " window=" + (state.IsOpen ? "OPEN" : "closed")
                + " applied=" + applied.Count;
            GUI.Label(new Rect(12f, 12f, 520f, 24f), line);
        }

        private void ApplyToWalkers(float multiplier)
        {
            ResolveGameTypes();
            if (mobileObjectType == null)
                return;

            UnityEngine.Object[] mobiles = FindObjects(mobileObjectType);
            if (mobiles == null)
                return;

            Dictionary<int, bool> walkingNow = new Dictionary<int, bool>();
            for (int i = 0; i < mobiles.Length; i++)
            {
                Component mobile = mobiles[i] as Component;
                if (mobile == null || !mobile.gameObject.activeInHierarchy)
                    continue;
                if (!ReadBool(mobile, "isWalking"))
                    continue;

                int id = mobile.GetInstanceID();
                walkingNow[id] = true;
                if (!applied.ContainsKey(id))
                    ApplyOne(mobile, multiplier);
                else
                    HoldOne(applied[id]);
            }

            List<int> stale = new List<int>();
            foreach (KeyValuePair<int, AppliedSpeed> pair in applied)
            {
                if (!walkingNow.ContainsKey(pair.Key))
                    stale.Add(pair.Key);
            }

            for (int i = 0; i < stale.Count; i++)
                RestoreOne(stale[i], "walker-stopped");
        }

        private void ApplyOne(Component mobile, float multiplier)
        {
            float originalSpeed = ReadField(mobile, speedField, -1f);
            float originalTurn = ReadField(mobile, turnSpeedField, -1f);
            float originalScale = ReadField(mobile, speedScaleField, 1f);
            if (originalSpeed < 0f || originalTurn < 0f)
            {
                Logger.LogWarning("Could not read MobileObject speed fields on " + mobile.gameObject.name);
                return;
            }

            float targetSpeed = originalSpeed * multiplier;
            float targetTurn = originalTurn * multiplier;
            if (!WriteField(mobile, speedField, targetSpeed) || !WriteField(mobile, turnSpeedField, targetTurn))
            {
                Logger.LogWarning("Could not write MobileObject speed fields on " + mobile.gameObject.name);
                return;
            }

            Component animator = FindAnimator(mobile);
            bool animatorApplied = false;
            float animatorSpeed = 0f;
            if (animator != null && multiplySpeedScales != null)
            {
                try
                {
                    multiplySpeedScales.Invoke(animator, new object[] { multiplier });
                    animatorApplied = true;
                    animatorSpeed = ReadAnimatorSpeed(animator);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("Could not raise ObjectAnimator speed on " + mobile.gameObject.name + ": " + ex.Message);
                }
            }

            AppliedSpeed record = new AppliedSpeed();
            record.Mobile = mobile;
            record.Animator = animator;
            record.OriginalSpeed = originalSpeed;
            record.OriginalTurnSpeed = originalTurn;
            record.OriginalScale = originalScale;
            record.TargetSpeed = targetSpeed;
            record.TargetTurnSpeed = targetTurn;
            record.Multiplier = multiplier;
            record.AnimatorApplied = animatorApplied;
            applied[mobile.GetInstanceID()] = record;

            Logger.LogInfo("Walk speed applied walker=" + mobile.gameObject.name
                + " speed=" + originalSpeed.ToString("0.00") + "->" + targetSpeed.ToString("0.00")
                + " turnSpeed=" + originalTurn.ToString("0.00") + "->" + targetTurn.ToString("0.00")
                + " speedScale=" + originalScale.ToString("0.00")
                + " animator=" + (animatorApplied ? "yes" : "no")
                + " clipSpeed=" + animatorSpeed.ToString("0.00")
                + " pitchSafe=yes");
        }

        private void HoldAppliedSpeeds()
        {
            if (applied.Count == 0)
                return;

            foreach (KeyValuePair<int, AppliedSpeed> pair in applied)
                HoldOne(pair.Value);
        }

        private void HoldOne(AppliedSpeed record)
        {
            if (record == null || record.Mobile == null)
                return;

            float currentSpeed = ReadField(record.Mobile, speedField, record.TargetSpeed);
            float currentTurn = ReadField(record.Mobile, turnSpeedField, record.TargetTurnSpeed);
            bool drifted = Math.Abs(currentSpeed - record.TargetSpeed) > 0.001f
                || Math.Abs(currentTurn - record.TargetTurnSpeed) > 0.001f;
            if (!drifted)
                return;

            if (!record.DriftLogged)
            {
                Logger.LogInfo("Walk speed drifted walker=" + record.Mobile.gameObject.name
                    + " speed=" + currentSpeed.ToString("0.00")
                    + " target=" + record.TargetSpeed.ToString("0.00")
                    + " turnSpeed=" + currentTurn.ToString("0.00")
                    + " turnTarget=" + record.TargetTurnSpeed.ToString("0.00"));
                record.DriftLogged = true;
            }

            WriteField(record.Mobile, speedField, record.TargetSpeed);
            WriteField(record.Mobile, turnSpeedField, record.TargetTurnSpeed);
        }

        private static float ReadAnimatorSpeed(Component animator)
        {
            if (animator == null)
                return 0f;

            try
            {
                PropertyInfo property = animator.GetType().GetProperty("currentAnimation", InstanceFlags);
                if (property == null)
                    return 0f;

                object state = property.GetValue(animator, null);
                if (state == null)
                    return 0f;

                PropertyInfo speed = state.GetType().GetProperty("speed", InstanceFlags);
                if (speed == null || speed.PropertyType != typeof(float))
                    return 0f;

                return (float)speed.GetValue(state, null);
            }
            catch (Exception)
            {
                return 0f;
            }
        }

        private void RestoreAll(string reason)
        {
            if (applied.Count == 0)
                return;

            List<int> ids = new List<int>();
            foreach (KeyValuePair<int, AppliedSpeed> pair in applied)
                ids.Add(pair.Key);

            for (int i = 0; i < ids.Count; i++)
                RestoreOne(ids[i], reason);
        }

        private void RestoreOne(int id, string reason)
        {
            AppliedSpeed record;
            if (!applied.TryGetValue(id, out record))
                return;

            applied.Remove(id);

            if (record.Mobile != null)
            {
                WriteField(record.Mobile, speedField, record.OriginalSpeed);
                WriteField(record.Mobile, turnSpeedField, record.OriginalTurnSpeed);
            }

            if (record.AnimatorApplied && record.Animator != null && multiplySpeedScales != null && record.Multiplier != 0f)
            {
                try
                {
                    multiplySpeedScales.Invoke(record.Animator, new object[] { 1f / record.Multiplier });
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("Could not restore ObjectAnimator speed: " + ex.Message);
                }
            }

            string name = record.Mobile != null ? record.Mobile.gameObject.name : "(gone)";
            Logger.LogInfo("Walk speed restored walker=" + name
                + " speed=" + record.OriginalSpeed.ToString("0.00")
                + " turnSpeed=" + record.OriginalTurnSpeed.ToString("0.00")
                + " reason=" + reason);
        }

        private Component FindAnimator(Component mobile)
        {
            if (objectAnimatorType == null || mobile == null)
                return null;

            Component animator = mobile.GetComponent(objectAnimatorType) as Component;
            if (animator != null)
                return animator;

            return mobile.GetComponentInChildren(objectAnimatorType) as Component;
        }

        private void ResolveGameTypes()
        {
            if (mobileObjectType != null && objectAnimatorType != null && speedField != null && turnSpeedField != null)
                return;

            mobileObjectType = FindType("MobileObject");
            objectAnimatorType = FindType("ObjectAnimator");
            if (mobileObjectType != null)
            {
                speedField = mobileObjectType.GetField("_speed", InstanceFlags);
                turnSpeedField = mobileObjectType.GetField("_turnSpeed", InstanceFlags);
                speedScaleField = mobileObjectType.GetField("_speedScale", InstanceFlags);
            }
            if (objectAnimatorType != null)
                multiplySpeedScales = objectAnimatorType.GetMethod("MultiplySpeedScales", InstanceFlags, null, new Type[] { typeof(float) }, null);
        }

        private float CurrentMultiplier()
        {
            return CombatWalkSpeedCurve.ClampSpeed(walkSpeed.Value);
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

        private static UnityEngine.Object[] FindObjects(Type type)
        {
            if (type == null || !typeof(UnityEngine.Object).IsAssignableFrom(type))
                return null;

            try
            {
                return UnityEngine.Object.FindObjectsOfType(type);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Type FindType(string name)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(name, false);
                if (type != null)
                    return type;
            }
            return null;
        }

        private static bool ReadBool(object target, string name)
        {
            if (target == null)
                return false;

            PropertyInfo property = target.GetType().GetProperty(name, InstanceFlags);
            if (property != null && property.PropertyType == typeof(bool) && property.CanRead)
            {
                try
                {
                    return (bool)property.GetValue(target, null);
                }
                catch (Exception)
                {
                    return false;
                }
            }

            FieldInfo field = target.GetType().GetField(name, InstanceFlags);
            if (field != null && field.FieldType == typeof(bool))
            {
                try
                {
                    return (bool)field.GetValue(target);
                }
                catch (Exception)
                {
                    return false;
                }
            }

            return false;
        }

        private static float ReadField(object target, FieldInfo field, float fallback)
        {
            if (target == null || field == null)
                return fallback;

            try
            {
                return (float)field.GetValue(target);
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        private static bool WriteField(object target, FieldInfo field, float value)
        {
            if (target == null || field == null)
                return false;

            try
            {
                field.SetValue(target, value);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string Found(object value)
        {
            return value != null ? "yes" : "no";
        }

        private sealed class AppliedSpeed
        {
            public Component Mobile;
            public Component Animator;
            public float OriginalSpeed;
            public float OriginalTurnSpeed;
            public float OriginalScale;
            public float TargetSpeed;
            public float TargetTurnSpeed;
            public float Multiplier;
            public bool AnimatorApplied;
            public bool DriftLogged;
        }
    }
}
