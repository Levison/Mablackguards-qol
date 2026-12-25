using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using UnityEngine;

namespace Mablackguards.CombatWalkSpeed
{
    // Speeds live combat playback: walk and knockback translation, turns,
    // action animations, camera pans, and projectiles. Attack and cast waits
    // read ObjectAnimator.currentHotSpot / currentLength, and Play already
    // divides those times by the clip speed scale.
    internal sealed class CombatPlaybackSpeed
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private readonly ManualLogSource logger;
        private readonly Dictionary<int, float> originalSpeeds = new Dictionary<int, float>();
        private readonly Dictionary<int, float> originalTurns = new Dictionary<int, float>();
        private readonly Dictionary<int, Component> scaledAnimators = new Dictionary<int, Component>();
        private readonly Dictionary<int, float> originalProjectiles = new Dictionary<int, float>();
        private Type mobileObjectType;
        private Type objectAnimatorType;
        private Type projectileType;
        private Type cameraType;
        private FieldInfo speedField;
        private FieldInfo turnSpeedField;
        private FieldInfo projectileSpeedField;
        private FieldInfo cameraMinMoveField;
        private FieldInfo cameraMaxMoveField;
        private MethodInfo multiplySpeedScales;
        private Component camera;
        private float originalMinMoveSpeed;
        private float originalMaxMoveTime;
        private bool cameraSaved;
        private bool cameraApplied;
        private float appliedMultiplier = 1f;
        private bool active;

        public CombatPlaybackSpeed(ManualLogSource logger)
        {
            this.logger = logger;
        }

        public bool Active
        {
            get { return active; }
        }

        public int ScaledSpeedCount
        {
            get { return originalSpeeds.Count; }
        }

        public int ScaledAnimatorCount
        {
            get { return scaledAnimators.Count; }
        }

        public int ScaledProjectileCount
        {
            get { return originalProjectiles.Count; }
        }

        public bool CameraApplied
        {
            get { return cameraApplied; }
        }

        public void Tick(bool inBattle, bool paused, float multiplier)
        {
            ResolveTypes();
            bool shouldApply = inBattle && !paused && Math.Abs(multiplier - 1f) > 0.001f;
            if (!shouldApply)
            {
                if (active)
                    RestoreAll("playback-closed");
                return;
            }

            if (active && Math.Abs(appliedMultiplier - multiplier) > 0.001f)
                RestoreAll("multiplier-changed");

            ApplyCamera(multiplier);
            ApplySpeeds(multiplier);
            ApplyTurns(multiplier);
            ApplyAnimators(multiplier);
            ApplyProjectiles(multiplier);
            appliedMultiplier = multiplier;
            if (!active)
            {
                active = true;
                logger.LogInfo("Combat playback speed applied multiplier=" + multiplier.ToString("0.00")
                    + " camera=" + (cameraApplied ? "yes" : "no")
                    + " speeds=" + originalSpeeds.Count
                    + " turns=" + originalTurns.Count
                    + " animators=" + scaledAnimators.Count
                    + " projectiles=" + originalProjectiles.Count
                    + " timeScale=" + Time.timeScale.ToString("0.00"));
            }
        }

        public void RestoreAll(string reason)
        {
            if (!active && !cameraApplied && originalSpeeds.Count == 0 && originalTurns.Count == 0 && scaledAnimators.Count == 0 && originalProjectiles.Count == 0)
                return;

            RestoreCamera();
            RestoreSpeeds();
            RestoreTurns();
            RestoreAnimators();
            RestoreProjectiles();
            active = false;
            appliedMultiplier = 1f;
            logger.LogInfo("Combat playback speed restored reason=" + reason
                + " timeScale=" + Time.timeScale.ToString("0.00"));
        }

        private void ApplyCamera(float multiplier)
        {
            Component current = FindCamera();
            if (current == null)
                return;

            if (camera != null && camera.GetInstanceID() != current.GetInstanceID())
                RestoreCamera();

            camera = current;
            if (!cameraSaved)
            {
                originalMinMoveSpeed = ReadFloat(cameraMinMoveField, camera, 0f);
                originalMaxMoveTime = ReadFloat(cameraMaxMoveField, camera, 0f);
                cameraSaved = originalMinMoveSpeed > 0f || originalMaxMoveTime > 0f;
            }

            if (!cameraSaved)
                return;

            WriteFloat(cameraMinMoveField, camera, originalMinMoveSpeed * multiplier);
            if (originalMaxMoveTime > 0f)
                WriteFloat(cameraMaxMoveField, camera, originalMaxMoveTime / multiplier);
            cameraApplied = true;
        }

