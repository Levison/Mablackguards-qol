using System;
using System.Collections;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace Mablackguards.SkipFrozenTurns
{
    [BepInPlugin("qol.mablackguards.skipfrozenturns", "Blackguards 2 Skip Frozen Turns", "0.1.0")]
    public class SkipFrozenTurnsPlugin : BaseUnityPlugin
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private ConfigEntry<bool> offerSkip;
        private ConfigEntry<float> timeoutSeconds;
        private SkipFrozenTurnsOptionsMenu optionsMenu;

        private Type battleManagerType;
        private Type battleControllerType;
        private Type battlePlayerControllerType;
        private Type basicXaitControllerType;
        private Type activeObjectType;
        private Type mobileObjectType;
        private Type battleObjectType;

        private int trackedActorId;
        private string trackedActorName;
        private float stallStartedAt;
        private int lastProgressHash;
        private bool buttonVisible;
        private bool skipRequested;

        private void Awake()
        {
            offerSkip = Config.Bind("General", "OfferSkip", true, "Show a skip button after a combat turn stays frozen. Options > Game has Offer to skip frozen turns.");
            timeoutSeconds = Config.Bind("General", "TimeoutSeconds", 45f, "Seconds of no combat progress before the skip button appears.");
            optionsMenu = new SkipFrozenTurnsOptionsMenu(offerSkip, Logger);
            stallStartedAt = Time.realtimeSinceStartup;
            Logger.LogInfo("Skip frozen turns plugin loaded. OfferSkip=" + offerSkip.Value
                + " timeout=" + timeoutSeconds.Value.ToString("0") + "s");
        }

        private void Start()
        {
            ResolveTypes();
            optionsMenu.Start();
            Logger.LogInfo("Skip frozen turns hooks: BattleManager=" + Found(battleManagerType)
                + " ActiveObject=" + Found(activeObjectType)
                + " BattleController=" + Found(battleControllerType)
                + " BattlePlayerController=" + Found(battlePlayerControllerType)
                + " BasicXAITController=" + Found(basicXaitControllerType));
        }

        private void Update()
        {
            optionsMenu.Tick();
            ResolveTypes();

            if (skipRequested)
            {
                skipRequested = false;
                TrySkipCurrentTurn();
            }

            if (!offerSkip.Value)
            {
                ResetStall("feature-off");
                return;
            }

            object manager = FirstLive(battleManagerType);
            if (manager == null || IsPaused(manager))
            {
                ResetStall(manager == null ? "no-battle" : "paused");
                return;
            }

            Component actor = FindActiveActor();
            if (actor == null)
            {
                ResetStall("no-active-actor");
                return;
            }

            int actorId = actor.GetInstanceID();
            int progressHash = ComputeProgressHash(actor);
            if (actorId != trackedActorId || progressHash != lastProgressHash)
            {
                trackedActorId = actorId;
                trackedActorName = ReadActorName(actor);
                lastProgressHash = progressHash;
                stallStartedAt = Time.realtimeSinceStartup;
                if (buttonVisible)
                    Logger.LogInfo("Frozen-turn offer hidden actor=" + trackedActorName);
                buttonVisible = false;
                return;
            }

            float timeout = timeoutSeconds.Value;
            if (timeout < 5f)
                timeout = 5f;

            float stalledFor = Time.realtimeSinceStartup - stallStartedAt;
            if (!buttonVisible && stalledFor >= timeout)
            {
                buttonVisible = true;
                Logger.LogInfo("Frozen-turn offer shown actor=" + trackedActorName
                    + " stalled=" + stalledFor.ToString("0.0") + "s");
            }
        }

        private void OnGUI()
        {
            if (!buttonVisible || !offerSkip.Value)
                return;

            float width = 220f;
            float height = 36f;
            float x = (Screen.width - width) * 0.5f;
            float y = Screen.height - 84f;
            if (GUI.Button(new Rect(x, y, width, height), "Skip frozen turn"))
                skipRequested = true;
        }

        private void TrySkipCurrentTurn()
        {
            ResolveTypes();
            Component actor = FindActiveActor();
            if (actor == null)
            {
                Logger.LogWarning("Skip frozen turn clicked, but no active actor was found.");
                buttonVisible = false;
                return;
            }

            string actorName = ReadActorName(actor);
            Component battleObject = ReadComponentProperty(actor, "battleObject");
            Component controller = FindControllerFor(battleObject);
            int brokenWalks = BreakActiveWalks();
            string skipKind = "none";

            if (controller != null && battlePlayerControllerType != null
                && battlePlayerControllerType.IsAssignableFrom(controller.GetType()))
            {
                Invoke(controller, "EndTurn");
                skipKind = "player-end-turn";
            }
            else if (controller != null && basicXaitControllerType != null
                && basicXaitControllerType.IsAssignableFrom(controller.GetType()))
            {
                Invoke(controller, "SetBusy", false);
                ClearXaitKeepAlive(controller);
                skipKind = "xait-clear-busy";
            }
            else if (controller != null)
            {
                skipKind = "controller-" + controller.GetType().Name;
            }

            MonoBehaviour controllerBehaviour = controller as MonoBehaviour;
            if (controllerBehaviour != null)
            {
                try
                {
                    controllerBehaviour.StopAllCoroutines();
                    skipKind += "+stop-coroutines";
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("Could not stop controller coroutines: " + ex.Message);
                }
            }

            object manager = FirstLive(battleManagerType);
            int activeCount = ReadActiveObjectCount(manager);
            if (activeCount > 0 && !AnyWalking())
            {
                WriteActiveObjectCount(manager, 0);
                skipKind += "+clear-active-count";
            }

            Logger.LogInfo("Skip frozen turn actor=" + actorName
                + " kind=" + skipKind
                + " walksBroken=" + brokenWalks
                + " controller=" + (controller != null ? controller.GetType().Name : "none"));

            buttonVisible = false;
            stallStartedAt = Time.realtimeSinceStartup;
            lastProgressHash = 0;
        }

        private Component FindActiveActor()
        {
            UnityEngine.Object[] actors = FindObjects(activeObjectType);
            if (actors == null)
                return null;

            for (int i = 0; i < actors.Length; i++)
            {
                Component actor = actors[i] as Component;
                if (actor == null || !actor.gameObject.activeInHierarchy)
                    continue;
                if (ReadBool(actor, "isActive"))
                    return actor;
            }

            object manager = FirstLive(battleManagerType);
            if (manager == null)
                return null;
            return Invoke(manager, "GetNextObject") as Component;
        }

        private Component FindControllerFor(Component battleObject)
        {
            if (battleObject == null)
                return null;

            UnityEngine.Object[] controllers = FindObjects(battleControllerType);
            if (controllers == null)
                return null;

            int objectId = ReadInt(battleObject, "id", -1);
            for (int i = 0; i < controllers.Length; i++)
            {
                Component controller = controllers[i] as Component;
                if (controller == null)
                    continue;

                Component owned = Invoke(controller, "GetObject") as Component;
                if (owned != null && owned.GetInstanceID() == battleObject.GetInstanceID())
                    return controller;
                if (objectId >= 0 && ReadInt(controller, "objectId", -2) == objectId)
                    return controller;
            }

            return null;
        }

        private int ComputeProgressHash(Component actor)
        {
            int hash = actor.GetInstanceID();
            hash = hash * 31 + (AnyWalking() ? 1 : 0);
            hash = hash * 31 + ReadActiveObjectCount(FirstLive(battleManagerType));

            UnityEngine.Object[] objects = FindObjects(battleObjectType);
            if (objects == null)
                return hash;

            for (int i = 0; i < objects.Length; i++)
            {
                Component battleObject = objects[i] as Component;
                if (battleObject == null || !battleObject.gameObject.activeInHierarchy)
                    continue;

                Vector3 position = battleObject.transform.position;
                hash = hash * 31 + Quantize(position.x);
                hash = hash * 31 + Quantize(position.z);
            }

            return hash;
        }

        private int BreakActiveWalks()
        {
            UnityEngine.Object[] mobiles = FindObjects(mobileObjectType);
            if (mobiles == null)
                return 0;

            int broken = 0;
            for (int i = 0; i < mobiles.Length; i++)
            {
                Component mobile = mobiles[i] as Component;
                if (mobile == null || !ReadBool(mobile, "isWalking"))
                    continue;
                Invoke(mobile, "BreakWalk");
                broken++;
            }
            return broken;
        }

        private bool AnyWalking()
        {
            UnityEngine.Object[] mobiles = FindObjects(mobileObjectType);
            if (mobiles == null)
                return false;

            for (int i = 0; i < mobiles.Length; i++)
            {
                Component mobile = mobiles[i] as Component;
                if (mobile != null && mobile.gameObject.activeInHierarchy && ReadBool(mobile, "isWalking"))
                    return true;
            }
            return false;
        }

        private void ClearXaitKeepAlive(Component controller)
        {
            FieldInfo field = controller.GetType().GetField("_xaitNamespaces", InstanceFlags);
            if (field == null)
                return;

            IEnumerable namespaces = field.GetValue(controller) as IEnumerable;
            if (namespaces == null)
                return;

            foreach (object item in namespaces)
            {
                if (item == null)
                    continue;
                PropertyInfo keepAlive = item.GetType().GetProperty("keepAliveCounter", InstanceFlags);
                if (keepAlive != null && keepAlive.CanWrite)
                    keepAlive.SetValue(item, 0, null);
            }
        }

        private void ResetStall(string reason)
        {
            if (buttonVisible)
                Logger.LogInfo("Frozen-turn offer hidden reason=" + reason);
            buttonVisible = false;
            trackedActorId = 0;
            trackedActorName = "";
            lastProgressHash = 0;
            stallStartedAt = Time.realtimeSinceStartup;
        }

        private bool IsPaused(object manager)
        {
            if (Time.timeScale == 0f)
                return true;
            object paused = Invoke(manager, "IsPaused");
            return paused is bool && (bool)paused;
        }

        private int ReadActiveObjectCount(object manager)
        {
            if (manager == null)
                return 0;
            PropertyInfo property = manager.GetType().GetProperty("activeObjectCount", InstanceFlags);
            if (property == null || !property.CanRead)
                return 0;
            object value = property.GetValue(manager, null);
            return value is int ? (int)value : 0;
        }

        private void WriteActiveObjectCount(object manager, int value)
        {
            if (manager == null)
                return;
            PropertyInfo property = manager.GetType().GetProperty("activeObjectCount", InstanceFlags);
            if (property != null && property.CanWrite)
                property.SetValue(manager, value, null);
        }

        private string ReadActorName(Component actor)
        {
            Component battleObject = ReadComponentProperty(actor, "battleObject");
            if (battleObject != null)
            {
                object name = Invoke(battleObject, "GetName");
                if (name is string && ((string)name).Length > 0)
                    return (string)name;
                return battleObject.gameObject.name;
            }
            return actor.gameObject.name;
        }

        private void ResolveTypes()
        {
            if (battleManagerType != null && activeObjectType != null && battleControllerType != null)
                return;

            battleManagerType = FindType("BattleManager");
            battleControllerType = FindType("BattleController");
            battlePlayerControllerType = FindType("BattlePlayerController");
            basicXaitControllerType = FindType("BasicXAITController");
            activeObjectType = FindType("ActiveObject");
            mobileObjectType = FindType("MobileObject");
            battleObjectType = FindType("BattleObject");
        }

        private static Component ReadComponentProperty(object target, string name)
        {
            if (target == null)
                return null;
            PropertyInfo property = target.GetType().GetProperty(name, InstanceFlags);
            if (property == null || !property.CanRead)
                return null;
            return property.GetValue(target, null) as Component;
        }

        private static object Invoke(object target, string methodName)
        {
            return Invoke(target, methodName, null);
        }

        private static object Invoke(object target, string methodName, object arg)
        {
            if (target == null)
                return null;

            MethodInfo method;
            if (arg == null)
                method = target.GetType().GetMethod(methodName, InstanceFlags, null, new Type[0], null);
            else
                method = target.GetType().GetMethod(methodName, InstanceFlags, null, new Type[] { arg.GetType() }, null);

            if (method == null && arg is bool)
                method = target.GetType().GetMethod(methodName, InstanceFlags);

            if (method == null)
                return null;

            try
            {
                if (arg == null)
                    return method.Invoke(target, null);
                return method.Invoke(target, new object[] { arg });
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool ReadBool(object target, string name)
        {
            if (target == null)
                return false;
            PropertyInfo property = target.GetType().GetProperty(name, InstanceFlags);
            if (property != null && property.PropertyType == typeof(bool) && property.CanRead)
            {
                object value = property.GetValue(target, null);
                return value is bool && (bool)value;
            }
            FieldInfo field = target.GetType().GetField(name, InstanceFlags);
            if (field != null && field.FieldType == typeof(bool))
            {
                object value = field.GetValue(target);
                return value is bool && (bool)value;
            }
            return false;
        }

        private static int ReadInt(object target, string name, int fallback)
        {
            if (target == null)
                return fallback;
            PropertyInfo property = target.GetType().GetProperty(name, InstanceFlags);
            if (property != null && property.CanRead)
            {
                object value = property.GetValue(target, null);
                if (value is int)
                    return (int)value;
            }
            return fallback;
        }

        private static int Quantize(float value)
        {
            return (int)(value * 20f);
        }

        private static object FirstLive(Type type)
        {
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

        private static string Found(object value)
        {
            return value != null ? "yes" : "no";
        }
    }
}
