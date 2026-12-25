using System;
using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace Mablackguards.CombatWalkSpeed
{
    // Logarithmic combat-walk multiplier. Slider 0..1, 1.0x at 25%, 15x at the right end.
    internal static class CombatWalkSpeedCurve
    {
        public const float MaxSpeed = 15f;
        public const float NormalSlider = 0.25f;
        private const float NormalSnap = 0.012f;

        public static float MinSpeed
        {
            get { return SliderToSpeedUnsnapped(0f); }
        }

        public static float SliderToSpeed(float slider)
        {
            slider = Clamp01(slider);
            if (Math.Abs(slider - NormalSlider) <= NormalSnap)
                return 1f;

            float speed = SliderToSpeedUnsnapped(slider);
            if (Math.Abs(speed - 1f) < 0.03f)
                return 1f;
            return speed;
        }

        public static float SpeedToSlider(float speed)
        {
            speed = ClampSpeed(speed);
            if (Math.Abs(speed - 1f) < 0.001f)
                return NormalSlider;

            double t = NormalSlider + (1.0 - NormalSlider) * (Math.Log(speed) / Math.Log(MaxSpeed));
            return Clamp01((float)t);
        }

        public static float ClampSpeed(float speed)
        {
            float min = MinSpeed;
            if (speed < min)
                return min;
            if (speed > MaxSpeed)
                return MaxSpeed;
            return speed;
        }

        public static string Format(float speed)
        {
            return ClampSpeed(speed).ToString("0.00") + "x";
        }

        private static float SliderToSpeedUnsnapped(float slider)
        {
            double exponent = (slider - NormalSlider) / (1.0 - NormalSlider);
            return (float)Math.Pow(MaxSpeed, exponent);
        }

        private static float Clamp01(float value)
        {
            if (value < 0f)
                return 0f;
            if (value > 1f)
                return 1f;
            return value;
        }
    }

    // Adds a logarithmic Options slider by cloning a SoundOptionsPanel UISlider.
    internal sealed class CombatWalkOptionsMenu
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string SliderName = "CombatWalkSpeedSlider";
        private const string LabelName = "CombatWalkSpeedLabel";
        private const string ValueName = "CombatWalkSpeedValue";

        private static CombatWalkOptionsMenu current;

        private readonly ConfigEntry<float> walkSpeed;
        private readonly ManualLogSource logger;
        private Type panelType;
        private Type soundPanelType;
        private Type sliderType;
        private Type locLabelType;
        private Type uiLabelType;
        private Type uiWidgetType;
        private Type colliderType;
        private Type mainMenuType;
        private Type ingameMenuType;
        private Type fadePanelType;
        private bool typesResolved;
        private bool harmonyPatched;
        private bool loggedMissingTypes;
        private bool loggedMissingSlider;
        private int lastMainPanelId;
        private int lastIngamePanelId;
        private bool lastMainActive;
        private bool lastIngameActive;
        private float lastShownSpeed;

        public CombatWalkOptionsMenu(ConfigEntry<float> walkSpeed, ManualLogSource logger)
        {
            this.walkSpeed = walkSpeed;
            this.logger = logger;
            lastShownSpeed = -1f;
            current = this;
        }

        public void Start()
        {
            ResolveTypes();
            TryPatchHarmony();
            EnsureAllPanels();
            logger.LogInfo("Combat walk speed options menu: GameOptionsPanel=" + Found(panelType)
                + " SoundOptionsPanel=" + Found(soundPanelType)
                + " UISlider=" + Found(sliderType)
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

            RefreshLiveLabels(GetManagerPanel(mainMenuType));
            RefreshLiveLabels(GetManagerPanel(ingameMenuType));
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
            current.walkSpeed.Value = 2f;
            current.logger.LogInfo("Combat walk speed restored to default 2.00x");
            current.SyncPanel(__instance, true);
        }

        public void OnInjectedSliderChanged(float value)
        {
            RefreshLiveLabels(GetManagerPanel(mainMenuType));
            RefreshLiveLabels(GetManagerPanel(ingameMenuType));
            NotifyPanelChanged(GetManagerPanel(mainMenuType));
            NotifyPanelChanged(GetManagerPanel(ingameMenuType));
        }

        private void NotifyPanelChanged(object panel)
        {
            Component component = panel as Component;
            if (component == null || panelType == null || FindInjectedSlider(component) == null)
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
                Component slider = EnsureRow(component);
                if (slider != null)
                {
                    HookSliderChange(slider);
                    if (applySavedValue)
                    {
                        IncludeSliderColliders(component, slider);
                        SetSliderFromSpeed(slider, walkSpeed.Value);
                    }
                    UpdateValueLabel(component, ReadSliderSpeed(slider));
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning("Could not update combat walk speed options row: " + ex.Message);
            }
        }

        private void SavePanel(object panel)
        {
            Component component = panel as Component;
            Component slider = FindInjectedSlider(component);
            if (slider == null)
                return;

            float speed = ReadSliderSpeed(slider);
            if (Math.Abs(walkSpeed.Value - speed) < 0.001f)
                return;

            walkSpeed.Value = speed;
            logger.LogInfo("Combat walk speed set to " + CombatWalkSpeedCurve.Format(speed) + " from Options");
        }

        private Component EnsureRow(Component panel)
        {
            Component existing = FindInjectedSlider(panel);
            if (existing != null)
                return existing;

            Component sourceSpinner = ReadComponentField(panel, panelType, "hexfieldSpinner");
            Component sourceLabel = ReadComponentField(panel, panelType, "hexfieldLabel");
            Component previousSpinner = ReadComponentField(panel, panelType, "verboseBattlelogSpinner");
            if (sourceSpinner == null)
            {
                sourceSpinner = ReadComponentField(panel, panelType, "verboseBattlelogSpinner");
                sourceLabel = ReadComponentField(panel, panelType, "verboseBattleLogLabel");
                previousSpinner = ReadComponentField(panel, panelType, "tutorialSpinner");
            }
            if (sourceSpinner == null || sourceLabel == null)
            {
                logger.LogWarning("GameOptionsPanel is missing a row to place the combat walk speed slider.");
                return null;
            }

            Component soundPanel = FindSoundPanelFor(panel);
            Component sourceSlider = ReadComponentField(soundPanel, soundPanelType, "musicSlider");
            Component sourceValue = ReadComponentField(soundPanel, soundPanelType, "musicValueLabel");
            if (sourceSlider == null || sourceValue == null)
            {
                if (!loggedMissingSlider)
                {
                    logger.LogWarning("SoundOptionsPanel is missing a music slider to clone.");
                    loggedMissingSlider = true;
                }
                return null;
            }

            Vector3 offset = RowOffset(sourceSpinner.transform, previousSpinner != null ? previousSpinner.transform : null);
            GameObject clonedLabelObject = UnityEngine.Object.Instantiate(sourceLabel.gameObject) as GameObject;
            GameObject clonedSliderObject = UnityEngine.Object.Instantiate(sourceSlider.gameObject) as GameObject;
            GameObject clonedValueObject = UnityEngine.Object.Instantiate(sourceValue.gameObject) as GameObject;
            if (clonedLabelObject == null || clonedSliderObject == null || clonedValueObject == null)
                return null;

            Transform rowParent = sourceLabel.transform.parent != null ? sourceLabel.transform.parent : panel.transform;
            Vector3 spinnerLocal = rowParent.InverseTransformPoint(sourceSpinner.transform.position);
            Vector3 labelLocal = sourceLabel.transform.localPosition + offset;
            PlaceClone(clonedLabelObject, sourceLabel.transform, labelLocal);
            PlaceCloneOnParent(clonedValueObject, sourceValue.transform, rowParent, new Vector3(spinnerLocal.x, labelLocal.y, labelLocal.z));
            PlaceCloneOnParent(clonedSliderObject, sourceSlider.transform, rowParent, new Vector3(labelLocal.x, labelLocal.y - 24f, labelLocal.z));
            FitSliderToRow(clonedSliderObject, labelLocal.x, spinnerLocal.x + 36f);
            RebindWidgets(clonedLabelObject);
            RebindWidgets(clonedValueObject);
            RebindWidgets(clonedSliderObject);

            Component clonedSlider = clonedSliderObject.GetComponent(sliderType) as Component;
            if (clonedSlider == null)
                clonedSlider = clonedSliderObject.GetComponentInChildren(sliderType) as Component;
            Component clonedLabel = clonedLabelObject.GetComponent(locLabelType) as Component;
            if (clonedLabel == null)
                clonedLabel = clonedLabelObject.GetComponentInChildren(locLabelType) as Component;
            Component clonedValue = clonedValueObject.GetComponent(uiLabelType) as Component;
            if (clonedValue == null)
                clonedValue = clonedValueObject.GetComponentInChildren(uiLabelType) as Component;
            if (clonedSlider == null || clonedLabel == null || clonedValue == null)
            {
                logger.LogWarning("Cloned options row is missing UISlider, label, or value text.");
                return null;
            }

            clonedSlider.gameObject.name = SliderName;
            clonedLabel.gameObject.name = LabelName;
            clonedValue.gameObject.name = ValueName;
            PrepareSlider(clonedSlider);
            HookSliderChange(clonedSlider);
            IncludeSliderColliders(panel, clonedSlider);
            SetLabelText(clonedLabel, "Combat walk speed");
            RefreshPanelWidgets(panel);
            RepairHiddenWidgetAlphas(panel);
            ExpandPanelIfNeeded(panel, clonedSlider.transform);
            SetSliderFromSpeed(clonedSlider, walkSpeed.Value);
            UpdateValueLabel(panel, CombatWalkSpeedCurve.ClampSpeed(walkSpeed.Value));

            logger.LogInfo("Added combat walk speed Options slider on " + panel.gameObject.name
                + " offsetY=" + offset.y.ToString("0.0")
                + " speed=" + CombatWalkSpeedCurve.Format(walkSpeed.Value)
                + " labelLocal=" + clonedLabelObject.transform.localPosition
                + " sliderLocal=" + clonedSliderObject.transform.localPosition
                + " valueLocal=" + clonedValueObject.transform.localPosition);
            return clonedSlider;
        }

        private static void PlaceClone(GameObject clone, Transform source, Vector3 localPosition)
        {
            clone.transform.parent = source.parent;
            clone.transform.localScale = source.localScale;
            clone.transform.localRotation = source.localRotation;
            clone.transform.localPosition = localPosition;
        }

        private static void PlaceCloneOnParent(GameObject clone, Transform scaleSource, Transform parent, Vector3 localPosition)
        {
            clone.transform.parent = parent;
            clone.transform.localScale = scaleSource.localScale;
            clone.transform.localRotation = scaleSource.localRotation;
            clone.transform.localPosition = localPosition;
        }

        private void FitSliderToRow(GameObject sliderObject, float left, float right)
        {
            float targetWidth = right - left;
            if (targetWidth < 80f)
                targetWidth = 80f;

            Component slider = sliderObject.GetComponent(sliderType) as Component;
            if (slider != null)
            {
                MethodInfo init = sliderType.GetMethod("Init", InstanceFlags);
                if (init != null)
                    init.Invoke(slider, null);
            }

            float currentWidth = ReadSliderWidth(sliderObject);
            if (currentWidth > targetWidth && currentWidth > 1f)
            {
                Vector3 scale = sliderObject.transform.localScale;
                scale.x *= targetWidth / currentWidth;
                sliderObject.transform.localScale = scale;
            }

            Vector3 local = sliderObject.transform.localPosition;
            local.x = left;
            sliderObject.transform.localPosition = local;
        }

        private void IncludeSliderColliders(Component panel, Component slider)
        {
            if (panel == null || slider == null)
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
            Component[] colliders = slider.GetComponentsInChildren(colliderType, true) as Component[];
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

        private float ReadSliderWidth(GameObject sliderObject)
        {
            Component slider = sliderObject.GetComponent(sliderType) as Component;
            if (slider != null)
            {
                FieldInfo fullSize = sliderType.GetField("fullSize", InstanceFlags);
                if (fullSize != null)
                {
                    object value = fullSize.GetValue(slider);
                    if (value is Vector2)
                    {
                        float width = ((Vector2)value).x * Math.Abs(sliderObject.transform.localScale.x);
                        if (width > 1f)
                            return width;
                    }
                }
            }
            return 180f * Math.Abs(sliderObject.transform.localScale.x);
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

        private void PrepareSlider(Component slider)
        {
            FieldInfo eventReceiver = sliderType.GetField("eventReceiver", InstanceFlags);
            FieldInfo functionName = sliderType.GetField("functionName", InstanceFlags);
            FieldInfo steps = sliderType.GetField("numberOfSteps", InstanceFlags);
            FieldInfo changeField = sliderType.GetField("onValueChange", InstanceFlags);
            if (eventReceiver != null)
                eventReceiver.SetValue(slider, null);
            if (functionName != null)
                functionName.SetValue(slider, "");
            if (steps != null)
                steps.SetValue(slider, 0);
            if (changeField != null)
                changeField.SetValue(slider, null);

            MethodInfo init = sliderType.GetMethod("Init", InstanceFlags);
            if (init != null)
                init.Invoke(slider, null);
        }

        private void HookSliderChange(Component slider)
        {
            if (slider == null || sliderType == null)
                return;

            FieldInfo changeField = sliderType.GetField("onValueChange", InstanceFlags);
            MethodInfo changeMethod = typeof(CombatWalkOptionsMenu).GetMethod("OnInjectedSliderChanged", InstanceFlags);
            if (changeField == null || changeMethod == null)
                return;

            Delegate added = Delegate.CreateDelegate(changeField.FieldType, this, changeMethod);
            Delegate existing = changeField.GetValue(slider) as Delegate;
            if (existing != null)
            {
                Delegate[] list = existing.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    if (object.ReferenceEquals(list[i].Target, this) && list[i].Method.Name == "OnInjectedSliderChanged")
                        return;
                }
            }
            changeField.SetValue(slider, Delegate.Combine(existing, added));
        }

        private void SetSliderFromSpeed(Component slider, float speed)
        {
            PropertyInfo sliderValue = sliderType.GetProperty("sliderValue", InstanceFlags);
            if (sliderValue == null || !sliderValue.CanWrite)
                return;
            sliderValue.SetValue(slider, CombatWalkSpeedCurve.SpeedToSlider(speed), null);
        }

        private float ReadSliderSpeed(Component slider)
        {
            PropertyInfo sliderValue = sliderType.GetProperty("sliderValue", InstanceFlags);
            if (sliderValue == null || !sliderValue.CanRead)
                return CombatWalkSpeedCurve.ClampSpeed(walkSpeed.Value);
            object value = sliderValue.GetValue(slider, null);
            if (!(value is float))
                return CombatWalkSpeedCurve.ClampSpeed(walkSpeed.Value);
            return CombatWalkSpeedCurve.SliderToSpeed((float)value);
        }

        private void RefreshLiveLabels(object panel)
        {
            Component component = panel as Component;
            Component slider = FindInjectedSlider(component);
            if (slider == null)
                return;

            float speed = ReadSliderSpeed(slider);
            if (Math.Abs(speed - lastShownSpeed) < 0.001f && IsPanelActive(panel))
            {
                UpdateValueLabel(component, speed);
                return;
            }

            lastShownSpeed = speed;
            UpdateValueLabel(component, speed);
        }

        private void UpdateValueLabel(Component panel, float speed)
        {
            Component valueLabel = FindNamedChild(panel, ValueName, uiLabelType);
            if (valueLabel == null)
                return;

            PropertyInfo text = uiLabelType.GetProperty("text", InstanceFlags);
            if (text != null && text.CanWrite)
                text.SetValue(valueLabel, CombatWalkSpeedCurve.Format(speed), null);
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

        private Component FindInjectedSlider(Component panel)
        {
            return FindNamedChild(panel, SliderName, sliderType);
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

        private Component FindSoundPanelFor(Component gamePanel)
        {
            Component mainGame = GetManagerPanel(mainMenuType) as Component;
            Component ingameGame = GetManagerPanel(ingameMenuType) as Component;
            if (gamePanel != null && mainGame != null && gamePanel.GetInstanceID() == mainGame.GetInstanceID())
                return GetManagerField(mainMenuType, "soundOptionsPanel") as Component;
            if (gamePanel != null && ingameGame != null && gamePanel.GetInstanceID() == ingameGame.GetInstanceID())
                return GetManagerField(ingameMenuType, "soundOptionsPanel") as Component;

            Component sound = GetManagerField(mainMenuType, "soundOptionsPanel") as Component;
            if (sound != null)
                return sound;
            return GetManagerField(ingameMenuType, "soundOptionsPanel") as Component;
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
                    logger.LogWarning("Harmony is unavailable. Options changes will apply as soon as the slider moves.");
                    return;
                }

                object harmony = Activator.CreateInstance(harmonyType, new object[] { "qol.mablackguards.combatwalkspeed.options" });
                MethodInfo patch = harmonyType.GetMethod("Patch", new Type[] {
                    typeof(MethodBase), harmonyMethodType, harmonyMethodType, harmonyMethodType, harmonyMethodType
                });
                if (patch == null)
                {
                    logger.LogWarning("Harmony.Patch was not found. Options changes will apply as soon as the slider moves.");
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
                logger.LogWarning("Could not patch GameOptionsPanel: " + ex.Message + ". Options changes will apply as soon as the slider moves.");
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
            if (typesResolved && panelType != null && sliderType != null)
                return;

            panelType = FindType("GameOptionsPanel");
            soundPanelType = FindType("SoundOptionsPanel");
            sliderType = FindType("UISlider");
            locLabelType = FindType("UILocalicedLabel");
            uiLabelType = FindType("UILabel");
            uiWidgetType = FindType("UIWidget");
            colliderType = FindType("Collider");
            if (colliderType == null)
                colliderType = typeof(Collider);
            mainMenuType = FindType("MainMenuManager");
            ingameMenuType = FindType("IngameMenuManager");
            fadePanelType = FindType("FadeMenuPanel");
            typesResolved = panelType != null && soundPanelType != null && sliderType != null
                && locLabelType != null && uiLabelType != null && uiWidgetType != null && colliderType != null;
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