        private void RestoreCamera()
        {
            if (!cameraApplied || camera == null)
            {
                cameraApplied = false;
                cameraSaved = false;
                camera = null;
                return;
            }

            WriteFloat(cameraMinMoveField, camera, originalMinMoveSpeed);
            WriteFloat(cameraMaxMoveField, camera, originalMaxMoveTime);
            cameraApplied = false;
            cameraSaved = false;
            camera = null;
        }

        private void ApplySpeeds(float multiplier)
        {
            if (mobileObjectType == null || speedField == null)
                return;

            UnityEngine.Object[] mobiles = FindObjects(mobileObjectType);
            if (mobiles == null)
                return;

            for (int i = 0; i < mobiles.Length; i++)
            {
                Component mobile = mobiles[i] as Component;
                if (mobile == null)
                    continue;

                int id = mobile.GetInstanceID();
                float original;
                if (!originalSpeeds.TryGetValue(id, out original))
                {
                    original = ReadFloat(speedField, mobile, -1f);
                    if (original < 0f)
                        continue;
                    originalSpeeds[id] = original;
                }

                WriteFloat(speedField, mobile, original * multiplier);
            }
        }

        private void RestoreSpeeds()
        {
            if (speedField == null)
            {
                originalSpeeds.Clear();
                return;
            }

            foreach (KeyValuePair<int, float> pair in originalSpeeds)
            {
                Component mobile = FindById(mobileObjectType, pair.Key);
                if (mobile != null)
                    WriteFloat(speedField, mobile, pair.Value);
            }
            originalSpeeds.Clear();
        }

        private void ApplyTurns(float multiplier)
        {
            if (mobileObjectType == null || turnSpeedField == null)
                return;

            UnityEngine.Object[] mobiles = FindObjects(mobileObjectType);
            if (mobiles == null)
                return;

            for (int i = 0; i < mobiles.Length; i++)
            {
                Component mobile = mobiles[i] as Component;
                if (mobile == null)
                    continue;

                int id = mobile.GetInstanceID();
                float original;
                if (!originalTurns.TryGetValue(id, out original))
                {
                    original = ReadFloat(turnSpeedField, mobile, -1f);
                    if (original < 0f)
                        continue;
                    originalTurns[id] = original;
                }

                WriteFloat(turnSpeedField, mobile, original * multiplier);
            }
        }

        private void RestoreTurns()
        {
            if (turnSpeedField == null)
            {
                originalTurns.Clear();
                return;
            }

            foreach (KeyValuePair<int, float> pair in originalTurns)
            {
                Component mobile = FindById(mobileObjectType, pair.Key);
                if (mobile != null)
                    WriteFloat(turnSpeedField, mobile, pair.Value);
            }
            originalTurns.Clear();
        }

        private void ApplyAnimators(float multiplier)
        {
            if (objectAnimatorType == null || multiplySpeedScales == null)
                return;

            UnityEngine.Object[] animators = FindObjects(objectAnimatorType);
            if (animators == null)
                return;

            for (int i = 0; i < animators.Length; i++)
            {
                Component animator = animators[i] as Component;
                if (animator == null)
                    continue;

                int id = animator.GetInstanceID();
                if (scaledAnimators.ContainsKey(id))
                    continue;

                try
                {
                    multiplySpeedScales.Invoke(animator, new object[] { multiplier });
                    scaledAnimators[id] = animator;
                }
                catch (Exception ex)
                {
                    logger.LogWarning("Could not raise ObjectAnimator speed on " + animator.gameObject.name + ": " + ex.Message);
                }
            }
        }

        private void RestoreAnimators()
        {
            if (multiplySpeedScales == null || Math.Abs(appliedMultiplier) < 0.001f)
            {
                scaledAnimators.Clear();
                return;
            }

            foreach (KeyValuePair<int, Component> pair in scaledAnimators)
            {
                if (pair.Value == null)
                    continue;
                try
                {
                    multiplySpeedScales.Invoke(pair.Value, new object[] { 1f / appliedMultiplier });
                }
                catch (Exception ex)
                {
                    logger.LogWarning("Could not restore ObjectAnimator speed: " + ex.Message);
                }
            }
            scaledAnimators.Clear();
        }

