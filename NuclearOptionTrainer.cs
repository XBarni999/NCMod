using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NCMod
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("NuclearOption.exe")]
    public sealed class NuclearOptionTrainer : BaseUnityPlugin
    {
        public const string PluginGuid = "ua.ncmod.nuclearoption.trainer";
        public const string PluginName = "NCMod Trainer and Cockpit Physics";
        public const string PluginVersion = "1.3.1";

        private const int WindowId = 340101;
        private const CursorFlags MenuCursorFlag = (CursorFlags)(1 << 30);


        internal static NuclearOptionTrainer Instance;
        internal static bool UnlimitedAmmo;
        internal static bool UnlimitedFuel;
        internal static bool CockpitPhysics;
        internal static bool HideTargetMarkers;

        private Harmony _harmony;
        private bool _hostEnabled;
        internal static bool IsHost
        {
            get { Player player; return Instance != null && Instance.isActiveAndEnabled && TryGetLocalPlayer(out player) && player.IsServer; }
        }
        private Rect _windowRect = new Rect(24f, 80f, 640f, 520f);
        private int _rankTarget;
        private ConfigEntry<float> _menuWidth;
        private ConfigEntry<float> _menuHeight;
        private Vector2 _resizeStartMouse;
        private Vector2 _resizeStartSize;
        private int _menuTab;
        private Vector2 _menuScroll;
        private ConfigEntry<int> _spawnAltitude;
        private int _lastSpawnAircraft;
        private Aircraft _pendingAirStartAircraft;
        private int _pendingAirStartHeight;
        private readonly Dictionary<Rigidbody, RigidbodyInterpolation> _airStartInterpolation =
            new Dictionary<Rigidbody, RigidbodyInterpolation>();
        private readonly Dictionary<Joint, Vector2> _airStartJoints = new Dictionary<Joint, Vector2>();
        private readonly Dictionary<Rigidbody, bool> _airStartCollisions = new Dictionary<Rigidbody, bool>();
        private int _settleTicks;
        private float _nextAirStartAt;
        private float _spawnReadyAt;
        private Texture2D _panelTexture;
        private static readonly string[] MenuTabs = { "Flight", "Camera / HUD", "Funds / Rank" };
        private static readonly int[] SpawnHeights = { 500, 1000, 2000, 5000 };
        private string _status = "Host controls ready.";
        private float _statusUntil;
        private bool _menuVisible;
        private HudHideMode _hudHideMode;
        private float _nextCanvasSweep;
        private readonly Dictionary<int, CanvasRestoreState> _hiddenCanvases =
            new Dictionary<int, CanvasRestoreState>();
        private readonly Dictionary<int, GameObjectRestoreState> _hiddenMarkerObjects =
            new Dictionary<int, GameObjectRestoreState>();

        private ConfigEntry<KeyboardShortcut> _menuKey;
        private ConfigEntry<KeyboardShortcut> _alternateMenuKey;
        private ConfigEntry<KeyboardShortcut> _interfaceToggleKey;
        private ConfigEntry<KeyboardShortcut> _markersToggleKey;
        private ConfigEntry<bool> _unlimitedAmmoConfig;
        private ConfigEntry<bool> _unlimitedFuelConfig;
        private ConfigEntry<bool> _cockpitPhysicsConfig;

        internal ConfigEntry<float> PositionStrength;
        internal ConfigEntry<float> RotationStrength;
        internal ConfigEntry<float> ShakeStrength;
        internal ConfigEntry<float> MaxPositionOffset;
        internal ConfigEntry<float> MaxRotationOffset;
        internal ConfigEntry<float> SonicBoomShakeStrength;
        internal ConfigEntry<float> SonicBoomVolumeMultiplier;

        private GUIStyle _windowStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _smallStyle;
        private GUISkin _menuSkin;
        private float _saveConfigAt;
        private readonly Vector2[] _tabScroll = new Vector2[3];
        private static readonly string[] AutomaticHeights = { "Off", "500 m", "1000 m", "2000 m", "5000 m" };

        private void Awake()
        {
            Instance = this;
            _menuWidth = Config.Bind("Menu", "Width", 640f, "Trainer window width in pixels; also adjustable by dragging its bottom-right corner.");
            _menuHeight = Config.Bind("Menu", "Height", 520f, "Trainer window height in pixels; also adjustable by dragging its bottom-right corner.");
            _windowRect.width = _menuWidth.Value;
            _windowRect.height = _menuHeight.Value;
            _spawnAltitude = Config.Bind("AirStart", "Altitude", 0,
                "Automatic air start after entering a new aircraft: 0 off, or 500/1000/2000/5000 metres above local terrain.");

            _menuKey = Config.Bind("Keybinds", "MenuToggleKey", new KeyboardShortcut(KeyCode.Insert),
                "Primary key used to show or hide the trainer window.");
            _alternateMenuKey = Config.Bind("Keybinds", "AlternateMenuToggleKey", new KeyboardShortcut(KeyCode.F10),
                "Alternate key used to show or hide the trainer window.");
            _interfaceToggleKey = Config.Bind("Keybinds", "InterfaceToggleKey", new KeyboardShortcut(KeyCode.F8),
                "Hide or restore screen-space HUD while preserving physical cockpit displays.");
            _markersToggleKey = Config.Bind("Keybinds", "TargetMarkersToggleKey", new KeyboardShortcut(KeyCode.F9),
                "Hide or restore target markers only. Cockpit displays and menus remain visible.");
            _unlimitedAmmoConfig = Config.Bind("Cheats", "UnlimitedAmmo", false,
                "Keep ammunition loaded on the locally controlled aircraft.");
            _unlimitedFuelConfig = Config.Bind("Cheats", "UnlimitedFuel", false,
                "Prevent fuel consumption on the locally controlled aircraft.");
            _cockpitPhysicsConfig = Config.Bind("CockpitPhysics", "Enabled", true,
                "Enable procedural cockpit head movement.");
            PositionStrength = Config.Bind("CockpitPhysics", "PositionStrength", 1.0f,
                "Head translation intensity. Recommended range: 0.25 to 2.0.");
            RotationStrength = Config.Bind("CockpitPhysics", "RotationStrength", 1.0f,
                "Head rotation intensity. Recommended range: 0.25 to 2.0.");
            ShakeStrength = Config.Bind("CockpitPhysics", "ShakeStrength", 1.0f,
                "Turbulence, impulse and high-G shake intensity.");
            MaxPositionOffset = Config.Bind("CockpitPhysics", "MaxPositionOffset", 0.115f,
                "Hard safety clamp for procedural head translation, in metres.");
            MaxRotationOffset = Config.Bind("CockpitPhysics", "MaxRotationOffset", 8.0f,
                "Hard safety clamp for procedural head rotation, in degrees.");
            SonicBoomShakeStrength = Config.Bind("CockpitPhysics", "SonicBoomShakeStrength", 1.0f,
                "Cockpit impulse when the local aircraft crosses Mach 1.");
            SonicBoomVolumeMultiplier = Config.Bind("CockpitPhysics", "SonicBoomVolumeMultiplier", 1.8f,
                "Volume multiplier applied only to the game's sonic-boom clip.");

            UnlimitedAmmo = _unlimitedAmmoConfig.Value;
            UnlimitedFuel = _unlimitedFuelConfig.Value;
            CockpitPhysics = _cockpitPhysicsConfig.Value;

            _harmony = new Harmony(PluginGuid);
            Config.SaveOnConfigSet = false;
            Config.SettingChanged += OnSettingChanged;
            Logger.LogInfo(PluginName + " " + PluginVersion + " ready; activates only for the local server host.");
        }

        private void OnSettingChanged(object sender, SettingChangedEventArgs args)
        { _saveConfigAt = Time.unscaledTime + 0.5f; }

        private void OnDestroy()
        {
            Config.SettingChanged -= OnSettingChanged;
            if (_saveConfigAt > 0f) Config.Save();
            CursorManager.SetFlag(MenuCursorFlag, false);
            RestoreAirStartPhysics();
            SetHudHideMode(HudHideMode.Visible);
            if (_panelTexture != null) Destroy(_panelTexture);
            if (_menuSkin != null) Destroy(_menuSkin);
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
            }

            CockpitHeadMotion.ClearApplied();
            Instance = null;
        }

        private void OnDisable()
        {
            _menuVisible = false;
            _hostEnabled = false;
            _pendingAirStartAircraft = null;
            _lastSpawnAircraft = 0;
            _spawnReadyAt = 0f;
            CursorManager.SetFlag(MenuCursorFlag, false);
            RestoreAirStartPhysics();
            SetHudHideMode(HudHideMode.Visible);
            CockpitHeadMotion.ClearApplied();
            if (_harmony != null) _harmony.UnpatchSelf();
        }

        private void Update()
        {
            if (_saveConfigAt > 0f && Time.unscaledTime >= _saveConfigAt)
            { Config.Save(); _saveConfigAt = 0f; }
            bool host = IsHost;
            if (host != _hostEnabled)
            {
                if (host)
                {
                    try { _harmony.PatchAll(typeof(NuclearOptionTrainer).Assembly); }
                    catch (Exception ex)
                    {
                        _harmony.UnpatchSelf();
                        Logger.LogError("Host activation failed: " + ex);
                        enabled = false;
                        return;
                    }
                }
                else
                {
                    _menuVisible = false;
                    CursorManager.SetFlag(MenuCursorFlag, false);
                    _pendingAirStartAircraft = null;
                    _lastSpawnAircraft = 0;
                    _spawnReadyAt = 0f;
                    RestoreAirStartPhysics();
                    SetHudHideMode(HudHideMode.Visible);
                    CockpitHeadMotion.ClearApplied();
                    _harmony.UnpatchSelf();
                }
                _hostEnabled = host;
            }
            if (!host) return;
            if (_menuKey.Value.IsDown() || _alternateMenuKey.Value.IsDown())
            {
                _menuVisible = !_menuVisible;
                CursorManager.SetFlag(MenuCursorFlag, _menuVisible);
            }

            if (_interfaceToggleKey.Value.IsDown())
            {
                SetHudHideMode(_hudHideMode == HudHideMode.CleanScreen ? HudHideMode.Visible : HudHideMode.CleanScreen);
            }

            if (_markersToggleKey.Value.IsDown())
            {
                SetHudHideMode(_hudHideMode == HudHideMode.TargetMarkersOnly ? HudHideMode.Visible : HudHideMode.TargetMarkersOnly);
            }

            if (_hudHideMode != HudHideMode.Visible && Time.unscaledTime >= _nextCanvasSweep)
            {
                ApplyHudHideMode();
                _nextCanvasSweep = Time.unscaledTime + 0.35f;
            }

            Aircraft current;
            if (GameManager.GetLocalAircraft(out current) && current != null)
            {
                if (_lastSpawnAircraft != current.GetInstanceID())
                {
                    _lastSpawnAircraft = current.GetInstanceID();
                    _spawnReadyAt = Time.unscaledTime + 1f;
                }
                if (_spawnReadyAt > 0f && Time.unscaledTime >= _spawnReadyAt)
                {
                    _spawnReadyAt = 0f;
                    if (Array.IndexOf(SpawnHeights, _spawnAltitude.Value) >= 0) AirStart(_spawnAltitude.Value);
                }
            }
            else _lastSpawnAircraft = 0;
        }

        private void OnGUI()
        {
            if (!IsHost || !_menuVisible) return;
            EnsureStyles();

            if (_menuVisible)
            {
                HandleWindowResize();
                _windowRect.width = Mathf.Clamp(_windowRect.width, Mathf.Min(440f, Screen.width), Mathf.Max(1f, Screen.width));
                _windowRect.height = Mathf.Clamp(_windowRect.height, Mathf.Min(320f, Screen.height), Mathf.Max(1f, Screen.height));
                GUISkin previousSkin = GUI.skin;
                GUI.skin = _menuSkin;
                _windowRect = GUILayout.Window(WindowId, _windowRect, DrawWindow,
                    "NCMod " + PluginVersion + "  |  HOST", _windowStyle,
                    GUILayout.Width(_windowRect.width), GUILayout.Height(_windowRect.height));
                GUI.skin = previousSkin;
                _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
                _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));
            }

        }

        private void HandleWindowResize()
        {
            int control = GUIUtility.GetControlID(WindowId + 1, FocusType.Passive);
            Event evt = Event.current;
            Rect grip = new Rect(_windowRect.xMax - 28f, _windowRect.yMax - 28f, 28f, 28f);
            if (evt.type == EventType.MouseDown && evt.button == 0 && grip.Contains(evt.mousePosition))
            {
                GUIUtility.hotControl = control;
                _resizeStartMouse = evt.mousePosition;
                _resizeStartSize = _windowRect.size;
                evt.Use();
            }
            else if (GUIUtility.hotControl == control)
            {
                if (evt.type == EventType.MouseDrag)
                {
                    Vector2 size = _resizeStartSize + evt.mousePosition - _resizeStartMouse;
                    _windowRect.width = Mathf.Clamp(size.x, Mathf.Min(440f, Screen.width), Mathf.Max(1f, Screen.width - _windowRect.x));
                    _windowRect.height = Mathf.Clamp(size.y, Mathf.Min(320f, Screen.height), Mathf.Max(1f, Screen.height - _windowRect.y));
                    evt.Use();
                }
                else if (evt.type == EventType.MouseUp && evt.button == 0)
                {
                    GUIUtility.hotControl = 0;
                    _menuWidth.Value = _windowRect.width;
                    _menuHeight.Value = _windowRect.height;
                    evt.Use();
                }
            }
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginHorizontal();
            Aircraft localAircraft;
            bool hasAircraft = GameManager.GetLocalAircraft(out localAircraft) && localAircraft != null && !localAircraft.disabled;
            GUILayout.Label(hasAircraft ? "HOST  |  Aircraft ready" : "HOST  |  Enter an aircraft for flight controls", _smallStyle);
            if (GUILayout.Button("Close", GUILayout.Width(70f)))
            { _menuVisible = false; CursorManager.SetFlag(MenuCursorFlag, false); }
            GUILayout.EndHorizontal();
            int tab = GUILayout.Toolbar(_menuTab, MenuTabs, GUILayout.Height(36f));
            if (tab != _menuTab)
            { _tabScroll[_menuTab] = _menuScroll; _menuTab = tab; _menuScroll = _tabScroll[tab]; }
            _menuScroll = GUILayout.BeginScrollView(_menuScroll, GUILayout.Height(Mathf.Max(100f, _windowRect.height - 150f)), GUILayout.ExpandWidth(true));
            if (_menuTab == 2)
            {
                GUILayout.Space(8f);
                GUILayout.Label("ECONOMY", _headerStyle);

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("+10M", GUILayout.Height(26f)))
                {
                    AddTeamFunds(10f);
                }
                if (GUILayout.Button("+100M", GUILayout.Height(26f)))
                {
                    AddTeamFunds(100f);
                }
                if (GUILayout.Button("+500M", GUILayout.Height(26f)))
                {
                    AddTeamFunds(500f);
                }
                GUILayout.EndHorizontal();
                GUILayout.Label("Adds millions to your personal account balance.", _smallStyle);

                GUILayout.Space(5f);
                GUILayout.Label("PROGRESSION", _headerStyle);
                Player player;
                int maxRank = GetMaximumRank(TryGetLocalPlayer(out player) ? player : null);
                _rankTarget = Mathf.Clamp(_rankTarget, 0, maxRank);
                GUILayout.Label("Rank: " + _rankTarget + " / " + maxRank, _smallStyle);
                _rankTarget = Mathf.RoundToInt(GUILayout.HorizontalSlider(_rankTarget, 0f, maxRank));
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Apply rank", GUILayout.Height(24f)))
                {
                    SetRank(_rankTarget);
                }
                if (GUILayout.Button("Max rank", GUILayout.Height(24f)))
                {
                    _rankTarget = maxRank;
                    SetRank(maxRank);
                }
                GUILayout.EndHorizontal();

                GUILayout.Space(5f);
            }
            if (_menuTab == 0)
            {
                GUILayout.Label("AIR START", _headerStyle);
                GUILayout.Label("Height above terrain · preserves attitude and airborne speed", _smallStyle);
                GUI.enabled = hasAircraft && _settleTicks == 0 && Time.unscaledTime >= _nextAirStartAt;
                GUILayout.BeginHorizontal();
                foreach (int height in SpawnHeights)
                    if (GUILayout.Button(height + " m", GUILayout.Height(30f))) AirStart(height);
                GUILayout.EndHorizontal();
                GUI.enabled = true;
                GUILayout.Label("Automatic air start for each new aircraft", _smallStyle);
                int automatic = Array.IndexOf(SpawnHeights, _spawnAltitude.Value) + 1;
                int selected = GUILayout.Toolbar(automatic, AutomaticHeights, GUILayout.Height(32f));
                if (selected != automatic) _spawnAltitude.Value = selected == 0 ? 0 : SpawnHeights[selected - 1];
                GUILayout.Space(10f);
                GUILayout.Label("FLIGHT", _headerStyle);
                SetToggle(ref UnlimitedAmmo, _unlimitedAmmoConfig, "Unlimited ammo");
                SetToggle(ref UnlimitedFuel, _unlimitedFuelConfig, "Unlimited fuel");
            }
            if (_menuTab == 1)
            {
                SetToggle(ref CockpitPhysics, _cockpitPhysicsConfig, "Dynamic cockpit head physics");

                bool cleanScreen = GUILayout.Toggle(_hudHideMode == HudHideMode.CleanScreen,
                    "Clean screen (keep cockpit displays)  [" + _interfaceToggleKey.Value + "]");
                if (cleanScreen != (_hudHideMode == HudHideMode.CleanScreen))
                {
                    SetHudHideMode(cleanScreen ? HudHideMode.CleanScreen : HudHideMode.Visible);
                }
                bool markersOnly = GUILayout.Toggle(_hudHideMode == HudHideMode.TargetMarkersOnly,
                    "Hide target markers only  [" + _markersToggleKey.Value + "]");
                if (markersOnly != (_hudHideMode == HudHideMode.TargetMarkersOnly))
                {
                    SetHudHideMode(markersOnly ? HudHideMode.TargetMarkersOnly : HudHideMode.Visible);
                }

                GUILayout.Space(4f);
                GUILayout.Label("Camera intensity: " + PositionStrength.Value.ToString("0.00", CultureInfo.InvariantCulture), _smallStyle);
                float cameraIntensity = GUILayout.HorizontalSlider(PositionStrength.Value, 0.25f, 2.0f);
                if (Math.Abs(cameraIntensity - PositionStrength.Value) > 0.001f)
                {
                    PositionStrength.Value = cameraIntensity;
                    RotationStrength.Value = cameraIntensity;
                }
                GUILayout.Label("Shake: " + ShakeStrength.Value.ToString("0.00", CultureInfo.InvariantCulture), _smallStyle);
                float shake = GUILayout.HorizontalSlider(ShakeStrength.Value, 0f, 2f);
                if (Math.Abs(shake - ShakeStrength.Value) > 0.001f) ShakeStrength.Value = shake;
                if (GUILayout.Button("Reset camera settings"))
                {
                    PositionStrength.Value = RotationStrength.Value = ShakeStrength.Value = 1f;
                    SonicBoomShakeStrength.Value = 1f; SonicBoomVolumeMultiplier.Value = 1.8f;
                    MaxPositionOffset.Value = 0.115f; MaxRotationOffset.Value = 8f;
                    CockpitHeadMotion.Reset();
                }

            }
            GUILayout.EndScrollView();
            GUILayout.Space(8f);
            if (Time.unscaledTime < _statusUntil)
            {
                GUILayout.Label(_status, _smallStyle);
            }
            else
            {
                GUILayout.Label(_menuKey.Value + " / " + _alternateMenuKey.Value +
                                " menu • " + _interfaceToggleKey.Value + " clean • " +
                                _markersToggleKey.Value + " markers", _smallStyle);
            }

            GUI.Label(new Rect(_windowRect.width - 26f, _windowRect.height - 26f, 24f, 24f), "◢", _headerStyle);
            GUI.DragWindow(new Rect(0f, 0f, _windowRect.width, 28f));
        }

        // Called before the game samples positions/velocities for its aerodynamic jobs.
        internal void ProcessAirStart()
        {
            if (!IsHost) { _pendingAirStartAircraft = null; RestoreAirStartPhysics(); return; }
            // Discard cached ground contact for one simulation step only.
            foreach (var entry in _airStartCollisions)
                if (entry.Key != null) entry.Key.detectCollisions = entry.Value;
            _airStartCollisions.Clear();
            if (_settleTicks > 0 && --_settleTicks == 0) RestoreAirStartPhysics();
            if (_pendingAirStartAircraft == null) return;
            Aircraft requested = _pendingAirStartAircraft;
            int altitude = _pendingAirStartHeight;
            _pendingAirStartAircraft = null;
            Aircraft current;
            if (!GameManager.GetLocalAircraft(out current) || current != requested) return;
            try { ExecuteAirStart(altitude); }
            catch (Exception ex)
            {
                RestoreAirStartPhysics();
                ShowStatus("Air start failed; see BepInEx log.");
                Logger.LogError(ex);
            }
        }

        private void AirStart(int altitude)
        {
            if (Array.IndexOf(SpawnHeights, altitude) < 0) return;
            if (_settleTicks > 0 || Time.unscaledTime < _nextAirStartAt)
            { ShowStatus("Air start settling; please wait."); return; }
            Player player;
            if (!TryGetAuthoritativePlayer(out player)) return;
            Aircraft aircraft;
            if (!GameManager.GetLocalAircraft(out aircraft) || aircraft == null) return;
            _pendingAirStartAircraft = aircraft;
            _pendingAirStartHeight = altitude;
        }

        private void RestoreAirStartPhysics()
        {
            foreach (var entry in _airStartCollisions)
                if (entry.Key != null) entry.Key.detectCollisions = entry.Value;
            _airStartCollisions.Clear();
            foreach (var entry in _airStartJoints)
                if (entry.Key != null)
                {
                    // Retain any reduction caused by real damage during the transition.
                    entry.Key.breakForce = Mathf.Min(entry.Value.x, entry.Key.breakForce);
                    entry.Key.breakTorque = Mathf.Min(entry.Value.y, entry.Key.breakTorque);
                }
            _airStartJoints.Clear();
            foreach (var entry in _airStartInterpolation)
                if (entry.Key != null) entry.Key.interpolation = entry.Value;
            _airStartInterpolation.Clear();
            _settleTicks = 0;
        }

        private void ExecuteAirStart(int altitude)
        {
            Player player;
            if (!TryGetAuthoritativePlayer(out player)) return;
            Aircraft aircraft;
            if (!GameManager.GetLocalAircraft(out aircraft) || aircraft == null || aircraft.rb == null || !aircraft.LocalSim || aircraft.disabled || aircraft.definition == null)
            { ShowStatus("Enter your aircraft first."); return; }
            Vector3 forward = Vector3.ProjectOnPlane(aircraft.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.5f) forward = Vector3.forward;
            Vector3 target = aircraft.transform.position;
            RaycastHit hit;
            float terrainY = Datum.LocalSeaY;
            if (Physics.Raycast(target + Vector3.up * 20000f, Vector3.down, out hit, 40000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.ShipsMask))
                terrainY = Mathf.Max(terrainY, hit.point.y);
            target.y = terrainY + altitude;
            bool rotor = aircraft.GetComponentInChildren<RotorShaft>(true) != null;
            bool prop = aircraft.GetComponentInChildren<ConstantSpeedProp>(true) != null || aircraft.GetComponentInChildren<PropFan>(true) != null;
            AircraftParameters parameters = aircraft.definition.aircraftParameters;
            float speed = rotor ? 40f : prop ? 100f : 180f;
            if (!rotor && parameters != null)
                speed = Mathf.Max(speed, Mathf.Max(parameters.takeoffSpeed, parameters.approachSpeed) * 1.35f);
            if (parameters != null && parameters.maxSpeed > 1f)
                speed = Mathf.Min(speed, parameters.maxSpeed * 0.8f);
            // In flight, move vertically without changing attitude or airspeed.
            // A ground start adds the same launch velocity to each body.
            Vector3 translation = Vector3.up * (target.y - aircraft.rb.position.y);
            Vector3 velocityDelta = Vector3.zero;
            bool groundStart = aircraft.radarAlt < 8f;
            if (groundStart)
            {
                Vector3 currentVelocity = aircraft.rb.velocity;
                Vector3 launchVelocity = forward * Mathf.Max(speed, Vector3.Dot(currentVelocity, forward));
                velocityDelta = launchVelocity - currentVelocity;
            }

            // AeroPart.CreateRB unparents jointed parts. Transform children alone are incomplete.
            var bodySet = new HashSet<Rigidbody> { aircraft.rb };
            foreach (UnitPart part in aircraft.partLookup)
            {
                if (part == null || part.parentUnit != aircraft || part.IsDetached()) continue;
                if (part.rb != null) bodySet.Add(part.rb);
                foreach (Rigidbody child in part.GetComponentsInChildren<Rigidbody>(true))
                    bodySet.Add(child);
            }
            foreach (Rigidbody child in aircraft.GetComponentsInChildren<Rigidbody>(true))
                bodySet.Add(child);
            // Include connected aircraft bodies even when no longer parented to the root.
            var pendingBodies = new Queue<Rigidbody>(bodySet);
            while (pendingBodies.Count > 0)
            {
                Rigidbody body = pendingBodies.Dequeue();
                UnitPart owner = body.GetComponentInParent<UnitPart>();
                if (owner != null && (owner.parentUnit != aircraft || owner.IsDetached()))
                { ShowStatus("Release detached or external loads before air start."); return; }
                foreach (Joint joint in body.GetComponents<Joint>())
                {
                    Rigidbody connected = joint.connectedBody;
                    if (connected == null)
                    { ShowStatus("Release the world-anchored connection before air start."); return; }
                    if (bodySet.Contains(connected)) continue;
                    UnitPart connectedPart = connected.GetComponentInParent<UnitPart>();
                    if (connectedPart == null || connectedPart.parentUnit != aircraft || connectedPart.IsDetached())
                    { ShowStatus("Release the externally connected load before air start."); return; }
                    bodySet.Add(connected);
                    pendingBodies.Enqueue(connected);
                }
            }

            Rigidbody[] bodies = bodySet.ToArray();
            Vector3[] positions = new Vector3[bodies.Length];
            Vector3[] velocities = new Vector3[bodies.Length];
            // Snapshot every body's physics pose before moving any transform.
            for (int i = 0; i < bodies.Length; i++)
            {
                positions[i] = bodies[i].position + translation;
                velocities[i] = bodies[i].velocity + velocityDelta;
                _airStartInterpolation.Add(bodies[i], bodies[i].interpolation);
                bodies[i].interpolation = RigidbodyInterpolation.None;
                _airStartCollisions.Add(bodies[i], bodies[i].detectCollisions);
                bodies[i].detectCollisions = false;
                foreach (Joint joint in bodies[i].GetComponents<Joint>())
                {
                    _airStartJoints.Add(joint, new Vector2(joint.breakForce, joint.breakTorque));
                    joint.breakForce = float.PositiveInfinity;
                    joint.breakTorque = float.PositiveInfinity;
                }
            }
            _settleTicks = 3;
            _nextAirStartAt = Time.unscaledTime + 1f;
            aircraft.transform.position += translation;
            for (int i = 0; i < bodies.Length; i++)
            {
                bodies[i].position = positions[i];
                if (!bodies[i].isKinematic)
                {
                    if (groundStart) bodies[i].velocity = velocities[i];
                    bodies[i].WakeUp();
                }
            }
            Logger.LogInfo("Air start relocated " + bodies.Length + " bodies from " + aircraft.partLookup.Count + " registered parts.");
            if (groundStart)
            {
                aircraft.GetInputs().throttle = rotor ? 0.65f : 0.75f;
                aircraft.NetworkIgnition = true;
                aircraft.GetInputs().brake = 0f;
            }
            // Match each acceleration baseline to the actual body sampled by the game.
            aircraft.velocityPrev = aircraft.CockpitRB().velocity;
            aircraft.accel = Vector3.zero;
            aircraft.gForce = 0f;
            aircraft.speed = aircraft.velocityPrev.magnitude;
            if (aircraft.pilots != null)
                foreach (Pilot pilot in aircraft.pilots)
                {
                    if (pilot == null || pilot.dead || pilot.ejected) continue;
                    Rigidbody pilotBody = pilot.GetUnitPart()?.rb;
                    pilot.velocityPrev = pilotBody != null ? pilotBody.velocity : Vector3.zero;
                    pilot.accel = Vector3.zero;
                    pilot.gForce = 0f;
                }
            Physics.SyncTransforms();
            aircraft.CheckRadarAlt();
            CockpitHeadMotion.Reset();
            ShowStatus("Air start: " + altitude + " m AGL / " + (aircraft.speed * 3.6f).ToString("0") + " km/h.");
        }

        private void SetToggle(ref bool runtimeValue, ConfigEntry<bool> config, string label)
        {
            bool value = GUILayout.Toggle(runtimeValue, label);
            if (value != runtimeValue)
            {
                runtimeValue = value;
                config.Value = value;
                if (!value && label.IndexOf("cockpit", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    CockpitHeadMotion.Reset();
                }
            }
        }

        private void AddTeamFunds(float millions)
        {
            Player player;
            if (!TryGetAuthoritativePlayer(out player))
            {
                ShowStatus("Player not found.");
                return;
            }

            try
            {
                float before = player.Allocation;
                player.AddAllocation(millions);
                float actual = player.Allocation;
                ShowStatus("Player funds: " + before.ToString("N2", CultureInfo.InvariantCulture) + "M → " +
                           actual.ToString("N2", CultureInfo.InvariantCulture) + "M (added " +
                           (actual - before).ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + "M).");
            }
            catch (Exception ex)
            {
                ShowStatus("Player-funds change failed; see BepInEx log.");
                Logger.LogError(ex);
            }
        }

        private void SetRank(int rank)
        {
            Player player;
            if (!TryGetAuthoritativePlayer(out player))
            {
                return;
            }

            try
            {
                int clamped = Mathf.Clamp(rank, 0, GetMaximumRank(player));
                player.SetRank(clamped, true);
                _rankTarget = clamped;
                ShowStatus("Rank set to " + clamped + ".");
            }
            catch (Exception ex)
            {
                ShowStatus("Rank change failed; see BepInEx log.");
                Logger.LogError(ex);
            }
        }

        private bool TryGetAuthoritativePlayer(out Player player)
        {
            if (!TryGetLocalPlayer(out player))
            {
                ShowStatus("No active local player. Enter a flight session first.");
                return false;
            }

            if (!player.IsServer)
            {
                ShowStatus("Trainer actions are server-authoritative: use single-player or host the session.");
                return false;
            }

            return true;
        }

        internal static bool TryGetLocalPlayer(out Player player)
        {
            player = null;
            try
            {
                return GameManager.GetLocalPlayer<Player>(out player) && player != null;
            }
            catch
            {
                player = null;
                return false;
            }
        }

        private static int GetMaximumRank(Player player)
        {
            if (player == null)
            {
                return 10;
            }

            try
            {
                FieldInfo field = AccessTools.Field(typeof(Player), "rankThresholds");
                float[] thresholds = field == null ? null : field.GetValue(player) as float[];
                return thresholds == null || thresholds.Length == 0 ? 10 : thresholds.Length - 1;
            }
            catch
            {
                return 10;
            }
        }

        private void ShowStatus(string message)
        {
            _status = message;
            _statusUntil = Time.unscaledTime + 5f;
            Logger.LogMessage(message);
        }

        private void SetHudHideMode(HudHideMode mode)
        {
            if (_hudHideMode == mode && (mode != HudHideMode.Visible ||
                                        (_hiddenCanvases.Count == 0 && _hiddenMarkerObjects.Count == 0)))
            {
                return;
            }

            RestoreHiddenHud();
            _hudHideMode = mode;
            HideTargetMarkers = mode == HudHideMode.TargetMarkersOnly || mode == HudHideMode.CleanScreen;
            if (mode != HudHideMode.Visible)
            {
                ApplyHudHideMode();
                _nextCanvasSweep = Time.unscaledTime + 0.35f;
                ShowStatus(mode == HudHideMode.CleanScreen
                    ? "Screen-space HUD hidden; cockpit displays preserved."
                    : "Target markers hidden; HUD and cockpit displays preserved.");
            }
            else
            {
                ShowStatus("Game UI and target markers restored.");
            }
        }

        private void RestoreHiddenHud()
        {
            foreach (CanvasRestoreState state in _hiddenCanvases.Values)
                if (state.Canvas != null) state.Canvas.enabled = state.WasEnabled;
            _hiddenCanvases.Clear();

            foreach (GameObjectRestoreState state in _hiddenMarkerObjects.Values)
                if (state.Object != null) state.Object.SetActive(state.WasActive);
            _hiddenMarkerObjects.Clear();
        }

        private void ApplyHudHideMode()
        {
            if (_hudHideMode == HudHideMode.CleanScreen)
            {
                CaptureAndHideScreenCanvases();
                CaptureAndHideTargetMarkers();
            }
            else if (_hudHideMode == HudHideMode.TargetMarkersOnly) CaptureAndHideTargetMarkers();
        }

        private void CaptureAndHideScreenCanvases()
        {
            var canvases = new List<Canvas>();
            try
            {
                FlightHud[] flightHuds = Resources.FindObjectsOfTypeAll<FlightHud>();
                for (int i = 0; i < flightHuds.Length; i++)
                {
                    Canvas canvas = flightHuds[i] == null ? null : flightHuds[i].GetComponentInParent<Canvas>(true);
                    if (canvas != null && !canvases.Contains(canvas)) canvases.Add(canvas);
                }
                CombatHUD[] combatHuds = Resources.FindObjectsOfTypeAll<CombatHUD>();
                for (int i = 0; i < combatHuds.Length; i++)
                {
                    Canvas canvas = combatHuds[i] == null ? null : combatHuds[i].GetComponentInParent<Canvas>(true);
                    if (canvas != null && !canvases.Contains(canvas)) canvases.Add(canvas);
                }
            }
            catch (Exception ex)
            {
                Logger.LogDebug("Canvas scan failed: " + ex.Message);
                return;
            }

            for (int i = 0; i < canvases.Count; i++)
            {
                Canvas canvas = canvases[i];
                if (canvas == null || canvas.gameObject == null || !canvas.gameObject.scene.IsValid())
                {
                    continue;
                }

                int id = canvas.GetInstanceID();
                if (!_hiddenCanvases.ContainsKey(id))
                {
                    _hiddenCanvases.Add(id, new CanvasRestoreState
                    {
                        Canvas = canvas,
                        WasEnabled = canvas.enabled
                    });
                }

                if (canvas.enabled)
                {
                    canvas.enabled = false;
                }
            }
        }

        private static readonly FieldInfo HudIconLayer = AccessTools.Field(typeof(CombatHUD), "iconLayer");
        private static readonly FieldInfo HudTargetArrow = AccessTools.Field(typeof(CombatHUD), "targetArrow");
        private static readonly FieldInfo HudTargetDesignator = AccessTools.Field(typeof(CombatHUD), "targetDesignator");

        private void CaptureAndHideTargetMarkers()
        {
            CombatHUD[] huds;
            try { huds = Resources.FindObjectsOfTypeAll<CombatHUD>(); }
            catch (Exception ex)
            {
                Logger.LogDebug("Target-marker scan failed: " + ex.Message);
                return;
            }

            FieldInfo iconLayerField = HudIconLayer;
            FieldInfo targetArrowField = HudTargetArrow;
            FieldInfo targetDesignatorField = HudTargetDesignator;
            for (int i = 0; i < huds.Length; i++)
            {
                CombatHUD hud = huds[i];
                if (hud == null) continue;
                Transform iconLayer = iconLayerField == null ? null : iconLayerField.GetValue(hud) as Transform;
                Behaviour arrow = targetArrowField == null ? null : targetArrowField.GetValue(hud) as Behaviour;
                Behaviour designator = targetDesignatorField == null ? null : targetDesignatorField.GetValue(hud) as Behaviour;
                HideMarkerObject(iconLayer == null ? null : iconLayer.gameObject);
                HideMarkerObject(arrow == null ? null : arrow.gameObject);
                HideMarkerObject(designator == null ? null : designator.gameObject);
            }
        }

        private void HideMarkerObject(GameObject go)
        {
            if (go == null || !go.activeSelf) return;
            int id = go.GetInstanceID();
            if (!_hiddenMarkerObjects.ContainsKey(id))
                _hiddenMarkerObjects.Add(id, new GameObjectRestoreState { Object = go, WasActive = true });
            go.SetActive(false);
        }

        private static bool IsMainMenuObject(GameObject go)
        {
            string scene = go.scene.IsValid() ? go.scene.name : string.Empty;
            if (scene.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            for (Transform t = go.transform; t != null; t = t.parent)
                if (t.name.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }


        private void EnsureStyles()
        {
            if (_windowStyle != null)
            {
                return;
            }

            _panelTexture = new Texture2D(1, 1);
            _panelTexture.SetPixel(0, 0, new Color(0.055f, 0.075f, 0.10f, 0.97f));
            _panelTexture.Apply();
            _menuSkin = Instantiate(GUI.skin);
            _menuSkin.button.fontSize = 13;
            _menuSkin.button.padding = new RectOffset(10, 10, 7, 7);
            _menuSkin.toggle.fontSize = 14;
            _menuSkin.toggle.padding = new RectOffset(22, 6, 7, 7);
            _windowStyle = new GUIStyle(GUI.skin.window)
            {
                padding = new RectOffset(16, 16, 28, 16),
                normal = { background = _panelTexture, textColor = Color.white },
                onNormal = { background = _panelTexture },
                fontSize = 14
            };
            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.45f, 0.82f, 1f, 1f) }
            };
            _smallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                wordWrap = true,
                normal = { textColor = new Color(0.82f, 0.85f, 0.88f, 1f) }
            };
        }

        private sealed class CanvasRestoreState
        {
            public Canvas Canvas;
            public bool WasEnabled;
        }

        private sealed class GameObjectRestoreState
        {
            public GameObject Object;
            public bool WasActive;
        }

        private enum HudHideMode
        {
            Visible,
            CleanScreen,
            TargetMarkersOnly
        }
    }

    [HarmonyPatch(typeof(NuclearOption.Jobs.JobManager), "FixedUpdateEarly")]
    internal static class AirStartBeforeJobsPatch
    {
        private static void Prefix()
        {
            if (NuclearOptionTrainer.Instance != null) NuclearOptionTrainer.Instance.ProcessAirStart();
        }
    }

    [HarmonyPatch(typeof(HUDUnitMarker), "UpdateVisibility")]
    internal static class HUDUnitMarkerVisibilityPatch
    {
        private static readonly FieldInfo ImageField = AccessTools.Field(typeof(HUDUnitMarker), "image");

        private static void Postfix(HUDUnitMarker __instance)
        {
            if (!NuclearOptionTrainer.IsHost || !NuclearOptionTrainer.HideTargetMarkers || __instance == null || ImageField == null) return;
            Behaviour image = ImageField.GetValue(__instance) as Behaviour;
            if (image != null) image.enabled = false;
        }
    }

    [HarmonyPatch(typeof(TargetMarker), "Show")]
    internal static class TargetMarkerShowPatch
    {
        private static void Prefix(ref bool value)
        {
            if (NuclearOptionTrainer.IsHost && NuclearOptionTrainer.HideTargetMarkers) value = false;
        }
    }

    [HarmonyPatch(typeof(CombatHUD), "LateUpdate")]
    internal static class CombatHudMarkerLayerPatch
    {
        private static readonly FieldInfo IconLayerField = AccessTools.Field(typeof(CombatHUD), "iconLayer");
        private static readonly FieldInfo TargetArrowField = AccessTools.Field(typeof(CombatHUD), "targetArrow");
        private static readonly FieldInfo TargetDesignatorField = AccessTools.Field(typeof(CombatHUD), "targetDesignator");

        private static void Postfix(CombatHUD __instance)
        {
            if (!NuclearOptionTrainer.IsHost || !NuclearOptionTrainer.HideTargetMarkers || __instance == null) return;
            SetInactive(IconLayerField == null ? null : IconLayerField.GetValue(__instance) as Component);
            SetInactive(TargetArrowField == null ? null : TargetArrowField.GetValue(__instance) as Component);
            SetInactive(TargetDesignatorField == null ? null : TargetDesignatorField.GetValue(__instance) as Component);
        }

        private static void SetInactive(Component component)
        {
            if (component != null && component.gameObject.activeSelf) component.gameObject.SetActive(false);
        }
    }

    [HarmonyPatch]
    internal static class UnlimitedAmmoWeaponPatch
    {
        private static readonly FieldInfo AmmoField = AccessTools.Field(typeof(Weapon), "ammo");
        private static readonly FieldInfo AttachedUnitField = AccessTools.Field(typeof(Weapon), "attachedUnit");
        private static readonly FieldInfo StationField = AccessTools.Field(typeof(Weapon), "weaponStation");

        private static IEnumerable<MethodBase> TargetMethods()
        {
            Assembly assembly = typeof(Weapon).Assembly;
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t != null).ToArray();
            }

            foreach (Type type in types)
            {
                if (type.IsAbstract || !typeof(Weapon).IsAssignableFrom(type))
                {
                    continue;
                }

                MethodInfo[] methods;
                try
                {
                    methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                                              BindingFlags.DeclaredOnly);
                }
                catch
                {
                    continue;
                }

                foreach (MethodInfo method in methods)
                {
                    if (method.Name == "Fire" || method.Name == "RemoteSingleFire")
                    {
                        yield return method;
                    }
                }
            }
        }

        private static void Prefix(object __instance, out int __state)
        {
            __state = -1;
            Weapon weapon = __instance as Weapon;
            if (!NuclearOptionTrainer.IsHost || !NuclearOptionTrainer.UnlimitedAmmo || !IsLocalWeapon(weapon) || AmmoField == null)
            {
                return;
            }

            object value = AmmoField.GetValue(weapon);
            if (value is int)
            {
                __state = (int)value;
            }
        }

        private static void Postfix(object __instance, int __state)
        {
            if (__state < 0 || !NuclearOptionTrainer.IsHost || !NuclearOptionTrainer.UnlimitedAmmo || AmmoField == null)
            {
                return;
            }

            Weapon weapon = __instance as Weapon;
            if (weapon == null)
            {
                return;
            }

            AmmoField.SetValue(weapon, __state);
            WeaponStation station = StationField == null ? null : StationField.GetValue(weapon) as WeaponStation;
            if (station != null)
            {
                station.AccountAmmo();
            }
        }

        internal static bool IsLocalWeapon(Weapon weapon)
        {
            if (weapon == null || AttachedUnitField == null)
            {
                return false;
            }

            Aircraft aircraft = AttachedUnitField.GetValue(weapon) as Aircraft;
            return aircraft != null && GameManager.IsLocalAircraft(aircraft);
        }
    }

    [HarmonyPatch(typeof(Aircraft), "UseFuel")]
    internal static class UnlimitedFuelPatch
    {
        private static bool Prefix(Aircraft __instance, ref bool __result)
        {
            if (!NuclearOptionTrainer.IsHost || !NuclearOptionTrainer.UnlimitedFuel || __instance == null || !GameManager.IsLocalAircraft(__instance))
            {
                return true;
            }

            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(CameraCockpitState), "UpdateState")]
    internal static class CockpitCameraPatch
    {
        private static void Prefix(CameraCockpitState __instance, CameraStateManager cam)
        {
            CockpitHeadMotion.RemoveApplied(cam);
        }
        private static void Postfix(CameraCockpitState __instance, CameraStateManager cam)
        {
            if (!NuclearOptionTrainer.IsHost || !NuclearOptionTrainer.CockpitPhysics)
            {
                CockpitHeadMotion.Reset();
                return;
            }

            CockpitHeadMotion.Apply(__instance, cam);
        }
    }

    [HarmonyPatch(typeof(CameraCockpitState), "LeaveState")]
    internal static class CockpitExitPatch
    {
        private static void Prefix(CameraStateManager cam)
        { CockpitHeadMotion.RemoveApplied(cam); CockpitHeadMotion.Reset(); }
    }

    [HarmonyPatch(typeof(CameraCockpitState), "FixedUpdateState")]
    internal static class CockpitInertiaPatch
    {
        private static void Prefix(ref float ___lowFreqShake, out float __state)
        { __state = ___lowFreqShake; }
        private static void Postfix(CameraStateManager cam, float __state,
            ref float ___lowFreqShake, ref Vector3 ___camRelativePos, ref Vector3 ___camRelativeVel, ref float ___antiSlump)
        {
            if (!NuclearOptionTrainer.IsHost || !NuclearOptionTrainer.CockpitPhysics || cam == null || !GameManager.GetLocalAircraft(out Aircraft aircraft) || cam.followingUnit != aircraft) return;
            ___camRelativePos = Vector3.zero; ___camRelativeVel = Vector3.zero; ___antiSlump = 0f;
            ___lowFreqShake = Mathf.Lerp(__state, 0f, 5f * Time.fixedDeltaTime);
            cam.cockpitRattle.volume = ___lowFreqShake;
        }
    }

    internal static class CockpitHeadMotion
    {
        private static Quaternion _appliedRotation = Quaternion.identity;
        private static Vector3 _appliedPosition;
        private static Transform _appliedTransform;
        internal static void ClearApplied()
        {
            if (_appliedTransform != null)
            {
                _appliedTransform.localRotation *= Quaternion.Inverse(_appliedRotation);
                _appliedTransform.localPosition -= _appliedPosition;
            }
            _appliedRotation = Quaternion.identity;
            _appliedPosition = Vector3.zero;
            _appliedTransform = null;
            Reset();
        }
        internal static void RemoveApplied(CameraStateManager cam)
        {
            if (cam != null && _appliedTransform == cam.transform)
            {
                cam.transform.localRotation *= Quaternion.Inverse(_appliedRotation);
                cam.transform.localPosition -= _appliedPosition;
            }
            _appliedRotation = Quaternion.identity; _appliedPosition = Vector3.zero; _appliedTransform = null;
        }
        private static readonly FieldInfo AircraftField = AccessTools.Field(typeof(CameraCockpitState), "aircraft");

        private enum AirframeMotionClass
        {
            Propeller,
            Rotorcraft,
            Jet,
            Supersonic
        }

        private static int _aircraftId;
        private static Vector3 _previousVelocity;
        private static float _lastPhysicsTime;
        private static Vector3 _sampledG = Vector3.up;
        private static float _sampledImpulse;
        private static Vector3 _previousAcceleration;
        private static Vector3 _positionOffset;
        private static Vector3 _positionVelocity;
        private static Vector3 _rotationOffset;
        private static Vector3 _rotationVelocity;
        private static float _noiseTime;
        private static float _previousMach;
        private static float _sonicKick;
        private static float _lastSonicCrossing = -100f;
        private static AirframeMotionClass _motionClass;
                private static bool _initialized;

        internal static void Apply(CameraCockpitState state, CameraStateManager cam)
        {
            if (CameraStateManager.cameraMode != CameraMode.cockpit || state == null || cam == null || AircraftField == null || NuclearOptionTrainer.Instance == null)
            {
                Reset();
                return;
            }

            Aircraft aircraft = AircraftField.GetValue(state) as Aircraft;
            if (aircraft == null || !aircraft.isActiveAndEnabled || !GameManager.IsLocalAircraft(aircraft))
            {
                Reset();
                return;
            }

            Rigidbody body = aircraft.rb;
            Transform cameraTransform = cam.transform;
            if (body == null || cameraTransform == null)
            {
                Reset();
                return;
            }

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            Transform aircraftTransform = aircraft.transform;
            int id = aircraft.GetInstanceID();
            if (!_initialized || _aircraftId != id)
            {
                _aircraftId = id;
                _previousVelocity = body.velocity;
                _lastPhysicsTime = Time.fixedTime;
                _sampledG = Vector3.up;
                _sampledImpulse = 0f;
                _previousAcceleration = aircraftTransform.InverseTransformDirection(-Physics.gravity) / 9.80665f;
                _positionOffset = Vector3.zero;
                _positionVelocity = Vector3.zero;
                _rotationOffset = Vector3.zero;
                _rotationVelocity = Vector3.zero;
                _noiseTime = 0f;
                _motionClass = ClassifyAircraft(aircraft);
                _previousMach = GetMach(aircraft);
                _sonicKick = 0f;
                _initialized = true;
                return;
            }

            if (Time.timeScale <= 0f || !GameManager.flightControlsEnabled) return;
            float physicsDt = Time.fixedTime - _lastPhysicsTime;
            if (physicsDt > 0f)
            {
                Vector3 worldAcceleration = (body.velocity - _previousVelocity) / Mathf.Max(physicsDt, Time.fixedDeltaTime);
                Vector3 specificAcceleration = worldAcceleration - Physics.gravity;
                Vector3 localG = aircraftTransform.InverseTransformDirection(specificAcceleration) / 9.80665f;
                localG.z = 0f;
                Vector3 localJerk = (localG - _previousAcceleration) / Mathf.Max(physicsDt, Time.fixedDeltaTime);

                _previousVelocity = body.velocity;
                _previousAcceleration = localG;
                _sampledG = localG;
                _sampledImpulse = Mathf.Clamp01(localJerk.magnitude / 85f);
                _lastPhysicsTime = Time.fixedTime;
            }
            Vector3 localGSample = _sampledG;
            Vector3 dynamicG = localGSample - Vector3.up;
            Vector3 localAngularVelocity = aircraftTransform.InverseTransformDirection(body.angularVelocity);
            MotionProfile profile = GetMotionProfile(_motionClass);
            float highG = Mathf.Clamp01((Mathf.Abs(localGSample.y) - 1.8f) / 4.7f);
            float maneuver = Mathf.Clamp01(dynamicG.magnitude / 2.25f);
            float impulse = _sampledImpulse;
            float positionStrength = Mathf.Clamp(NuclearOptionTrainer.Instance.PositionStrength.Value, 0f, 3f) *
                                     profile.Position * 0.45f;
            float rotationStrength = Mathf.Clamp(NuclearOptionTrainer.Instance.RotationStrength.Value, 0f, 3f) *
                                     profile.Rotation * 0.45f;
            float shakeStrength = Mathf.Clamp(NuclearOptionTrainer.Instance.ShakeStrength.Value, 0f, 3f);

            float mach = GetMach(aircraft);
            if (_previousMach < 1.0f && mach >= 1.0f && Time.unscaledTime - _lastSonicCrossing > 3f)
            {
                _sonicKick = Mathf.Clamp(NuclearOptionTrainer.Instance.SonicBoomShakeStrength.Value, 0f, 3f);
                _lastSonicCrossing = Time.unscaledTime;
                cam.ShakeCamera(0.22f * _sonicKick, 0.16f * _sonicKick);
            }
            _previousMach = mach;
            _sonicKick = Mathf.MoveTowards(_sonicKick, 0f, dt * 2.8f);

            // Local aircraft axes: x right, y up, z forward. The head lags opposite acceleration.
            Vector3 targetPosition = new Vector3(-dynamicG.x * 0.010f, -dynamicG.y * 0.0075f,
                0f) * positionStrength;
            targetPosition += new Vector3(-localAngularVelocity.y, localAngularVelocity.z,
                localAngularVelocity.x) * (0.005f * positionStrength);
            targetPosition.z -= _sonicKick * 0.018f;

            Vector3 targetRotation = new Vector3(-localAngularVelocity.x * 1.5f,
                -dynamicG.x * 0.25f + localAngularVelocity.y * 1.1f,
                dynamicG.x * 1.15f - localAngularVelocity.z * 1.4f) * rotationStrength;
            targetRotation.x += _sonicKick * 1.8f;

            float smoothTime = Mathf.Lerp(0.15f, 0.075f, Mathf.Max(highG, impulse));
            _positionOffset = Vector3.SmoothDamp(_positionOffset, targetPosition, ref _positionVelocity,
                smoothTime, 2f, dt);
            _rotationOffset = Vector3.SmoothDamp(_rotationOffset, targetRotation, ref _rotationVelocity,
                smoothTime * 0.85f, 90f, dt);


            _noiseTime += dt * Mathf.Lerp(profile.NoiseFrequency, profile.NoiseFrequency * 1.65f,
                Mathf.Max(highG, impulse));
            // Deliberately no constant base noise: stable flight and parked aircraft stay still.
            float transonic = Mathf.Clamp01(1f - Mathf.Abs(mach - 1f) / 0.16f);
            float shakeAmplitude = (transonic * 0.0012f + maneuver * 0.00028f + highG * 0.00105f + impulse * 0.00135f +
                                    _sonicKick * 0.0032f) * shakeStrength * profile.Shake;
            Vector3 positionNoise = new Vector3(
                SignedNoise(_noiseTime, 0.0f),
                SignedNoise(_noiseTime * 1.13f, 11.7f),
                SignedNoise(_noiseTime * 0.91f, 24.2f)) * shakeAmplitude;
            Vector3 rotationNoise = new Vector3(
                SignedNoise(_noiseTime * 1.21f, 37.1f),
                SignedNoise(_noiseTime * 0.96f, 50.4f),
                SignedNoise(_noiseTime * 1.08f, 63.8f)) * (shakeAmplitude * 72f);

            float maxPosition = Mathf.Clamp(NuclearOptionTrainer.Instance.MaxPositionOffset.Value, 0.01f, 0.3f);
            float maxRotation = Mathf.Clamp(NuclearOptionTrainer.Instance.MaxRotationOffset.Value, 1f, 20f);
            Vector3 finalPosition = Vector3.ClampMagnitude(_positionOffset + positionNoise, maxPosition);
            Vector3 finalRotation = ClampComponents(_rotationOffset + rotationNoise, maxRotation);

            // Applied after the game's own cockpit pose, preserving free-look, padlock and aiming.
            cameraTransform.localPosition += finalPosition;
            _appliedRotation = Quaternion.Euler(finalRotation);
            _appliedPosition = finalPosition;
            _appliedTransform = cameraTransform;
            cameraTransform.localRotation *= _appliedRotation;
        }

        private static float SignedNoise(float x, float seed)
        {
            return Mathf.PerlinNoise(x, seed) * 2f - 1f;
        }

        private static AirframeMotionClass ClassifyAircraft(Aircraft aircraft)
        {
            if (aircraft.GetComponentInChildren<RotorShaft>(true) != null)
            {
                return AirframeMotionClass.Rotorcraft;
            }
            if (aircraft.GetComponentInChildren<ConstantSpeedProp>(true) != null ||
                aircraft.GetComponentInChildren<PropFan>(true) != null)
            {
                return AirframeMotionClass.Propeller;
            }

            AircraftDefinition definition = aircraft.definition;
            float designedMaxSpeed = definition != null && definition.aircraftParameters != null
                ? definition.aircraftParameters.maxSpeed
                : 0f;
            return designedMaxSpeed > 360f ? AirframeMotionClass.Supersonic : AirframeMotionClass.Jet;
        }

        private static float GetMach(Aircraft aircraft)
        {
            float speedOfSound = LevelInfo.GetSpeedOfSound(aircraft.transform.position.y - Datum.origin.position.y);
            return speedOfSound > 1f ? aircraft.rb.velocity.magnitude / speedOfSound : 0f;
        }

        private static MotionProfile GetMotionProfile(AirframeMotionClass motionClass)
        {
            switch (motionClass)
            {
                case AirframeMotionClass.Propeller:
                    return new MotionProfile(0.62f, 0.68f, 0.65f, 21f);
                case AirframeMotionClass.Rotorcraft:
                    return new MotionProfile(0.72f, 0.82f, 0.78f, 12f);
                case AirframeMotionClass.Supersonic:
                    return new MotionProfile(0.92f, 0.82f, 0.82f, 17f);
                default:
                    return new MotionProfile(0.78f, 0.72f, 0.68f, 15f);
            }
        }

        private struct MotionProfile
        {
            public readonly float Position;
            public readonly float Rotation;
            public readonly float Shake;
            public readonly float NoiseFrequency;

            public MotionProfile(float position, float rotation, float shake, float noiseFrequency)
            {
                Position = position;
                Rotation = rotation;
                Shake = shake;
                NoiseFrequency = noiseFrequency;
            }
        }

        private static Vector3 ClampComponents(Vector3 value, float limit)
        {
            value.x = Mathf.Clamp(value.x, -limit, limit);
            value.y = Mathf.Clamp(value.y, -limit, limit);
            value.z = Mathf.Clamp(value.z, -limit, limit);
            return value;
        }

        internal static void Reset()
        {
            _aircraftId = 0;
            _previousVelocity = Vector3.zero;
            _previousAcceleration = Vector3.zero;
            _positionOffset = Vector3.zero;
            _positionVelocity = Vector3.zero;
            _rotationOffset = Vector3.zero;
            _rotationVelocity = Vector3.zero;
            _noiseTime = 0f;
            _previousMach = 0f;
            _sonicKick = 0f;
            _initialized = false;
        }
    }

    [HarmonyPatch(typeof(AudioSource), "PlayOneShot", new[] { typeof(AudioClip), typeof(float) })]
    internal static class SonicBoomVolumePatch
    {
        private static void Prefix(AudioClip clip, ref float volumeScale)
        {
            if (!NuclearOptionTrainer.IsHost || clip == null || NuclearOptionTrainer.Instance == null)
            {
                return;
            }

            GameAssets assets = GameAssets.i;
            if (assets != null && clip == assets.sonicBoom)
            {
                volumeScale *= Mathf.Clamp(
                    NuclearOptionTrainer.Instance.SonicBoomVolumeMultiplier.Value, 0.25f, 4f);
            }
        }
    }
}
