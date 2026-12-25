using System;
using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace Mablackguards.SkipFrozenTurns
{
    // Adds Options > Game > Offer to skip frozen turns by cloning a GameOptionsPanel spinner.
    internal sealed class SkipFrozenTurnsOptionsMenu
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string SpinnerName = "SkipFrozenTurnsSpinner";
        private const string LabelName = "SkipFrozenTurnsLabel";

        private static SkipFrozenTurnsOptionsMenu current;

        private readonly ConfigEntry<bool> offerSkip;
        private readonly ManualLogSource logger;
        private Type panelType;
        private Type spinnerType;
        private Type locLabelType;
        private Type uiWidgetType;
        private Type colliderType;
        private Type mainMenuType;
        private Type ingameMenuType;
        private Type fadePanelType;
        private bool typesResolved;
        private bool harmonyPatched;
        private bool loggedMissingRow;
        private int lastMainPanelId;
        private int lastIngamePanelId;
        private bool lastMainActive;
        private bool lastIngameActive;

        public SkipFrozenTurnsOptionsMenu(ConfigEntry<bool> offerSkip, ManualLogSource logger)
        {
            this.offerSkip = offerSkip;
            this.logger = logger;
            current = this;
        }

        public void Start()
        {
            ResolveTypes();
            TryPatchHarmony();
            EnsureAllPanels();
            logger.LogInfo("Skip frozen turns options menu: GameOptionsPanel=" + Found(panelType)
                + " UISpinner=" + Found(spinnerType)
                + " harmony=" + (harmonyPatched ? "yes" : "no"));
        }

        public void Tick()
        {
            ResolveTypes();
            if (panelType == null)
                return;

            EnsureAllPanels();
            if (!harmonyPatched)
                PollPanel(GetManagerPanel(mainMenuType), ref lastMainPanelId, ref lastMainActive);
            if (!harmonyPatched)
                PollPanel(GetManagerPanel(ingameMenuType), ref lastIngamePanelId, ref lastIngameActive);
        }

        public static void AfterRefreshValues(object __instance)
        {
            if (current == null || __instance == null)
                return;
            current.SyncPanel(__instance, true);
        }

        public static void AfterActivateFinished(object __instance)
        {
            if (current == null || __instance == null)
                return;
            current.SyncPanel(__instance, true);
        }

        public static void BeforeConfirmSave(object __instance)
        {
            if (current == null || __instance == null)
                return;
            current.SavePanel(__instance);
        }

        public static void BeforeRestoreDefaults(object __instance)
        {
            if (current == null)
                return;
            current.offerSkip.Value = true;
            current.logger.LogInfo("Offer to skip frozen turns restored to On");
            current.SyncPanel(__instance, true);
        }

        public void OnInjectedSpinnerChanged(int stateIndex)
        {
            NotifyPanelChanged(GetManagerPanel(mainMenuType));
            NotifyPanelChanged(GetManagerPanel(ingameMenuType));
        }

        private void NotifyPanelChanged(object panel)
        {
            Component component = panel as Component;
            if (component == null || panelType == null || FindInjectedSpinner(component) == null)
                return;

            FieldInfo changeField = panelType.GetField("onValueChange", InstanceFlags);
            if (changeField == null)
                return;
            object change = changeField.GetValue(component);
            if (change == null)
                return;
            MethodInfo invoke = change.GetType().GetMethod("Invoke", InstanceFlags);
            if (invoke != null)
                invoke.Invoke(change, null);
        }

        private void PollPanel(object panel, ref int lastId, ref bool lastActive)
        {
            Component component = panel as Component;
            if (component == null)
                return;

            int id = component.GetInstanceID();
            bool active = IsPanelActive(panel);
            if (id != lastId || (active && !lastActive))
                SyncPanel(panel, true);
            else if (active)
                SavePanel(panel);

            lastId = id;
            lastActive = active;
        }

        private void EnsureAllPanels()
        {
            SyncPanel(GetManagerPanel(mainMenuType), false);
            SyncPanel(GetManagerPanel(ingameMenuType), false);
        }

        private void SyncPanel(object panel, bool applySavedValue)
        {
            Component component = panel as Component;
            if (component == null)
                return;

            try
            {
                Component spinner = EnsureRow(component);
                if (spinner == null)
                    return;
                HookSpinnerChange(spinner);
                if (applySavedValue)
                {
                    IncludeSpinnerColliders(component, spinner);
                    SetSpinnerOn(spinner, offerSkip.Value);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning("Could not update skip frozen turns options row: " + ex.Message);
            }
        }

        private void SavePanel(object panel)
        {
            Component component = panel as Component;
            Component spinner = FindInjectedSpinner(component);
            if (spinner == null)
                return;

            bool enabled = ReadSpinnerOn(spinner);
            if (offerSkip.Value == enabled)
                return;

            offerSkip.Value = enabled;
            logger.LogInfo("Offer to skip frozen turns set to " + (enabled ? "On" : "Off") + " from Options");
        }

        private Component EnsureRow(Component panel)
        {
            Component existing = FindInjectedSpinner(panel);
            if (existing != null)
                return existing;

            Component sourceSpinner = ReadComponentField(panel, panelType, "hexfieldSpinner");
            Component sourceLabel = ReadComponentField(panel, panelType, "hexfieldLabel");
            Component previousSpinner = ReadComponentField(panel, panelType, "verboseBattlelogSpinner");
            if (sourceSpinner == null || sourceLabel == null)
            {
                if (!loggedMissingRow)
                {
                    logger.LogWarning("GameOptionsPanel is missing a row to place Offer to skip frozen turns.");
                    loggedMissingRow = true;
                }
                return null;
            }

            Transform walkSlider = FindNamedTransform(panel, "CombatWalkSpeedSlider");
            Vector3 offset = RowOffset(sourceSpinner.transform, previousSpinner != null ? previousSpinner.transform : null);
            GameObject clonedLabelObject = UnityEngine.Object.Instantiate(sourceLabel.gameObject) as GameObject;
            GameObject clonedSpinnerObject = UnityEngine.Object.Instantiate(sourceSpinner.gameObject) as GameObject;
            if (clonedLabelObject == null || clonedSpinnerObject == null)
                return null;

            Vector3 labelLocal = sourceLabel.transform.localPosition + offset;
            Vector3 spinnerLocal = sourceSpinner.transform.localPosition + offset;
            if (walkSlider != null)
            {
                float extra = offset.y;
                if (Math.Abs(extra) < 1f)
                    extra = -40f;
                labelLocal.y = walkSlider.localPosition.y + extra;
                spinnerLocal.y = walkSlider.localPosition.y + extra;
            }

            PlaceClone(clonedLabelObject, sourceLabel.transform, labelLocal);
            PlaceClone(clonedSpinnerObject, sourceSpinner.transform, spinnerLocal);
            RebindWidgets(clonedLabelObject);
            RebindWidgets(clonedSpinnerObject);

            Component clonedSpinner = clonedSpinnerObject.GetComponent(spinnerType) as Component;
            if (clonedSpinner == null)
                clonedSpinner = clonedSpinnerObject.GetComponentInChildren(spinnerType) as Component;
            Component clonedLabel = clonedLabelObject.GetComponent(locLabelType) as Component;
            if (clonedLabel == null)
                clonedLabel = clonedLabelObject.GetComponentInChildren(locLabelType) as Component;
            if (clonedSpinner == null || clonedLabel == null)
            {
                logger.LogWarning("Cloned skip frozen turns row is missing UISpinner or label.");
                return null;
            }

            clonedSpinner.gameObject.name = SpinnerName;
            clonedLabel.gameObject.name = LabelName;
            PrepareSpinner(clonedSpinner);
            HookSpinnerChange(clonedSpinner);
            IncludeSpinnerColliders(panel, clonedSpinner);
            SetLabelText(clonedLabel, "Offer to skip frozen turns");
            RefreshPanelWidgets(panel);
            RepairHiddenWidgetAlphas(panel);
            ExpandPanelIfNeeded(panel, clonedLabel.transform);
            SetSpinnerOn(clonedSpinner, offerSkip.Value);

            logger.LogInfo("Added Offer to skip frozen turns Options row on " + panel.gameObject.name
                + " enabled=" + offerSkip.Value
                + " labelLocal=" + clonedLabelObject.transform.localPosition
                + " spinnerLocal=" + clonedSpinnerObject.transform.localPosition);
            return clonedSpinner;
        }

        private static void PlaceClone(GameObject clone, Transform source, Vector3 localPosition)
        {
            clone.transform.parent = source.parent;
            clone.transform.localScale = source.localScale;
            clone.transform.localRotation = source.localRotation;
            clone.transform.localPosition = localPosition;
        }

        private static Vector3 RowOffset(Transform source, Transform previous)
        {
            if (previous != null)
            {
                Vector3 localDelta = source.localPosition - previous.localPosition;
                if (Math.Abs(localDelta.y) >= 1f)
                    return new Vector3(0f, localDelta.y, 0f);
            }
            return new Vector3(0f, -40f, 0f);
        }

        private void PrepareSpinner(Component spinner)
        {
            FieldInfo eventReceiver = spinnerType.GetField("eventReceiver", InstanceFlags);
            FieldInfo functionName = spinnerType.GetField("functionName", InstanceFlags);
            if (eventReceiver != null)
                eventReceiver.SetValue(spinner, null);
            if (functionName != null)
                functionName.SetValue(spinner, "");

            MethodInfo setStates = spinnerType.GetMethod("SetStates", InstanceFlags, null, new Type[] { typeof(string[]) }, null);
            if (setStates != null)
                setStates.Invoke(spinner, new object[] { new string[] { "Off", "On" } });
        }

        private void HookSpinnerChange(Component spinner)
        {
            if (spinner == null || spinnerType == null)
                return;

            FieldInfo changeField = spinnerType.GetField("onStateChange", InstanceFlags);
            MethodInfo changeMethod = typeof(SkipFrozenTurnsOptionsMenu).GetMethod("OnInjectedSpinnerChanged", InstanceFlags);
            if (changeField == null || changeMethod == null)
                return;

            Delegate added = Delegate.CreateDelegate(changeField.FieldType, this, changeMethod);
            Delegate existing = changeField.GetValue(spinner) as Delegate;
            if (existing != null)
            {
                Delegate[] list = existing.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    if (object.ReferenceEquals(list[i].Target, this) && list[i].Method.Name == "OnInjectedSpinnerChanged")
                        return;
                }
            }
            changeField.SetValue(spinner, Delegate.Combine(existing, added));
        }

        private void SetSpinnerOn(Component spinner, bool enabled)
        {
            PropertyInfo valueIndex = spinnerType.GetProperty("ValueIndex", InstanceFlags);
            if (valueIndex != null && valueIndex.CanWrite)
                valueIndex.SetValue(spinner, enabled ? 1 : 0, null);

            MethodInfo set = spinnerType.GetMethod("Set", InstanceFlags, null, new Type[] { typeof(int) }, null);
            if (set != null)
                set.Invoke(spinner, new object[] { enabled ? 1 : 0 });
        }

        private bool ReadSpinnerOn(Component spinner)
        {
            PropertyInfo valueIndex = spinnerType.GetProperty("ValueIndex", InstanceFlags);
            if (valueIndex != null && valueIndex.CanRead)
            {
                object value = valueIndex.GetValue(spinner, null);
                if (value is int)
                    return ((int)value) != 0;
            }
            return offerSkip.Value;
        }

        private void IncludeSpinnerColliders(Component panel, Component spinner)
        {
            if (panel == null || spinner == null)
                return;
            if (IsPanelActive(panel))
            {
                RefreshPanelWidgets(panel);
                RepairHiddenWidgetAlphas(panel);
            }
            if (colliderType == null || fadePanelType == null)
                return;

            MethodInfo include = fadePanelType.GetMethod("IncludeCollider", InstanceFlags);
            PropertyInfo enabled = colliderType.GetProperty("enabled", InstanceFlags);
            Component[] colliders = spinner.GetComponentsInChildren(colliderType, true) as Component[];
            if (colliders == null)
                return;

            bool active = IsPanelActive(panel);
            for (int i = 0; i < colliders.Length; i++)
            {
                Component collider = colliders[i];
                if (collider == null)
                    continue;
                if (include != null)
                    include.Invoke(panel, new object[] { collider });
                if (enabled != null && enabled.CanWrite)
                    enabled.SetValue(collider, active, null);
            }
        }

        private void RebindWidgets(GameObject root)
        {
            if (root == null || uiWidgetType == null)
                return;

            MethodInfo createPanel = uiWidgetType.GetMethod("CreatePanel", InstanceFlags);
            MethodInfo checkParent = uiWidgetType.GetMethod("CheckParent", InstanceFlags);
            Component[] widgets = root.GetComponentsInChildren(uiWidgetType, true) as Component[];
            if (widgets == null)
                return;

            for (int i = 0; i < widgets.Length; i++)
            {
                if (widgets[i] == null)
                    continue;
                if (checkParent != null)
                    checkParent.Invoke(widgets[i], null);
                if (createPanel != null)
                    createPanel.Invoke(widgets[i], null);
            }
        }

        private void SetLabelText(Component locLabel, string text)
        {
            FieldInfo keyField = locLabelType.GetField("_localicedKey", InstanceFlags);
            FieldInfo fixedField = locLabelType.GetField("_hasFixedText", InstanceFlags);
            if (keyField != null)
                keyField.SetValue(locLabel, "");
            if (fixedField != null)
                fixedField.SetValue(locLabel, true);

            MethodInfo setText = locLabelType.GetMethod("SetText", InstanceFlags, null, new Type[] { typeof(string) }, null);
            if (setText != null)
            {
                setText.Invoke(locLabel, new object[] { text });
                return;
            }

            PropertyInfo uiLabel = locLabelType.GetProperty("uiLabel", InstanceFlags);
            if (uiLabel == null)
                return;
            object label = uiLabel.GetValue(locLabel, null);
            if (label == null)
                return;
            PropertyInfo textProperty = label.GetType().GetProperty("text", InstanceFlags);
            if (textProperty != null && textProperty.CanWrite)
                textProperty.SetValue(label, text, null);
        }

        private void RefreshPanelWidgets(Component panel)
        {
            MethodInfo refresh = panel.GetType().GetMethod("RefreshWidgets", InstanceFlags);
            if (refresh == null && fadePanelType != null)
                refresh = fadePanelType.GetMethod("RefreshWidgets", InstanceFlags);
            if (refresh != null)
                refresh.Invoke(panel, null);
        }

        private void RepairHiddenWidgetAlphas(Component panel)
        {
            if (fadePanelType == null || panel == null)
                return;

            FieldInfo widgetsField = fadePanelType.GetField("_childWidgets", InstanceFlags);
            if (widgetsField == null)
                return;

            IDictionary widgets = widgetsField.GetValue(panel) as IDictionary;
            if (widgets == null || widgets.Count == 0)
                return;

            ArrayList keys = new ArrayList(widgets.Keys);
            int repaired = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                object key = keys[i];
                object value = widgets[key];
                if (value is float && ((float)value) <= 0.01f)
                {
                    widgets[key] = 1f;
                    repaired++;
                }
            }

            if (repaired > 0 && IsPanelActive(panel))
                logger.LogInfo("Restored " + repaired + " hidden Options widget alphas on " + panel.gameObject.name);
        }

        private void ExpandPanelIfNeeded(Component panel, Transform clonedLabel)
        {
            FieldInfo backgroundField = panel.GetType().GetField("panelBackground", InstanceFlags);
            if (backgroundField == null)
                return;
            Transform background = backgroundField.GetValue(panel) as Transform;
            if (background == null)
                return;

            MethodInfo resize = panel.GetType().GetMethod("ResizePanel", InstanceFlags);
            PropertyInfo panelSize = panel.GetType().GetProperty("PanelSize", InstanceFlags);
            if (resize == null || panelSize == null)
                return;

            object sizeValue = panelSize.GetValue(panel, null);
            if (!(sizeValue is Vector3))
                return;

            Vector3 size = (Vector3)sizeValue;
            float overflow = background.position.y - clonedLabel.position.y;
            if (overflow < 24f)
                resize.Invoke(panel, new object[] { size.x, size.y + 80f });
        }

        private Component FindInjectedSpinner(Component panel)
        {
            return FindNamedChild(panel, SpinnerName, spinnerType);
        }

        private Transform FindNamedTransform(Component panel, string objectName)
        {
            if (panel == null)
                return null;
            Transform named = panel.transform.Find(objectName);
            if (named != null)
                return named;

            Component[] transforms = panel.GetComponentsInChildren(typeof(Transform), true) as Component[];
            if (transforms == null)
                return null;
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null && transforms[i].gameObject.name == objectName)
                    return transforms[i].transform;
            }
            return null;
        }

        private Component FindNamedChild(Component panel, string objectName, Type componentType)
        {
            if (panel == null || componentType == null)
                return null;

            Transform named = panel.transform.Find(objectName);
            if (named != null)
            {
                Component component = named.GetComponent(componentType) as Component;
                if (component != null)
                    return component;
            }

            Component[] components = panel.GetComponentsInChildren(componentType, true) as Component[];
            if (components == null)
                return null;
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] != null && components[i].gameObject.name == objectName)
                    return components[i];
            }
            return null;
        }

        private object GetManagerPanel(Type managerType)
        {
            return GetManagerField(managerType, "gameOptionsPanel");
        }

        private object GetManagerField(Type managerType, string fieldName)
        {
            if (managerType == null)
                return null;

            PropertyInfo instanceProperty = managerType.GetProperty("Instance", StaticFlags);
            object manager = instanceProperty != null ? instanceProperty.GetValue(null, null) : null;
            if (manager == null)
            {
                FieldInfo instanceField = managerType.GetField("_instance", StaticFlags);
                if (instanceField != null)
                    manager = instanceField.GetValue(null);
            }
            if (manager == null)
                return null;

            FieldInfo panelField = managerType.GetField(fieldName, InstanceFlags);
            return panelField != null ? panelField.GetValue(manager) : null;
        }

        private bool IsPanelActive(object panel)
        {
            if (panel == null)
                return false;
            MethodInfo isActive = panel.GetType().GetMethod("IsActive", InstanceFlags);
            if (isActive == null)
                return false;
            object value = isActive.Invoke(panel, null);
            return value is bool && (bool)value;
        }

        private Component ReadComponentField(Component panel, Type type, string fieldName)
        {
            if (panel == null || type == null)
                return null;
            FieldInfo field = type.GetField(fieldName, InstanceFlags);
            if (field == null)
                return null;
            return field.GetValue(panel) as Component;
        }

        private void TryPatchHarmony()
        {
            if (harmonyPatched || panelType == null)
                return;

            try
            {
                Type harmonyType = FindType("HarmonyLib.Harmony");
                Type harmonyMethodType = FindType("HarmonyLib.HarmonyMethod");
                if (harmonyType == null || harmonyMethodType == null)
                {
                    logger.LogWarning("Harmony is unavailable. Options changes will apply as soon as the spinner moves.");
                    return;
                }

                object harmony = Activator.CreateInstance(harmonyType, new object[] { "qol.mablackguards.skipfrozenturns.options" });
                MethodInfo patch = harmonyType.GetMethod("Patch", new Type[] {
                    typeof(MethodBase), harmonyMethodType, harmonyMethodType, harmonyMethodType, harmonyMethodType
                });
                if (patch == null)
                {
                    logger.LogWarning("Harmony.Patch was not found. Options changes will apply as soon as the spinner moves.");
                    return;
                }

                PatchOne(harmony, patch, harmonyMethodType, "RefreshValues", "AfterRefreshValues", false);
                PatchOne(harmony, patch, harmonyMethodType, "ActivateFinished", "AfterActivateFinished", false);
                PatchOne(harmony, patch, harmonyMethodType, "OnConfirmSaveChanges", "BeforeConfirmSave", true);
                PatchOne(harmony, patch, harmonyMethodType, "OnRestoreDefaultClick", "BeforeRestoreDefaults", true);
                harmonyPatched = true;
            }
            catch (Exception ex)
            {
                harmonyPatched = false;
                logger.LogWarning("Could not patch GameOptionsPanel: " + ex.Message);
            }
        }

        private void PatchOne(object harmony, MethodInfo patch, Type harmonyMethodType, string gameMethod, string hookMethod, bool prefix)
        {
            MethodInfo original = panelType.GetMethod(gameMethod, InstanceFlags);
            MethodInfo hook = typeof(SkipFrozenTurnsOptionsMenu).GetMethod(hookMethod, StaticFlags);
            if (original == null || hook == null)
                throw new MissingMethodException(gameMethod);

            object harmonyMethod = Activator.CreateInstance(harmonyMethodType, new object[] { hook });
            if (prefix)
                patch.Invoke(harmony, new object[] { original, harmonyMethod, null, null, null });
            else
                patch.Invoke(harmony, new object[] { original, null, harmonyMethod, null, null });
        }

        private void ResolveTypes()
        {
            if (typesResolved && panelType != null && spinnerType != null)
                return;

            panelType = FindType("GameOptionsPanel");
            spinnerType = FindType("UISpinner");
            locLabelType = FindType("UILocalicedLabel");
            uiWidgetType = FindType("UIWidget");
            colliderType = FindType("Collider");
            if (colliderType == null)
                colliderType = typeof(Collider);
            mainMenuType = FindType("MainMenuManager");
            ingameMenuType = FindType("IngameMenuManager");
            fadePanelType = FindType("FadeMenuPanel");
            typesResolved = panelType != null && spinnerType != null && locLabelType != null
                && uiWidgetType != null && colliderType != null;
        }

        private static Type FindType(string name)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(name, false);
                if (type != null)
                    return type;
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (Exception)
                {
                    continue;
                }
                for (int j = 0; j < types.Length; j++)
                {
                    if (types[j] != null && types[j].Name == name)
                        return types[j];
                }
            }
            return null;
        }

        private static string Found(object value)
        {
            return value != null ? "yes" : "no";
        }
    }
}
