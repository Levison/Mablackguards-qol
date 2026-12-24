using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Mablackguards.CombatWalkDebug
{
    // Shared gate for later combat-walk plugins. Tick once per frame, then read Current.
    public static class CombatWalkWindow
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly CombatWalkSnapshot State = new CombatWalkSnapshot();
        private static readonly Dictionary<int, Vector3> LastPositions = new Dictionary<int, Vector3>();

        private static int lastTickFrame = -1;
        private static bool typesResolved;
        private static Type battleControllerType;
        private static Type battleManagerType;
        private static Type battleObjectType;
        private static Type battleXaitType;
        private static Type battleCameraType;
        private static Type mobileObjectType;

        public static CombatWalkSnapshot Current
        {
            get { return State; }
        }

        public static bool IsOpen
        {
            get { return State.IsOpen; }
        }

        public static string DescribeTypes()
        {
            ResolveTypes();
            return "BattleController=" + Found(battleControllerType)
                + " BattleManager=" + Found(battleManagerType)
                + " BattleObject=" + Found(battleObjectType)
                + " BattleXAITScript=" + Found(battleXaitType)
                + " BattleCameraController=" + Found(battleCameraType)
                + " MobileObject=" + Found(mobileObjectType);
        }

        public static void Tick(float moveEpsilon)
        {
            if (Time.frameCount == lastTickFrame)
                return;
            lastTickFrame = Time.frameCount;

            ResolveTypes();

            string battleSignal;
            bool inBattle = DetectBattle(out battleSignal);
            bool paused = DetectPause();
            string walkSignal;
            string walkerName;
            int movingCount;
            bool walking = DetectWalk(moveEpsilon, out walkSignal, out walkerName, out movingCount);

            State.InBattle = inBattle;
            State.Paused = paused;
            State.Walking = walking && inBattle && !paused;
            State.MovingUnitCount = State.Walking ? movingCount : 0;
            State.WalkerName = State.Walking ? walkerName : "";
            State.BattleSignal = battleSignal;
            State.WalkSignal = State.Walking ? walkSignal : "none";

            if (!inBattle)
                LastPositions.Clear();
        }

        private static void ResolveTypes()
        {
            if (typesResolved)
                return;

            battleControllerType = FindType("BattleController");
            battleManagerType = FindType("BattleManager");
            battleObjectType = FindType("BattleObject");
            battleXaitType = FindType("BattleXAITScript");
            battleCameraType = FindType("BattleCameraController");
            mobileObjectType = FindType("MobileObject");
            typesResolved = battleControllerType != null
                || battleManagerType != null
                || mobileObjectType != null;
        }

        private static bool DetectBattle(out string signal)
        {
            if (HasLiveBehaviour(battleControllerType))
            {
                signal = "BattleController";
                return true;
            }

            if (HasStartedBattleObject())
            {
                signal = "BattleObject.startedBattle";
                return true;
            }

            if (HasLiveBehaviour(battleManagerType) && HasLiveBehaviour(battleXaitType))
            {
                signal = "BattleManager+BattleXAITScript";
                return true;
            }

            signal = "none";
            return false;
        }

        private static bool DetectPause()
        {
            if (Time.timeScale == 0f)
                return true;

            object manager = FirstLiveBehaviour(battleManagerType);
            if (manager == null)
                return false;

            if (InvokeBool(manager, "IsPaused"))
                return true;

            return false;
        }

        private static bool DetectWalk(float moveEpsilon, out string signal, out string walkerName, out int movingCount)
        {
            signal = "none";
            walkerName = "";
            movingCount = 0;

            if (mobileObjectType != null)
            {
                UnityEngine.Object[] mobiles = FindObjects(mobileObjectType);
                if (mobiles != null)
                {
                    for (int i = 0; i < mobiles.Length; i++)
                    {
                        Component component = mobiles[i] as Component;
                        if (component == null || !component.gameObject.activeInHierarchy)
                            continue;
                        if (!ReadBool(component, "isWalking"))
                            continue;

                        movingCount++;
                        if (walkerName.Length == 0)
                            walkerName = component.gameObject.name;
                    }
                }

                if (movingCount > 0)
                {
                    signal = "MobileObject.isWalking";
                    return true;
                }
            }

            if (battleXaitType == null)
                return false;

            UnityEngine.Object[] objects = FindObjects(battleXaitType);
            if (objects == null || objects.Length == 0)
                return false;

            float epsilonSq = moveEpsilon * moveEpsilon;
            Dictionary<int, Vector3> seen = new Dictionary<int, Vector3>();

            for (int i = 0; i < objects.Length; i++)
            {
                Component component = objects[i] as Component;
                if (component == null || !component.gameObject.activeInHierarchy)
                    continue;

                int id = component.GetInstanceID();
                Vector3 position = component.transform.position;
                seen[id] = position;

                Vector3 previous;
                if (!LastPositions.TryGetValue(id, out previous))
                    continue;

                Vector3 delta = position - previous;
                if (delta.sqrMagnitude <= epsilonSq)
                    continue;

                movingCount++;
                if (walkerName.Length == 0)
                    walkerName = component.gameObject.name;
            }

            LastPositions.Clear();
            foreach (KeyValuePair<int, Vector3> pair in seen)
                LastPositions[pair.Key] = pair.Value;

            if (movingCount == 0)
                return false;

            signal = "BattleXAITScript.position";
            return true;
        }

        private static bool HasStartedBattleObject()
        {
            if (battleObjectType == null)
                return false;

            UnityEngine.Object[] objects = FindObjects(battleObjectType);
            if (objects == null)
                return false;

            for (int i = 0; i < objects.Length; i++)
            {
                if (ReadBool(objects[i], "startedBattle"))
                    return true;
            }

            return false;
        }

        private static bool HasLiveBehaviour(Type type)
        {
            return FirstLiveBehaviour(type) != null;
        }

        private static object FirstLiveBehaviour(Type type)
        {
            if (type == null)
                return null;

            UnityEngine.Object[] objects = FindObjects(type);
            if (objects == null)
                return null;

            for (int i = 0; i < objects.Length; i++)
            {
                Component component = objects[i] as Component;
                if (component != null && component.gameObject.activeInHierarchy)
                    return component;
            }

            return null;
        }

        private static bool InvokeBool(object target, string methodName)
        {
            if (target == null)
                return false;

            MethodInfo method = target.GetType().GetMethod(methodName, InstanceFlags);
            if (method == null || method.ReturnType != typeof(bool) || method.GetParameters().Length != 0)
                return false;

            try
            {
                return (bool)method.Invoke(target, null);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool ReadBool(object target, string name)
        {
            if (target == null)
                return false;

            Type type = target.GetType();
            PropertyInfo property = type.GetProperty(name, InstanceFlags);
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

            FieldInfo field = type.GetField(name, InstanceFlags);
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

            MethodInfo getter = type.GetMethod("get_" + name, InstanceFlags);
            if (getter != null && getter.ReturnType == typeof(bool) && getter.GetParameters().Length == 0)
            {
                try
                {
                    return (bool)getter.Invoke(target, null);
                }
                catch (Exception)
                {
                    return false;
                }
            }

            return false;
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

        private static string Found(Type type)
        {
            return type != null ? "yes" : "no";
        }
    }
}
