using System;
using System.Collections;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Mablackguards.BattleCamera
{
    [BepInPlugin("qol.mablackguards.battlecamera", "Blackguards 2 Battle Camera", "0.1.0")]
    public class BattleCameraPlugin : BaseUnityPlugin
    {
        internal static BattleCameraPlugin Instance;

        internal ConfigEntry<bool> cameraEnabled;
        internal ConfigEntry<bool> edgePan;
        internal ConfigEntry<bool> invertRotate;
        internal ConfigEntry<float> keyRotateSpeed;
        internal ConfigEntry<float> mouseRotateSpeed;
        internal ConfigEntry<float> closeZoomFactor;
        internal ConfigEntry<float> farZoomFactor;
        internal ConfigEntry<string> rotateLeftKey;
        internal ConfigEntry<string> rotateRightKey;
        internal ConfigEntry<string> centerKey;
        internal ConfigEntry<string> resetKey;
        internal ConfigEntry<string> tacticalKey;
        internal ConfigEntry<string> zoomInKey;
        internal ConfigEntry<string> zoomOutKey;

        private Harmony harmony;
        private bool patchesReady;
        private float lastRealtime = -1f;
        private bool dragging;
        private bool cursorHidden;
        private bool savedCursorVisible = true;
        private bool savedCursorLock;

        private void Awake()
        {
            Instance = this;
            cameraEnabled = Config.Bind("General", "Enabled", true, "Turn the battle camera controls on or off.");
            edgePan = Config.Bind("General", "EdgePan", true, "Pan when the cursor touches the screen edge. Stock battles leave this on.");
            invertRotate = Config.Bind("General", "InvertRotate", false, "Reverse middle-mouse and key rotation.");
            keyRotateSpeed = Config.Bind("General", "KeyRotateSpeed", 90f, "Degrees per second while a rotate key is held.");
            mouseRotateSpeed = Config.Bind("General", "MouseRotateSpeed", 3.5f, "Degrees of yaw per mouse-axis unit while the middle mouse button is held.");
            closeZoomFactor = Config.Bind("General", "CloseZoomFactor", 0.72f, "Closest zoom as a fraction of the stock close distance.");
            farZoomFactor = Config.Bind("General", "FarZoomFactor", 1.4f, "Farthest zoom as a fraction of the stock far distance.");
            rotateLeftKey = Config.Bind("Keys", "RotateLeft", "Delete", "Hold to rotate the camera left.");
            rotateRightKey = Config.Bind("Keys", "RotateRight", "End", "Hold to rotate the camera right.");
            centerKey = Config.Bind("Keys", "Center", "Home", "Center the camera on the active unit.");
            resetKey = Config.Bind("Keys", "Reset", "Backspace", "Return the camera to the authored facing.");
            tacticalKey = Config.Bind("Keys", "Tactical", "O", "Toggle the overhead battle view.");
            zoomInKey = Config.Bind("Keys", "ZoomIn", "PageUp", "Zoom in.");
            zoomOutKey = Config.Bind("Keys", "ZoomOut", "PageDown", "Zoom out.");

            try
            {
                harmony = new Harmony("qol.mablackguards.battlecamera");
                patchesReady = BattleCameraRig.InstallPatches(harmony, Logger);
            }
            catch (Exception ex)
            {
                patchesReady = false;
                Logger.LogError("Battle camera patches failed: " + ex.Message);
            }

            Logger.LogInfo("Battle camera plugin loaded. Enabled=" + cameraEnabled.Value + " patches=" + patchesReady);
        }

        private void OnDestroy()
        {
            RestoreCursor();
            BattleCameraRig.RestoreStock();
            if (harmony != null)
                harmony.UnpatchSelf();
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            float dt = lastRealtime < 0f ? 0f : now - lastRealtime;
            lastRealtime = now;
            if (dt < 0f)
                dt = 0f;
            if (dt > 0.1f)
                dt = 0.1f;

            if (!patchesReady || cameraEnabled == null || !cameraEnabled.Value)
            {
                RestoreCursor();
                BattleCameraRig.RestoreStockOnce();
                return;
            }

            if (!BattleCameraRig.Attach())
            {
                RestoreCursor();
                return;
            }

            if (!BattleCameraRig.InLiveBattle() || BattleCameraRig.BattlePaused())
            {
                RestoreCursor();
                return;
            }

            ReadRotation(dt);
            ReadCommands();
        }

        private void ReadRotation(float dt)
        {
            float direction = invertRotate.Value ? -1f : 1f;
            float yawDelta = 0f;

            if (Input.GetKey(ParseKey(rotateLeftKey.Value, KeyCode.Delete)))
                yawDelta -= keyRotateSpeed.Value * dt;
            if (Input.GetKey(ParseKey(rotateRightKey.Value, KeyCode.End)))
                yawDelta += keyRotateSpeed.Value * dt;

            bool middle = Input.GetMouseButton(2);
            if (middle && !dragging && !BattleCameraRig.PointerOverUi())
                dragging = true;
            if (!middle)
                dragging = false;

            if (dragging)
            {
                HideCursor();
                yawDelta += Input.GetAxis("Mouse X") * mouseRotateSpeed.Value;
            }
            else
            {
                RestoreCursor();
            }

            if (yawDelta != 0f)
                BattleCameraRig.AddYaw(yawDelta * direction);
        }

        private void ReadCommands()
        {
            if (Input.GetKeyDown(ParseKey(centerKey.Value, KeyCode.Home)))
                BattleCameraRig.CenterOnActiveUnit();
            if (Input.GetKeyDown(ParseKey(resetKey.Value, KeyCode.Backspace)))
                BattleCameraRig.ResetYaw();
            if (Input.GetKeyDown(ParseKey(tacticalKey.Value, KeyCode.O)))
                BattleCameraRig.ToggleTactical();
            if (Input.GetKeyDown(ParseKey(zoomInKey.Value, KeyCode.PageUp)))
                BattleCameraRig.NudgeZoom(-1f);
            if (Input.GetKeyDown(ParseKey(zoomOutKey.Value, KeyCode.PageDown)))
                BattleCameraRig.NudgeZoom(1f);
        }

        private void HideCursor()
        {
            if (cursorHidden)
                return;
            savedCursorVisible = Screen.showCursor;
            savedCursorLock = Screen.lockCursor;
            Screen.showCursor = false;
            Screen.lockCursor = true;
            cursorHidden = true;
        }

        private void RestoreCursor()
        {
            dragging = false;
            if (!cursorHidden)
                return;
            Screen.lockCursor = savedCursorLock;
            Screen.showCursor = savedCursorVisible;
            cursorHidden = false;
        }

        internal static KeyCode ParseKey(string name, KeyCode fallback)
        {
            if (string.IsNullOrEmpty(name))
                return fallback;
            try
            {
                return (KeyCode)Enum.Parse(typeof(KeyCode), name, true);
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        internal static bool EdgePanEnabled
        {
            get { return Instance != null && Instance.edgePan != null && Instance.edgePan.Value; }
        }

        internal static bool ControlsActive
        {
            get
            {
                return Instance != null
                    && Instance.patchesReady
                    && Instance.cameraEnabled != null
                    && Instance.cameraEnabled.Value
                    && BattleCameraRig.HasCamera;
            }
        }
    }

    internal static class BattleCameraRig
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static Type cameraType;
        private static Type battleManagerType;
        private static Type battleControllerType;
        private static Type playerControllerType;
        private static Type menuType;
        private static Type uiCameraType;
        private static Type utilsType;
        private static bool typesResolved;
        private static bool stockRestored;

        private static object camera;
        private static int cameraId;
        private static float yaw;
        private static float stockClose;
        private static float stockFar;
        private static float stockZoom;
        private static bool zoomWidened;
        private static bool tactical;
        private static float zoomBeforeTactical;

        private static FieldInfo angleField;
        private static FieldInfo zoomField;
        private static FieldInfo wantedZoomField;
        private static FieldInfo zoomStepField;
        private static FieldInfo offsetField;
        private static FieldInfo battleField;
        private static FieldInfo theaterField;
        private static FieldInfo topDownField;
        private static FieldInfo cameraLockField;
        private static FieldInfo scrollBorderField;
        private static FieldInfo scrollSpeedField;
        private static FieldInfo transformField;
        private static FieldInfo doingTurnField;
        private static FieldInfo boundaryDistanceField;

        private static MethodInfo updateIdleMethod;
        private static MethodInfo updateRotationMethod;
        private static MethodInfo updatePositionMethod;
        private static MethodInfo lateUpdateMethod;
        private static MethodInfo startMethod;
        private static MethodInfo getKeyAxisMethod;
        private static MethodInfo heightFactorMethod;
        private static MethodInfo moveOffsetMethod;
        private static MethodInfo setWantedZoomMethod;
        private static MethodInfo setZoomMethod;
        private static MethodInfo moveToObjectMethod;
        private static MethodInfo isPausedMethod;
        private static MethodInfo getControllersMethod;
        private static MethodInfo getNextObjectMethod;
        private static MethodInfo controllerObjectMethod;
        private static MethodInfo menuInstanceMethod;
        private static MethodInfo menuInBattleMethod;
        private static MethodInfo hoveredObjectMethod;
        private static MethodInfo borderRectsMethod;

        public static bool HasCamera
        {
            get { return camera != null; }
        }

        public static bool InstallPatches(Harmony harmony, BepInEx.Logging.ManualLogSource logger)
        {
            ResolveTypes();
            if (cameraType == null)
            {
                logger.LogError("BattleCameraController was not found.");
                return false;
            }

            CacheCameraMembers();
            if (updateRotationMethod == null || updateIdleMethod == null || lateUpdateMethod == null || startMethod == null)
            {
                logger.LogError("Battle camera methods were not found.");
                return false;
            }

            harmony.Patch(updateRotationMethod, new HarmonyMethod(typeof(BattleCameraPatches).GetMethod("UpdateRotationPrefix", StaticFlags)), null, null, null, null);
            harmony.Patch(updateIdleMethod, new HarmonyMethod(typeof(BattleCameraPatches).GetMethod("UpdateIdlePrefix", StaticFlags)), null, null, null, null);
            harmony.Patch(lateUpdateMethod, null, new HarmonyMethod(typeof(BattleCameraPatches).GetMethod("LateUpdatePostfix", StaticFlags)), null, null, null);
            harmony.Patch(startMethod, null, new HarmonyMethod(typeof(BattleCameraPatches).GetMethod("StartPostfix", StaticFlags)), null, null, null);
            logger.LogInfo("Battle camera patches installed.");
            return true;
        }

        public static bool Attach()
        {
            ResolveTypes();
            if (cameraType == null)
                return false;

            UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(cameraType);
            if (found == null || found.Length == 0)
            {
                ClearCamera();
                return false;
            }

            object next = found[0];
            int id = ((UnityEngine.Object)next).GetInstanceID();
            if (camera == null || id != cameraId)
            {
                RestoreStock();
                camera = next;
                cameraId = id;
                yaw = 0f;
                tactical = false;
                zoomWidened = false;
                CacheCameraMembers();
                CaptureStockZoom();
                WidenZoom();
            }
            else if (!zoomWidened)
            {
                CaptureStockZoom();
                WidenZoom();
            }

            return camera != null;
        }

        public static bool InLiveBattle()
        {
            if (menuType == null || menuInstanceMethod == null || menuInBattleMethod == null)
                return false;
            object menu = menuInstanceMethod.Invoke(null, null);
            if (menu == null)
                return false;
            object result = menuInBattleMethod.Invoke(menu, null);
            return result is bool && (bool)result;
        }

        public static bool BattlePaused()
        {
            object battle = GetBattle();
            if (battle == null || isPausedMethod == null)
                return false;
            object result = isPausedMethod.Invoke(battle, null);
            return result is bool && (bool)result;
        }

        public static bool PointerOverUi()
        {
            if (hoveredObjectMethod == null)
                return false;
            object hovered = hoveredObjectMethod.Invoke(null, null);
            return hovered != null && !hovered.Equals(null);
        }

        public static void AddYaw(float delta)
        {
            yaw += delta;
            while (yaw > 180f)
                yaw -= 360f;
            while (yaw < -180f)
                yaw += 360f;
        }

        public static void ResetYaw()
        {
            yaw = 0f;
            tactical = false;
            ApplyPose();
        }

        public static void CenterOnActiveUnit()
        {
            object unit = FindActiveUnit();
            if (unit == null || camera == null || moveToObjectMethod == null)
                return;
            moveToObjectMethod.Invoke(camera, new object[] { unit, true });
        }

        public static void ToggleTactical()
        {
            if (camera == null || setWantedZoomMethod == null || zoomField == null)
                return;

            if (!tactical)
            {
                zoomBeforeTactical = (float)zoomField.GetValue(camera);
                tactical = true;
                setWantedZoomMethod.Invoke(camera, new object[] { CurrentFar() });
            }
            else
            {
                tactical = false;
                setWantedZoomMethod.Invoke(camera, new object[] { zoomBeforeTactical });
            }
        }

        public static void NudgeZoom(float direction)
        {
            if (camera == null || setWantedZoomMethod == null || wantedZoomField == null || zoomStepField == null)
                return;
            float step = (float)zoomStepField.GetValue(camera);
            float wanted = (float)wantedZoomField.GetValue(camera) + direction * step;
            float close = CurrentClose();
            float far = CurrentFar();
            if (wanted < close)
                wanted = close;
            if (wanted > far)
                wanted = far;
            tactical = false;
            setWantedZoomMethod.Invoke(camera, new object[] { wanted });
        }

        public static bool HandleUpdateRotation(object instance, float pitch)
        {
            if (!BattleCameraPlugin.ControlsActive || instance != camera)
                return true;
            ApplyRotation(pitch);
            return false;
        }

        public static bool HandleUpdateIdle(object instance)
        {
            if (!BattleCameraPlugin.ControlsActive || instance != camera)
                return true;
            RunIdlePan();
            return false;
        }

        public static void HandleLateUpdate(object instance)
        {
            if (!BattleCameraPlugin.ControlsActive || instance != camera)
                return;
            if (!InLiveBattle())
                return;
            ApplyPose();
        }

        public static void HandleStart(object instance)
        {
            if (instance == null)
                return;
            camera = instance;
            cameraId = ((UnityEngine.Object)instance).GetInstanceID();
            yaw = 0f;
            tactical = false;
            zoomWidened = false;
            CacheCameraMembers();
            CaptureStockZoom();
            if (BattleCameraPlugin.ControlsActive)
                WidenZoom();
            ApplyPose();
        }

        public static void RestoreStockOnce()
        {
            if (stockRestored)
                return;
            RestoreStock();
            stockRestored = true;
        }

        public static void RestoreStock()
        {
            stockRestored = false;
            if (camera == null)
                return;
            try
            {
                if (zoomWidened)
                {
                    SetBoundaryDistance(theaterField, stockClose);
                    SetBoundaryDistance(topDownField, stockFar);
                    if (setZoomMethod != null && zoomField != null)
                    {
                        float zoom = (float)zoomField.GetValue(camera);
                        if (zoom < stockClose)
                            zoom = stockClose;
                        if (zoom > stockFar)
                            zoom = stockFar;
                        setZoomMethod.Invoke(camera, new object[] { zoom });
                    }
                }
                yaw = 0f;
                tactical = false;
                zoomWidened = false;
                if (angleField != null)
                    ApplyRotation((float)angleField.GetValue(camera));
                if (updatePositionMethod != null)
                    updatePositionMethod.Invoke(camera, null);
            }
            catch (Exception)
            {
            }
        }

        private static void ClearCamera()
        {
            camera = null;
            cameraId = 0;
            yaw = 0f;
            tactical = false;
            zoomWidened = false;
        }

        private static void RunIdlePan()
        {
            ApplyPose();

            Vector2 pan = Vector2.zero;
            if (getKeyAxisMethod != null)
                pan = (Vector2)getKeyAxisMethod.Invoke(camera, null);

            if (BattleCameraPlugin.EdgePanEnabled)
                AddEdgePan(ref pan);

            if (!ApproximatelyZero(pan.x) || !ApproximatelyZero(pan.y))
            {
                Vector3 height = Vector3.one;
                if (heightFactorMethod != null)
                    height = (Vector3)heightFactorMethod.Invoke(camera, null);

                float scrollSpeed = scrollSpeedField != null ? (float)scrollSpeedField.GetValue(camera) : 1f;
                float x = Mathf.Clamp(pan.x, -1f, 1f) * scrollSpeed;
                float y = Mathf.Clamp(pan.y, -1f, 1f) * scrollSpeed;
                if (height.x != 0f)
                    x /= height.x;
                if (height.z != 0f)
                    y /= height.z;

                Vector3 world = RotatePan(x, y, yaw);
                Vector3 offset = offsetField != null ? (Vector3)offsetField.GetValue(camera) : Vector3.zero;
                if (moveOffsetMethod != null)
                    moveOffsetMethod.Invoke(camera, new object[] { offset + world });
                if (cameraLockField != null)
                    cameraLockField.SetValue(camera, true);
            }
            else if (cameraLockField != null)
            {
                cameraLockField.SetValue(camera, false);
            }

            if (updatePositionMethod != null)
                updatePositionMethod.Invoke(camera, null);
        }

        private static void AddEdgePan(ref Vector2 pan)
        {
            if (borderRectsMethod == null || scrollBorderField == null)
                return;

            float border = Convert.ToSingle(scrollBorderField.GetValue(camera));
            object[] args = new object[] { border, new Rect(), new Rect() };
            borderRectsMethod.Invoke(null, args);
            Rect outer = (Rect)args[1];
            Rect inner = (Rect)args[2];
            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            if (!outer.Contains(mouse) || inner.Contains(mouse) || border <= 0f)
                return;

            if (mouse.x < inner.xMin)
                pan.x -= (inner.xMin - mouse.x) / border;
            else if (mouse.x > inner.xMax)
                pan.x += (mouse.x - inner.xMax) / border;

            if (mouse.y < inner.yMin)
                pan.y -= (inner.yMin - mouse.y) / border;
            else if (mouse.y > inner.yMax)
                pan.y += (mouse.y - inner.yMax) / border;
        }

        private static Vector3 RotatePan(float x, float y, float yawDegrees)
        {
            float rad = yawDegrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            return new Vector3(x * cos + y * sin, 0f, -x * sin + y * cos);
        }

        private static void ApplyPose()
        {
            if (camera == null || angleField == null)
                return;
            ApplyRotation((float)angleField.GetValue(camera));
            if (updatePositionMethod != null)
                updatePositionMethod.Invoke(camera, null);
        }

        private static void ApplyRotation(float pitch)
        {
            Transform transform = GetCameraTransform();
            if (transform == null)
                return;
            transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
            if (angleField != null)
                angleField.SetValue(camera, pitch);
        }

        private static Transform GetCameraTransform()
        {
            if (transformField != null)
            {
                Transform stored = transformField.GetValue(camera) as Transform;
                if (stored != null)
                    return stored;
            }
            Component component = camera as Component;
            return component != null ? component.transform : null;
        }

        private static void CaptureStockZoom()
        {
            stockClose = ReadBoundaryDistance(theaterField);
            stockFar = ReadBoundaryDistance(topDownField);
            if (stockFar < stockClose)
            {
                float swap = stockClose;
                stockClose = stockFar;
                stockFar = swap;
            }
            if (zoomField != null && camera != null)
                stockZoom = (float)zoomField.GetValue(camera);
        }

        private static void WidenZoom()
        {
            if (camera == null || BattleCameraPlugin.Instance == null)
                return;

            float closeFactor = BattleCameraPlugin.Instance.closeZoomFactor.Value;
            float farFactor = BattleCameraPlugin.Instance.farZoomFactor.Value;
            if (closeFactor < 0.35f)
                closeFactor = 0.35f;
            if (closeFactor > 1f)
                closeFactor = 1f;
            if (farFactor < 1f)
                farFactor = 1f;
            if (farFactor > 2.5f)
                farFactor = 2.5f;

            float close = stockClose * closeFactor;
            float far = stockFar * farFactor;
            if (close < 8f)
                close = 8f;
            if (far <= close + 1f)
                far = close + 1f;

            SetBoundaryDistance(theaterField, close);
            SetBoundaryDistance(topDownField, far);
            zoomWidened = true;
            stockRestored = false;

            if (setZoomMethod != null && zoomField != null)
            {
                float zoom = (float)zoomField.GetValue(camera);
                if (zoom < close)
                    zoom = close;
                if (zoom > far)
                    zoom = far;
                setZoomMethod.Invoke(camera, new object[] { zoom });
            }
        }

        private static float CurrentClose()
        {
            float close = ReadBoundaryDistance(theaterField);
            float far = ReadBoundaryDistance(topDownField);
            return close < far ? close : far;
        }

        private static float CurrentFar()
        {
            float close = ReadBoundaryDistance(theaterField);
            float far = ReadBoundaryDistance(topDownField);
            return close > far ? close : far;
        }

        private static float ReadBoundaryDistance(FieldInfo boundaryField)
        {
            if (camera == null || boundaryField == null || boundaryDistanceField == null)
                return 0f;
            object boundary = boundaryField.GetValue(camera);
            if (boundary == null)
                return 0f;
            return (float)boundaryDistanceField.GetValue(boundary);
        }

        private static void SetBoundaryDistance(FieldInfo boundaryField, float distance)
        {
            if (camera == null || boundaryField == null || boundaryDistanceField == null)
                return;
            object boundary = boundaryField.GetValue(camera);
            if (boundary == null)
                return;
            boundaryDistanceField.SetValue(boundary, distance);
        }

        private static object GetBattle()
        {
            if (camera == null || battleField == null)
                return null;
            return battleField.GetValue(camera);
        }

        private static object FindActiveUnit()
        {
            object battle = GetBattle();
            if (battle == null)
                return null;

            if (getControllersMethod != null)
            {
                IEnumerable controllers = getControllersMethod.Invoke(battle, null) as IEnumerable;
                if (controllers != null)
                {
                    foreach (object controller in controllers)
                    {
                        if (controller == null || playerControllerType == null || !playerControllerType.IsInstanceOfType(controller))
                            continue;
                        if (doingTurnField != null)
                        {
                            object doing = doingTurnField.GetValue(controller);
                            if (!(doing is bool) || !(bool)doing)
                                continue;
                        }
                        if (controllerObjectMethod != null)
                        {
                            object unit = controllerObjectMethod.Invoke(controller, null);
                            if (unit != null)
                                return unit;
                        }
                    }
                }
            }

            if (getNextObjectMethod != null)
                return getNextObjectMethod.Invoke(battle, null);
            return null;
        }

        private static bool ApproximatelyZero(float value)
        {
            return value > -0.0001f && value < 0.0001f;
        }

        private static void ResolveTypes()
        {
            if (typesResolved)
                return;
            typesResolved = true;
            cameraType = FindType("BattleCameraController");
            battleManagerType = FindType("BattleManager");
            battleControllerType = FindType("BattleController");
            playerControllerType = FindType("BattlePlayerController");
            menuType = FindType("GameMenuManager");
            uiCameraType = FindType("UICamera");
            utilsType = FindTypeWithMethod("Utils", "GetBorderScrollRects");

            if (menuType != null)
            {
                PropertyInfo instance = menuType.GetProperty("Instance", StaticFlags);
                if (instance != null)
                    menuInstanceMethod = instance.GetGetMethod(true);
                menuInBattleMethod = menuType.GetMethod("IsInBattle", InstanceFlags);
            }
            if (uiCameraType != null)
            {
                PropertyInfo hovered = uiCameraType.GetProperty("hoveredObject", StaticFlags);
                if (hovered != null)
                    hoveredObjectMethod = hovered.GetGetMethod(true);
            }
            if (utilsType != null)
                borderRectsMethod = utilsType.GetMethod("GetBorderScrollRects", StaticFlags);
            if (battleManagerType != null)
            {
                isPausedMethod = battleManagerType.GetMethod("IsPaused", InstanceFlags);
                getControllersMethod = battleManagerType.GetMethod("GetControllers", InstanceFlags);
                getNextObjectMethod = battleManagerType.GetMethod("GetNextObjectStart", InstanceFlags);
            }
            if (battleControllerType != null)
            {
                controllerObjectMethod = battleControllerType.GetMethod("GetObject", InstanceFlags);
                doingTurnField = battleControllerType.GetField("_doingTurn", InstanceFlags);
            }
        }

        private static void CacheCameraMembers()
        {
            if (cameraType == null)
                return;
            angleField = cameraType.GetField("_angle", InstanceFlags);
            zoomField = cameraType.GetField("_zoom", InstanceFlags);
            wantedZoomField = cameraType.GetField("_wantedZoom", InstanceFlags);
            zoomStepField = cameraType.GetField("_zoomStep", InstanceFlags);
            offsetField = cameraType.GetField("_offset", InstanceFlags);
            battleField = cameraType.GetField("_battle", InstanceFlags);
            theaterField = cameraType.GetField("_theaterBoundaries", InstanceFlags);
            topDownField = cameraType.GetField("_topDownBoundaries", InstanceFlags);
            cameraLockField = cameraType.GetField("_cameraLock", InstanceFlags);
            scrollBorderField = cameraType.GetField("_scrollBorderWidth", InstanceFlags);
            scrollSpeedField = cameraType.GetField("_scrollSpeed", InstanceFlags);
            transformField = cameraType.GetField("_transform", InstanceFlags);

            updateIdleMethod = cameraType.GetMethod("UpdateIdle", InstanceFlags);
            updateRotationMethod = cameraType.GetMethod("UpdateRotation", InstanceFlags);
            updatePositionMethod = cameraType.GetMethod("UpdatePosition", InstanceFlags);
            lateUpdateMethod = cameraType.GetMethod("LateUpdate", InstanceFlags);
            startMethod = cameraType.GetMethod("Start", InstanceFlags);
            getKeyAxisMethod = cameraType.GetMethod("GetKeyAxis", InstanceFlags);
            heightFactorMethod = cameraType.GetMethod("CalculateHeightFactor", InstanceFlags, null, Type.EmptyTypes, null);
            moveOffsetMethod = cameraType.GetMethod("MoveOffsetTo", InstanceFlags);
            setWantedZoomMethod = cameraType.GetMethod("SetWantedZoom", InstanceFlags);
            setZoomMethod = cameraType.GetMethod("SetZoom", InstanceFlags);
            moveToObjectMethod = cameraType.GetMethod("MoveTo", InstanceFlags, null, new Type[] { FindType("BattleObject"), typeof(bool) }, null);

            Type boundaryType = FindType("CameraBoundaries");
            if (boundaryType != null)
                boundaryDistanceField = boundaryType.GetField("_distance", InstanceFlags);
        }

        private static Type FindTypeWithMethod(string name, string methodName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch (Exception)
                {
                    continue;
                }
                if (types == null)
                    continue;
                for (int j = 0; j < types.Length; j++)
                {
                    if (types[j] == null || types[j].Name != name)
                        continue;
                    if (types[j].GetMethod(methodName, StaticFlags) != null)
                        return types[j];
                }
            }
            return FindType(name);
        }

        private static Type FindType(string name)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(name);
                if (type != null)
                    return type;
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch (Exception)
                {
                    continue;
                }
                if (types == null)
                    continue;
                for (int j = 0; j < types.Length; j++)
                {
                    if (types[j] != null && types[j].Name == name)
                        return types[j];
                }
            }
            return null;
        }
    }

    internal static class BattleCameraPatches
    {
        public static bool UpdateRotationPrefix(object __instance, float a)
        {
            return BattleCameraRig.HandleUpdateRotation(__instance, a);
        }

        public static bool UpdateIdlePrefix(object __instance)
        {
            return BattleCameraRig.HandleUpdateIdle(__instance);
        }

        public static void LateUpdatePostfix(object __instance)
        {
            BattleCameraRig.HandleLateUpdate(__instance);
        }

        public static void StartPostfix(object __instance)
        {
            BattleCameraRig.HandleStart(__instance);
        }
    }
}