        private void ApplyProjectiles(float multiplier)
        {
            if (projectileType == null || projectileSpeedField == null)
                return;

            UnityEngine.Object[] projectiles = FindObjects(projectileType);
            if (projectiles == null)
                return;

            Dictionary<int, bool> live = new Dictionary<int, bool>();
            for (int i = 0; i < projectiles.Length; i++)
            {
                Component projectile = projectiles[i] as Component;
                if (projectile == null)
                    continue;

                int id = projectile.GetInstanceID();
                live[id] = true;
                float original;
                if (!originalProjectiles.TryGetValue(id, out original))
                {
                    original = ReadFloat(projectileSpeedField, projectile, -1f);
                    if (original <= 0f)
                        continue;
                    originalProjectiles[id] = original;
                    logger.LogInfo("Combat projectile speed applied name=" + projectile.gameObject.name
                        + " speed=" + original.ToString("0.00") + "->" + (original * multiplier).ToString("0.00"));
                }

                WriteFloat(projectileSpeedField, projectile, original * multiplier);
            }

            List<int> stale = new List<int>();
            foreach (KeyValuePair<int, float> pair in originalProjectiles)
            {
                if (!live.ContainsKey(pair.Key))
                    stale.Add(pair.Key);
            }
            for (int i = 0; i < stale.Count; i++)
                originalProjectiles.Remove(stale[i]);
        }

        private void RestoreProjectiles()
        {
            if (projectileSpeedField != null)
            {
                foreach (KeyValuePair<int, float> pair in originalProjectiles)
                {
                    Component projectile = FindById(projectileType, pair.Key);
                    if (projectile != null)
                        WriteFloat(projectileSpeedField, projectile, pair.Value);
                }
            }
            originalProjectiles.Clear();
        }

        private Component FindCamera()
        {
            if (cameraType == null)
                return null;
            UnityEngine.Object[] cameras = FindObjects(cameraType);
            if (cameras == null)
                return null;
            for (int i = 0; i < cameras.Length; i++)
            {
                Component component = cameras[i] as Component;
                if (component != null && component.gameObject.activeInHierarchy)
                    return component;
            }
            return null;
        }

        private Component FindById(Type type, int id)
        {
            UnityEngine.Object[] objects = FindObjects(type);
            if (objects == null)
                return null;
            for (int i = 0; i < objects.Length; i++)
            {
                Component component = objects[i] as Component;
                if (component != null && component.GetInstanceID() == id)
                    return component;
            }
            return null;
        }

        private void ResolveTypes()
        {
            if (mobileObjectType != null && objectAnimatorType != null && projectileType != null && cameraType != null)
                return;

            mobileObjectType = FindType("MobileObject");
            objectAnimatorType = FindType("ObjectAnimator");
            projectileType = FindType("Projectile");
            cameraType = FindType("BattleCameraController");
            if (mobileObjectType != null)
            {
                speedField = mobileObjectType.GetField("_speed", InstanceFlags);
                turnSpeedField = mobileObjectType.GetField("_turnSpeed", InstanceFlags);
            }
            if (projectileType != null)
                projectileSpeedField = projectileType.GetField("_speed", InstanceFlags);
            if (cameraType != null)
            {
                cameraMinMoveField = cameraType.GetField("_minMoveSpeed", InstanceFlags);
                cameraMaxMoveField = cameraType.GetField("_maxMoveTime", InstanceFlags);
            }
            if (objectAnimatorType != null)
                multiplySpeedScales = objectAnimatorType.GetMethod("MultiplySpeedScales", InstanceFlags, null, new Type[] { typeof(float) }, null);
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

        private static float ReadFloat(FieldInfo field, object target, float fallback)
        {
            if (field == null || target == null)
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

        private static void WriteFloat(FieldInfo field, object target, float value)
        {
            if (field == null || target == null)
                return;
            try
            {
                field.SetValue(target, value);
            }
            catch (Exception)
            {
            }
        }
    }
}
