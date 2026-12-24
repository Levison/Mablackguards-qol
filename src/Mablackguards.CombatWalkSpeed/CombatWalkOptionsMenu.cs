using System;
using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace Mablackguards.CombatWalkSpeed
{
    // Adds a two-state Options row by cloning an existing GameOptionsPanel spinner.
    internal sealed class CombatWalkOptionsMenu
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string SpinnerName = "CombatWalkSpeedSpinner";
        private const string LabelName = "CombatWalkSpeedLabel";
        private const string RowName = "CombatWalkSpeedRow";

        private static CombatWalkOptionsMenu current;

        private readonly ConfigEntry<bool> speedEnabled;
        private readonly ManualLogSource logger;
        private Type panelType;
        private Type spinnerType;
        private Type locLabelType;
        private Type mainMenuType;
        private Type ingameMenuType;
        private Type fadePanelType;
        private Type localizationType;
        private bool typesResolved;
        private bool harmonyPatched;
        private bool loggedMissingTypes;
        private int lastMainPanelId;
        private int lastIngamePanelId;
        private bool lastMainActive;
        private bool lastIngameActive;

        public CombatWalkOptionsMenu(ConfigEntry<bool> speedEnabled, ManualLogSource logger)
        {
            this.speedEnabled = speedEnabled;
            this.logger = logger;
            current = this;
        }

        public void Start()
        {
            ResolveTypes();
            TryPatchHarmony();
            EnsureAllPanels();
            logger.LogInfo("Combat walk speed options menu: GameOptionsPanel=" + Found(panelType)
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
            current.HookSpinnerChange(__instance as Component);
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
            current.speedEnabled.Value = true;
            current.logger.LogInfo("Combat walk speed restored to default On");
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
                if (spinner != null)
                {
                    HookSpinnerChange(component);
                    if (applySavedValue)
                        SetSpinnerEnabled(spinner, speedEnabled.Value);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning("Could not update combat walk speed options row: " + ex.Message);
            }
        }

        private void SavePanel(object panel)
        {
            Component spinner = FindInjectedSpinner(panel as Component);
            if (spinner == null)
                return;

            bool enabled = ReadSpinnerEnabled(spinner);
            if (speedEnabled.Value == enabled)
                return;

            speedEnabled.Value = enabled;
            logger.LogInfo("Combat walk speed " + (enabled ? "enabled" : "disabled") + " from Options");
        }

        private Component EnsureRow(Component panel)
        {
            Component existing = FindInjectedSpinner(panel);
            if (existing != null)
                return existing;

            Component sourceSpinner = ReadComponentField(panel, "hexfieldSpinner");
            Component sourceLabel = ReadComponentField(panel, "hexfieldLabel");
            Component previousSpinner = ReadComponentField(panel, "verboseBattlelogSpinner");
            if (sourceSpinner == null)
            {
                sourceSpinner = ReadComponentField(panel, "verboseBattlelogSpinner");
                sourceLabel = ReadComponentField(panel, "verboseBattleLogLabel");
                previousSpinner = ReadComponentField(panel, "tutorialSpinner");
            }
            if (sourceSpinner == null || sourceLabel == null)
            {
                logger.LogWarning("GameOptionsPanel is missing a spinner row to clone.");
                return null;
            }

            Vector3 offset = RowOffset(sourceSpinner.transform, previousSpinner != null ? previousSpinner.transform : null);
            GameObject clonedSpinnerObject;
            GameObject clonedLabelObject;
            CloneRow(panel, sourceSpinner, sourceLabel, offset, out clonedSpinnerObject, out clonedLabelObject);
            if (clonedSpinnerObject == null || clonedLabelObject == null)
                return null;

            Component clonedSpinner = clonedSpinnerObject.GetComponent(spinnerType) as Component;
            if (clonedSpinner == null)
                clonedSpinner = clonedSpinnerObject.GetComponentInChildren(spinnerType) as Component;
            Component clonedLabel = clonedLabelObject.GetComponent(locLabelType) as Component;
            if (clonedLabel == null)
                clonedLabel = clonedLabelObject.GetComponentInChildren(locLabelType) as Component;
            if (clonedSpinner == null || clonedLabel == null)
            {
                logger.LogWarning("Cloned options row is missing UISpinner or label.");
                return null;
            }

            clonedSpinner.gameObject.name = SpinnerName;
            clonedLabel.gameObject.name = LabelName;
            RebindSpinnerButtons(clonedSpinner);
            ApplySpinnerStates(clonedSpinner);
            SetLabelText(clonedLabel, "Combat walk speed");
            RegisterFadeHandlers(panel, clonedSpinner);
            RefreshPanelWidgets(panel);
            RepairHiddenWidgetAlphas(panel);
            ExpandPanelIfNeeded(panel, clonedLabel.transform);
            SetSpinnerEnabled(clonedSpinner, speedEnabled.Value);

            logger.LogInfo("Added combat walk speed Options row on " + panel.gameObject.name
                + " offsetY=" + offset.y.ToString("0.0"));
            return clonedSpinner;
        }

        private void CloneRow(Component panel, Component sourceSpinner, Component sourceLabel, Vector3 offset, out GameObject clonedSpinnerObject, out GameObject clonedLabelObject)
        {
            clonedSpinnerObject = null;
            clonedLabelObject = null;

            Transform spinnerParent = sourceSpinner.transform.parent;
            Transform labelParent = sourceLabel.transform.parent;
            if (spinnerParent != null && spinnerParent == labelParent && spinnerParent != panel.transform)
            {
                GameObject row = UnityEngine.Object.Instantiate(spinnerParent.gameObject) as GameObject;
                if (row == null)
                    return;
                row.name = RowName;
                row.transform.parent = spinnerParent.parent;
                row.transform.localScale = spinnerParent.localScale;
                row.transform.localRotation = spinnerParent.localRotation;
                row.transform.localPosition = spinnerParent.localPosition + offset;
                clonedSpinnerObject = row;
                clonedLabelObject = row;
                return;
            }

            clonedSpinnerObject = UnityEngine.Object.Instantiate(sourceSpinner.gameObject) as GameObject;
            clonedLabelObject = UnityEngine.Object.Instantiate(sourceLabel.gameObject) as GameObject;
            if (clonedSpinnerObject == null || clonedLabelObject == null)
                return;

            clonedSpinnerObject.transform.parent = sourceSpinner.transform.parent;
            clonedLabelObject.transform.parent = sourceLabel.transform.parent;
            clonedSpinnerObject.transform.localScale = sourceSpinner.transform.localScale;
            clonedLabelObject.transform.localScale = sourceLabel.transform.localScale;
            clonedSpinnerObject.transform.localRotation = sourceSpinner.transform.localRotation;
            clonedLabelObject.transform.localRotation = sourceLabel.transform.localRotation;
            clonedSpinnerObject.transform.localPosition = sourceSpinner.transform.localPosition + offset;
            clonedLabelObject.transform.localPosition = sourceLabel.transform.localPosition + offset;
        }

        private static Vector3 RowOffset(Transform source, Transform previous)
        {
            if (previous != null)
            {
                Vector3 localDelta = source.localPosition - previous.localPosition;
                if (Math.Abs(localDelta.y) >= 1f)
                    return new Vector3(0f, localDelta.y, 0f);

                Vector3 worldDelta = source.position - previous.position;
                if (Math.Abs(worldDelta.y) >= 1f)
                    return new Vector3(0f, worldDelta.y, 0f);
            }
            return new Vector3(0f, -40f, 0f);
        }

        private void RebindSpinnerButtons(Component spinner)
        {
            FieldInfo incrementField = spinnerType.GetField("incrementButton", InstanceFlags);
            FieldInfo decrementField = spinnerType.GetField("decrementButton", InstanceFlags);
            if (incrementField == null || decrementField == null)
                return;

            Component increment = incrementField.GetValue(spinner) as Component;
            Component decrement = decrementField.GetValue(spinner) as Component;
            if (increment != null && increment.transform.IsChildOf(spinner.transform)
                && decrement != null && decrement.transform.IsChildOf(spinner.transform))
                return;

            Component[] buttons = spinner.GetComponentsInChildren(increment != null ? increment.GetType() : spinnerType, true) as Component[];
            if (buttons == null || buttons.Length < 2)
                return;

            Component left = null;
            Component right = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                string name = buttons[i].gameObject.name.ToLowerInvariant();
                if (name.Contains("left") || name.Contains("prev") || name.Contains("decrement"))
                    left = buttons[i];
                else if (name.Contains("right") || name.Contains("next") || name.Contains("increment"))
                    right = buttons[i];
            }
            if (left == null || right == null)
            {
                left = buttons[0];
                right = buttons[buttons.Length - 1];
            }

            incrementField.SetValue(spinner, right);
            decrementField.SetValue(spinner, left);
        }

        private void ApplySpinnerStates(Component spinner)
        {
            string[] states = ReadOnOffStates();
            MethodInfo setStates = spinnerType.GetMethod("SetStates", InstanceFlags, null, new Type[] { typeof(string[]) }, null);
            if (setStates != null)
                setStates.Invoke(spinner, new object[] { states });
        }

        private string[] ReadOnOffStates()
        {
            try
            {
                if (localizationType != null)
                {
                    MethodInfo get = localizationType.GetMethod("Get", StaticFlags, null, new Type[] { typeof(string) }, null);
                    if (get != null)
                    {
                        string packed = get.Invoke(null, new object[] { "mainmenu/options_vsync" }) as string;
                        if (!string.IsNullOrEmpty(packed) && packed.IndexOf(';') >= 0)
                            return packed.Split(new char[] { ';' });
                    }
                }
            }
            catch (Exception)
            {
            }
            return new string[] { "Off", "On" };
        }

        private void SetSpinnerEnabled(Component spinner, bool enabled)
        {
            PropertyInfo valueIndex = spinnerType.GetProperty("ValueIndex", InstanceFlags);
            if (valueIndex == null || !valueIndex.CanWrite)
                return;
            valueIndex.SetValue(spinner, enabled ? 1 : 0, null);
        }

        private bool ReadSpinnerEnabled(Component spinner)
        {
            PropertyInfo valueIndex = spinnerType.GetProperty("ValueIndex", InstanceFlags);
            if (valueIndex == null || !valueIndex.CanRead)
                return speedEnabled.Value;
            object value = valueIndex.GetValue(spinner, null);
            return value is int && ((int)value) != 0;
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

        private void RegisterFadeHandlers(Component panel, Component spinner)
        {
            if (fadePanelType == null)
                return;

            MethodInfo fadeIn = spinnerType.GetMethod("OnFadeIn", InstanceFlags);
            MethodInfo fadeOut = spinnerType.GetMethod("OnFadeOut", InstanceFlags);
            FieldInfo fadeInField = fadePanelType.GetField("onFadeIn", InstanceFlags);
            FieldInfo fadeOutField = fadePanelType.GetField("onFadeOut", InstanceFlags);
            if (fadeIn == null || fadeOut == null || fadeInField == null || fadeOutField == null)
                return;

            CombineFade(panel, fadeInField, fadeIn, spinner);
            CombineFade(panel, fadeOutField, fadeOut, spinner);
        }

        private static void CombineFade(Component panel, FieldInfo field, MethodInfo method, Component spinner)
        {
            Type actionType = field.FieldType;
            Delegate added = Delegate.CreateDelegate(actionType, spinner, method);
            Delegate existing = field.GetValue(panel) as Delegate;
            field.SetValue(panel, Delegate.Combine(existing, added));
        }

        private void HookSpinnerChange(Component panel)
        {
            Component spinner = FindInjectedSpinner(panel);
            if (spinner == null || panelType == null || spinnerType == null)
                return;

            FieldInfo changeField = spinnerType.GetField("onStateChange", InstanceFlags);
            MethodInfo changeMethod = panelType.GetMethod("OnSpinnerChange", InstanceFlags);
            if (changeField == null || changeMethod == null)
                return;

            Delegate added = Delegate.CreateDelegate(changeField.FieldType, panel, changeMethod);
            Delegate existing = changeField.GetValue(spinner) as Delegate;
            if (existing != null)
            {
                Delegate[] list = existing.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    if (object.ReferenceEquals(list[i].Target, panel) && list[i].Method.Name == "OnSpinnerChange")
                        return;
                }
            }
            changeField.SetValue(spinner, Delegate.Combine(existing, added));
        }

        private void RefreshPanelWidgets(Component panel)
        {
            MethodInfo refresh = panel.GetType().GetMethod("RefreshWidgets", InstanceFlags);
            if (refresh == null && fadePanelType != null)
                refresh = fadePanelType.GetMethod("RefreshWidgets", InstanceFlags);
            if (refresh != null)
                refresh.Invoke(panel, null);
        }

        // RefreshWidgets stores each widget's current alpha as the fade-in target.
        // Hidden Options panels sit at alpha 0, so a refresh while closed would
        // make the next Activate fade the whole Game panel in invisible.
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

            if (repaired > 0)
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
                resize.Invoke(panel, new object[] { size.x, size.y + 40f });
        }

        private Component FindInjectedSpinner(Component panel)
        {
            if (panel == null || spinnerType == null)
                return null;

            Transform named = panel.transform.Find(SpinnerName);
            if (named != null)
            {
                Component spinner = named.GetComponent(spinnerType) as Component;
                if (spinner != null)
                    return spinner;
            }

            Component[] spinners = panel.GetComponentsInChildren(spinnerType, true) as Component[];
            if (spinners == null)
                return null;
            for (int i = 0; i < spinners.Length; i++)
            {
                if (spinners[i] != null && spinners[i].gameObject.name == SpinnerName)
                    return spinners[i];
            }
            return null;
        }

        private object GetManagerPanel(Type managerType)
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

            FieldInfo panelField = managerType.GetField("gameOptionsPanel", InstanceFlags);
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

        private Component ReadComponentField(Component panel, string fieldName)
        {
            FieldInfo field = panelType.GetField(fieldName, InstanceFlags);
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

                object harmony = Activator.CreateInstance(harmonyType, new object[] { "qol.mablackguards.combatwalkspeed.options" });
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
                logger.LogWarning("Could not patch GameOptionsPanel: " + ex.Message + ". Options changes will apply as soon as the spinner moves.");
            }
        }

        private void PatchOne(object harmony, MethodInfo patch, Type harmonyMethodType, string gameMethod, string hookMethod, bool prefix)
        {
            MethodInfo original = panelType.GetMethod(gameMethod, InstanceFlags);
            MethodInfo hook = typeof(CombatWalkOptionsMenu).GetMethod(hookMethod, StaticFlags);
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
            if (typesResolved && panelType != null)
                return;

            panelType = FindType("GameOptionsPanel");
            spinnerType = FindType("UISpinner");
            locLabelType = FindType("UILocalicedLabel");
            mainMenuType = FindType("MainMenuManager");
            ingameMenuType = FindType("IngameMenuManager");
            fadePanelType = FindType("FadeMenuPanel");
            localizationType = FindType("Localization");
            typesResolved = panelType != null && spinnerType != null && locLabelType != null;
            if (!typesResolved && !loggedMissingTypes && panelType == null)
            {
                // Main menu types can appear after the first scene load.
                loggedMissingTypes = false;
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
