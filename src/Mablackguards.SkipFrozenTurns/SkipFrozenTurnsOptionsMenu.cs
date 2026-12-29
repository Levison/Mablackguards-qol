using System;
using System.Collections;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace Mablackguards.SkipFrozenTurns
{
    // Adds Options > Game > Offer to skip frozen turns by cloning a Game Options label row.
    internal sealed class SkipFrozenTurnsOptionsMenu
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string LabelName = "SkipFrozenTurnsLabel";
        private const string ValueName = "SkipFrozenTurnsValue";

        private static SkipFrozenTurnsOptionsMenu current;

        private readonly ConfigEntry<bool> offerSkip;
        private readonly ManualLogSource logger;
        private Type panelType;
        private Type spinnerType;
        private Type locLabelType;
        private Type uiLabelType;
        private Type uiButtonType;
        private Type uiWidgetType;
        private Type colliderType;
        private Type mainMenuType;
        private Type ingameMenuType;
        private Type fadePanelType;
        private bool typesResolved;
        private bool harmonyPatched;
        private bool loggedMissingRow;
        private bool loggedClickBox;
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

        private void NotifyPanelChanged(object panel)
        {
            Component component = panel as Component;
            if (component == null || panelType == null || FindInjectedValue(component) == null)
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
                Component value = EnsureRow(component);
                if (value == null)
                    return;
                PrepareClickTarget(component, value);
                if (applySavedValue)
                    SetValueOn(value, offerSkip.Value);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Could not update skip frozen turns options row: " + ex.Message);
            }
        }

        private void SavePanel(object panel)
        {
            Component component = panel as Component;
            Component value = FindInjectedValue(component);
            if (value == null)
                return;

            bool enabled = ReadValueOn(value);
            if (offerSkip.Value == enabled)
                return;

            offerSkip.Value = enabled;
            logger.LogInfo("Offer to skip frozen turns set to " + (enabled ? "On" : "Off") + " from Options");
        }

        private Component EnsureRow(Component panel)
        {
            Component existing = FindInjectedValue(panel);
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
            FieldInfo stateLabelField = spinnerType.GetField("stateLabel", InstanceFlags);
            Component sourceValue = stateLabelField != null ? stateLabelField.GetValue(sourceSpinner) as Component : null;
            if (sourceValue == null)
            {
                logger.LogWarning("Hexfield spinner is missing a state label to clone.");
                return null;
            }

            GameObject clonedLabelObject = UnityEngine.Object.Instantiate(sourceLabel.gameObject) as GameObject;
            GameObject clonedValueObject = UnityEngine.Object.Instantiate(sourceValue.gameObject) as GameObject;
            if (clonedLabelObject == null || clonedValueObject == null)
                return null;

            Vector3 labelLocal = sourceLabel.transform.localPosition + offset;
            Vector3 valueLocal = sourceValue.transform.localPosition + offset;
            if (walkSlider != null)
            {
                labelLocal.y = walkSlider.localPosition.y - 28f;
                valueLocal.y = walkSlider.localPosition.y - 28f;
            }
            valueLocal.x = sourceValue.transform.localPosition.x;

            PlaceClone(clonedLabelObject, sourceLabel.transform, labelLocal);
            PlaceClone(clonedValueObject, sourceValue.transform, valueLocal);
            RebindWidgets(clonedLabelObject);
            RebindWidgets(clonedValueObject);

            Component clonedLabel = clonedLabelObject.GetComponent(locLabelType) as Component;
            if (clonedLabel == null)
                clonedLabel = clonedLabelObject.GetComponentInChildren(locLabelType) as Component;
            Component clonedValue = clonedValueObject.GetComponent(uiLabelType) as Component;
            if (clonedValue == null)
                clonedValue = clonedValueObject.GetComponentInChildren(uiLabelType) as Component;
            if (clonedLabel == null || clonedValue == null)
            {
                logger.LogWarning("Cloned skip frozen turns row is missing a label.");
                return null;
            }

            clonedLabel.gameObject.name = LabelName;
            clonedValue.gameObject.name = ValueName;
            SetLabelText(clonedLabel, "Offer to skip frozen turns");
            CopyLabelColor(sourceValue, clonedValue);
            SetValueOn(clonedValue, offerSkip.Value);
            HookValueClick(clonedValue);
            IncludeCloneWidgets(panel, clonedLabelObject);
            IncludeCloneWidgets(panel, clonedValueObject);
            PrepareClickTarget(panel, clonedValue);
            ExpandPanelIfNeeded(panel, clonedLabel.transform);

            logger.LogInfo("Added Offer to skip frozen turns Options row on " + panel.gameObject.name
                + " enabled=" + offerSkip.Value
                + " labelLocal=" + clonedLabelObject.transform.localPosition
                + " valueLocal=" + clonedValueObject.transform.localPosition);
            return clonedValue;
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

        private void IncludeCloneWidgets(Component panel, GameObject root)
        {
            if (panel == null || root == null || uiWidgetType == null)
                return;

            MethodInfo include = FindMethod(panel.GetType(), "IncludeWidget");
            if (include == null)
                return;

            Component[] widgets = root.GetComponentsInChildren(uiWidgetType, true) as Component[];
            if (widgets == null)
                return;
            for (int i = 0; i < widgets.Length; i++)
            {
                if (widgets[i] != null)
                    include.Invoke(panel, new object[] { widgets[i] });
            }
        }

        private void ExpandPanelIfNeeded(Component panel, Transform clonedLabel)
        {
            FieldInfo backgroundField = FindField(panel.GetType(), "panelBackground");
            if (backgroundField == null)
                return;
            Transform background = backgroundField.GetValue(panel) as Transform;
            if (background == null)
                return;

            Vector3 scale = background.localScale;
            float overflow = background.position.y - clonedLabel.position.y;
            if (overflow >= 36f)
                return;

            // MenuPanel.ResizePanel writes width and height into localScale.
            // Keep the current width and only grow the background downward.
            scale.y += 56f - overflow;
            background.localScale = scale;
            logger.LogInfo("Grew Game Options background for skip frozen turns row scaleY="
                + scale.y.ToString("0.0") + " overflow=" + overflow.ToString("0.0"));
        }

        private static FieldInfo FindField(Type type, string name)
        {
            while (type != null)
            {
                FieldInfo field = type.GetField(name, InstanceFlags);
                if (field != null)
                    return field;
                type = type.BaseType;
            }
            return null;
        }

        private static PropertyInfo FindProperty(Type type, string name)
        {
            while (type != null)
            {
                PropertyInfo property = type.GetProperty(name, InstanceFlags);
                if (property != null)
                    return property;
                type = type.BaseType;
            }
            return null;
        }

        private static MethodInfo FindMethod(Type type, string name)
        {
            while (type != null)
            {
                MethodInfo method = type.GetMethod(name, InstanceFlags);
                if (method != null)
                    return method;
                type = type.BaseType;
            }
            return null;
        }

        private Component FindInjectedValue(Component panel)
        {
            return FindNamedChild(panel, ValueName, uiLabelType);
        }

        public void OnInjectedValueClick(GameObject button)
        {
            if (!IsPanelActive(GetManagerPanel(mainMenuType)) && !IsPanelActive(GetManagerPanel(ingameMenuType)))
                return;

            bool enabled = !offerSkip.Value;
            offerSkip.Value = enabled;
            SetValueOn(FindInjectedValue(GetManagerPanel(mainMenuType) as Component), enabled);
            SetValueOn(FindInjectedValue(GetManagerPanel(ingameMenuType) as Component), enabled);
            NotifyPanelChanged(GetManagerPanel(mainMenuType));
            NotifyPanelChanged(GetManagerPanel(ingameMenuType));
            logger.LogInfo("Offer to skip frozen turns set to " + (enabled ? "On" : "Off") + " from Options");
        }

        private void HookValueClick(Component valueLabel)
        {
            if (valueLabel == null)
                return;

            EnsureClickCollider(valueLabel);

            Type listenerType = FindType("UIEventListener");
            if (listenerType == null)
                return;
            MethodInfo get = listenerType.GetMethod("Get", StaticFlags, null, new Type[] { typeof(GameObject) }, null);
            if (get == null)
                return;
            object listener = get.Invoke(null, new object[] { valueLabel.gameObject });
            if (listener == null)
                return;

            FieldInfo clickField = listenerType.GetField("onClick", InstanceFlags);
            MethodInfo clickMethod = typeof(SkipFrozenTurnsOptionsMenu).GetMethod("OnInjectedValueClick", InstanceFlags);
            if (clickField == null || clickMethod == null)
                return;
            Delegate added = Delegate.CreateDelegate(clickField.FieldType, this, clickMethod);
            Delegate existing = clickField.GetValue(listener) as Delegate;
            if (existing != null)
            {
                Delegate[] list = existing.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    if (object.ReferenceEquals(list[i].Target, this) && list[i].Method.Name == "OnInjectedValueClick")
                        return;
                }
            }
            clickField.SetValue(listener, Delegate.Combine(existing, added));
            logger.LogInfo("Hooked click on " + valueLabel.gameObject.name
                + " collider=" + (valueLabel.collider != null ? "yes" : "no"));
        }

        private void PrepareClickTarget(Component panel, Component target)
        {
            if (target == null)
                return;

            EnsureClickCollider(target);
            HookValueClick(target);
            IncludeClickCollider(panel, target);
        }

        private void EnsureClickCollider(Component target)
        {
            if (target == null)
                return;

            if (target.collider == null)
            {
                MethodInfo add = target.gameObject.GetType().GetMethod("AddComponent", new Type[] { typeof(Type) });
                Type box = FindType("BoxCollider");
                if (add != null && box != null)
                    add.Invoke(target.gameObject, new object[] { box });
            }

            Collider collider = target.collider;
            if (collider == null)
                return;

            Vector3 labelSize = ReadLabelSize(target);
            float width = labelSize.x;
            float height = labelSize.y;
            if (width < 0.4f)
                width = 2.4f;
            if (height < 0.2f)
                height = 0.9f;
            width += 0.3f;
            height += 0.15f;

            Vector3 center = ClickBoxCenter(target, width, height);

            PropertyInfo sizeProperty = collider.GetType().GetProperty("size", InstanceFlags);
            PropertyInfo centerProperty = collider.GetType().GetProperty("center", InstanceFlags);
            PropertyInfo triggerProperty = collider.GetType().GetProperty("isTrigger", InstanceFlags);
            if (sizeProperty != null && sizeProperty.CanWrite)
                sizeProperty.SetValue(collider, new Vector3(width, height, 1f), null);
            if (centerProperty != null && centerProperty.CanWrite)
                centerProperty.SetValue(collider, center, null);
            if (triggerProperty != null && triggerProperty.CanWrite)
                triggerProperty.SetValue(collider, false, null);
            collider.enabled = true;
            if (!loggedClickBox && IsFiniteBounds(collider))
            {
                loggedClickBox = true;
                object boxSize = sizeProperty != null ? sizeProperty.GetValue(collider, null) : null;
                logger.LogInfo("Skip frozen turns click box size=" + width.ToString("0.00") + "x" + height.ToString("0.00")
                    + " enabled=" + collider.enabled
                    + " layer=" + ReadLayer(target.gameObject)
                    + " localScale=" + target.transform.localScale
                    + " lossyScale=" + target.transform.lossyScale
                    + " labelSize=" + labelSize
                    + " colliderSize=" + boxSize
                    + " bounds=" + collider.bounds.min + ".." + collider.bounds.max
                    + " screen=" + ScreenBounds(collider));
            }
        }

        private Vector3 ReadLabelSize(Component target)
        {
            if (target == null)
                return new Vector3(2.4f, 0.9f, 0f);

            FieldInfo sizeField = target.GetType().GetField("mSize", InstanceFlags);
            if (sizeField != null)
            {
                object value = sizeField.GetValue(target);
                if (value is Vector3)
                {
                    Vector3 size = (Vector3)value;
                    if (size.x < 0f) size.x = -size.x;
                    if (size.y < 0f) size.y = -size.y;
                    if (size.x >= 0.2f && size.y >= 0.1f)
                        return size;
                }
            }

            if (uiWidgetType != null)
            {
                PropertyInfo relative = uiWidgetType.GetProperty("relativeSize", InstanceFlags);
                if (relative != null && relative.CanRead)
                {
                    object value = relative.GetValue(target, null);
                    if (value is Vector2)
                    {
                        Vector2 relativeSize = (Vector2)value;
                        Vector3 scale = target.transform.localScale;
                        float width = relativeSize.x * (scale.x < 0f ? -scale.x : scale.x);
                        float height = relativeSize.y * (scale.y < 0f ? -scale.y : scale.y);
                        if (width >= 0.2f && height >= 0.1f)
                            return new Vector3(width, height, 0f);
                    }
                }
            }

            return new Vector3(2.4f, 0.9f, 0f);
        }

        private Vector3 ClickBoxCenter(Component target, float width, float height)
        {
            float x = width * 0.5f;
            float y = 0f;
            if (uiWidgetType == null || target == null)
                return new Vector3(x, y, 0f);

            PropertyInfo pivotProperty = uiWidgetType.GetProperty("pivot", InstanceFlags);
            if (pivotProperty == null || !pivotProperty.CanRead)
                return new Vector3(x, y, 0f);

            object pivot = pivotProperty.GetValue(target, null);
            string name = pivot != null ? pivot.ToString() : "";
            if (name.IndexOf("Right") >= 0)
                x = -width * 0.5f;
            else if (name.IndexOf("Left") < 0)
                x = 0f;
            if (name.IndexOf("Top") >= 0)
                y = -height * 0.5f;
            else if (name.IndexOf("Bottom") >= 0)
                y = height * 0.5f;
            return new Vector3(x, y, 0f);
        }

        private static string ScreenBounds(Collider collider)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                UnityEngine.Object[] cameras = UnityEngine.Object.FindObjectsOfType(typeof(Camera));
                if (cameras != null && cameras.Length > 0)
                    camera = cameras[0] as Camera;
            }
            if (camera == null || collider == null)
                return "none";

            Vector3 min = camera.WorldToScreenPoint(collider.bounds.min);
            Vector3 max = camera.WorldToScreenPoint(collider.bounds.max);
            return min.x.ToString("0") + "," + min.y.ToString("0") + ".." + max.x.ToString("0") + "," + max.y.ToString("0");
        }

        private static bool IsFiniteBounds(Collider collider)
        {
            Vector3 min = collider.bounds.min;
            Vector3 max = collider.bounds.max;
            float dx = max.x - min.x;
            float dy = max.y - min.y;
            if (dx < 0f) dx = -dx;
            if (dy < 0f) dy = -dy;
            return dx > 0.01f && dy > 0.01f;
        }

        private static int ReadLayer(GameObject go)
        {
            if (go == null)
                return -1;
            PropertyInfo layer = go.GetType().GetProperty("layer", InstanceFlags);
            if (layer == null || !layer.CanRead)
                return -1;
            object value = layer.GetValue(go, null);
            return value is int ? (int)value : -1;
        }

        private void IncludeClickCollider(Component panel, Component target)
        {
            if (panel == null || target == null || fadePanelType == null)
                return;

            Collider collider = target.collider;
            if (collider == null)
                return;

            MethodInfo include = fadePanelType.GetMethod("IncludeCollider", InstanceFlags);
            if (include != null)
                include.Invoke(panel, new object[] { collider });
            collider.enabled = IsPanelActive(panel);
        }

        private void CopyLabelColor(Component source, Component dest)
        {
            if (source == null || dest == null)
                return;
            PropertyInfo color = FindProperty(source.GetType(), "color");
            if (color == null || !color.CanRead || !color.CanWrite)
                return;
            color.SetValue(dest, color.GetValue(source, null), null);
        }

        private void SetValueOn(Component valueLabel, bool enabled)
        {
            if (valueLabel == null)
                return;
            PropertyInfo text = uiLabelType.GetProperty("text", InstanceFlags);
            if (text != null && text.CanWrite)
                text.SetValue(valueLabel, enabled ? "On" : "Off", null);
        }

        private bool ReadValueOn(Component valueLabel)
        {
            PropertyInfo text = uiLabelType.GetProperty("text", InstanceFlags);
            if (text == null || !text.CanRead)
                return offerSkip.Value;
            object value = text.GetValue(valueLabel, null);
            if (!(value is string))
                return offerSkip.Value;
            string current = ((string)value).ToLowerInvariant();
            return current == "on";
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
            uiLabelType = FindType("UILabel");
            uiButtonType = FindType("UIButton");
            uiWidgetType = FindType("UIWidget");
            colliderType = FindType("Collider");
            if (colliderType == null)
                colliderType = typeof(Collider);
            mainMenuType = FindType("MainMenuManager");
            ingameMenuType = FindType("IngameMenuManager");
            fadePanelType = FindType("FadeMenuPanel");
            typesResolved = panelType != null && spinnerType != null && locLabelType != null
                && uiLabelType != null && uiButtonType != null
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
