using System.Collections.Generic;
using Colossal.Logging;
using Game.Common;
using Game.Input;
using Game.Net;
using Game.Prefabs;
using Game.Tools;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using TrafficLanesMarkings.Utilities;

namespace TrafficLanesMarkings.Systems.Tool
{
    /// <summary>
    /// Base class for every TLM tool. It owns what all of them share:
    ///
    ///   - the registry the toolbar (TLMUISystem) and the hotkeys (<see cref="TLMToolHotkeySystem"/>)
    ///     read, so a new tool only has to exist to get a toolbar button and a toggle hotkey;
    ///   - enabling the vanilla apply / secondary apply / cancel actions while the tool runs;
    ///   - the road-network raycast and the cursor state derived from it;
    ///   - the input order of one frame: cancel steps back one state and closes the tool when
    ///     there is nothing left to step back from, then right-click, then left-click;
    ///   - picking a junction under the cursor, and telling a right-click from a camera drag;
    ///   - what the shared overlays ask of a tool: ground rings (TLMToolOverlaySystem), world
    ///     icons, a hint key and a transient message (TLMUISystem.Overlay.cs).
    ///
    /// A tool overrides <see cref="OnToolUpdate"/>, <see cref="StepBack"/>, <see cref="OnClick"/>
    /// and, when it needs right-click, <see cref="OnSecondaryClick"/>.
    /// </summary>
    public abstract partial class TLMToolSystemBase : ToolBaseSystem
    {
        protected static readonly ILog log = Mod.log;

        private static readonly List<TLMToolSystemBase> s_Tools = new List<TLMToolSystemBase>();

        /// <summary>Every TLM tool, in creation order. That is the toolbar order.</summary>
        public static IReadOnlyList<TLMToolSystemBase> Tools => s_Tools;

        /// <summary>Short stable id the UI uses for this tool: icon, tooltip and the ToggleTool
        /// trigger are keyed by it. Must match an entry of TOOLS in the UI's toolbar.tsx.</summary>
        public abstract string ToolKey { get; }

        /// <summary>Name of the <see cref="TLMSetting"/> keyboard action that toggles this tool,
        /// or null for a tool without a hotkey.</summary>
        public virtual string ToggleActionName => null;

        public bool IsActive => m_ToolSystem.activeTool == this;

        /// <summary>Key of the hint the tool box shows for the tool's current step, or null for
        /// none. The UI maps it to text lines (HINTS in mods/toolbar.tsx), so a new key needs
        /// an entry there.</summary>
        public virtual string HintKey => null;

        /// <summary>Key of a short message for the player, shown in the hints panel for a few
        /// seconds: why a click was refused, for example. Null when there is none. The UI maps
        /// it to text (MESSAGES in mods/toolbar.tsx).</summary>
        public string MessageKey => _messageKey != null && UnityEngine.Time.realtimeSinceStartup < _messageUntil ? _messageKey : null;

        private const float kMessageSeconds = 4f;
        private string _messageKey;
        private float _messageUntil;

        /// <summary>Shows a message in the hints panel for a few seconds.</summary>
        protected void ShowMessage(string messageKey)
        {
            _messageKey = messageKey;
            _messageUntil = UnityEngine.Time.realtimeSinceStartup + kMessageSeconds;
        }

        /// <summary>False while the cursor is over nothing the raycast accepts.</summary>
        protected bool HitSomething { get; private set; }
        /// <summary>Entity under the cursor, or Entity.Null.</summary>
        protected Entity HitEntity { get; private set; }
        /// <summary>Raycast hit position; zero when nothing is hit.</summary>
        public float3 CursorWorldPos { get; private set; }
        /// <summary>Node under the cursor, or Entity.Null.</summary>
        public Entity HoveredNode { get; private set; }

        /// <summary>Whether the tool offers the underground view. Off unless a tool opts in
        /// (Speed Limits); the switches below then do nothing.</summary>
        protected virtual bool SupportsUnderground => false;

        /// <summary>Underground view on: the raycast reaches tunnels and subways instead of the
        /// surface, and the game draws them (UndergroundViewSystem reads requireUnderground).
        /// Switched the way the game's default tool does it: the elevation keys and the
        /// underground button of the tool options come in through ElevationUp / ElevationDown /
        /// ElevationScroll / SetUnderground (DefaultToolSystem.cs:758-777).</summary>
        public bool Underground { get; private set; }

        public override bool allowUnderground => SupportsUnderground;

        public override void SetUnderground(bool underground)
        {
            if (SupportsUnderground) Underground = underground;
        }

        public override void ElevationUp() => SetUnderground(false);

        public override void ElevationDown() => SetUnderground(true);

        public override void ElevationScroll() => SetUnderground(!Underground);

        /// <summary>True in the frame the right mouse button comes back up after a click: the
        /// mouse hardly moved and the button was not held. A right-drag turns the camera, so
        /// tools that close or deselect on right-click use this, not the button press.</summary>
        protected bool RightClicked { get; private set; }

        // A click on a road this close to one of its ends counts as a click on that junction.
        private const float kEdgeEndSnap = 8f;
        private const float kClickMaxPixels = 6f;
        private const float kClickMaxSeconds = 0.35f;
        private bool _rightDown;
        private UnityEngine.Vector3 _rightDownPosition;
        private float _rightDownTime;

        public override PrefabBase GetPrefab() => null;
        public override bool TrySetPrefab(PrefabBase prefab) => false;

        protected override void OnCreate()
        {
            base.OnCreate();
            s_Tools.Add(this);
        }

        protected override void OnDestroy()
        {
            s_Tools.Remove(this);
            base.OnDestroy();
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            ClearCursor();
            // The base UpdateActions is empty, so applyAction and friends stay disabled from the
            // last ResetActions and clicks do nothing. Enable them the way DefaultToolSystem does,
            // minus its internal DeferStateUpdating batching, which isn't accessible from a mod.
            applyAction.shouldBeEnabled = true;
            secondaryApplyAction.shouldBeEnabled = true;
            cancelAction.shouldBeEnabled = true;
            requireUnderground = SupportsUnderground && Underground;
            OnToolActivated();
            log.Debug($"{GetType().Name}: activated");
        }

        protected override void OnStopRunning()
        {
            log.Debug($"{GetType().Name}: deactivated");
            OnToolDeactivated();
            ClearCursor();
            requireUnderground = false;
            base.OnStopRunning();
        }

        private void ClearCursor()
        {
            HitSomething = false;
            HitEntity = Entity.Null;
            CursorWorldPos = float3.zero;
            HoveredNode = Entity.Null;
            _messageKey = null;
            _rightDown = false;
            RightClicked = false;
        }

        private void UpdateRightClick()
        {
            RightClicked = false;
            if (secondaryApplyAction.WasPressedThisFrame())
            {
                _rightDown = true;
                _rightDownPosition = InputManager.instance.mousePosition;
                _rightDownTime = UnityEngine.Time.realtimeSinceStartup;
            }
            else if (_rightDown && secondaryApplyAction.WasReleasedThisFrame())
            {
                _rightDown = false;
                UnityEngine.Vector3 moved = InputManager.instance.mousePosition - _rightDownPosition;
                RightClicked = moved.sqrMagnitude <= kClickMaxPixels * kClickMaxPixels
                               && UnityEngine.Time.realtimeSinceStartup - _rightDownTime <= kClickMaxSeconds;
            }
        }

        /// <summary>The node under the cursor, or the nearer end of the road under the cursor
        /// when the cursor is close to that end. Entity.Null out on the open road.</summary>
        protected Entity ResolveHoveredJunction()
        {
            if (HoveredNode != Entity.Null) return HoveredNode;
            if (!HitSomething) return Entity.Null;
            return JunctionUtils.NearestEnd(EntityManager, HitEntity, CursorWorldPos, kEdgeEndSnap);
        }

        /// <summary>Roads and tracks on and above ground, nodes included; tunnels and subways
        /// instead while the underground view is on (the masks the game's net tool uses for
        /// the two, NetToolSystem.cs:6398-6405). A tool that needs something else overrides
        /// this and still calls the base first.</summary>
        public override void InitializeRaycast()
        {
            base.InitializeRaycast();
            m_ToolRaycastSystem.typeMask = TypeMask.Net | TypeMask.Terrain;
            m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.PublicTransportRoad | Layer.SubwayTrack | Layer.TrainTrack | Layer.TramTrack;
            m_ToolRaycastSystem.raycastFlags |= RaycastFlags.SubElements;
            m_ToolRaycastSystem.collisionMask = SupportsUnderground && Underground
                ? CollisionMask.Underground
                : CollisionMask.OnGround | CollisionMask.Overground;
        }

        protected sealed override JobHandle OnUpdate(JobHandle inputDeps)
        {
            requireUnderground = SupportsUnderground && Underground;
            HitSomething = GetRaycastResult(out Entity hitEntity, out RaycastHit hit);
            HitEntity = HitSomething ? hitEntity : Entity.Null;
            CursorWorldPos = HitSomething ? hit.m_HitPosition : float3.zero;
            HoveredNode = HitSomething && EntityManager.HasComponent<Node>(hitEntity) ? hitEntity : Entity.Null;
            UpdateRightClick();

            OnToolUpdate();

            if (cancelAction.WasPressedThisFrame())
            {
                if (!StepBack())
                {
                    log.Debug($"{GetType().Name}: cancel with nothing to step back from, closing");
                    CloseTool();
                }
                return inputDeps;
            }

            if (secondaryApplyAction.WasPressedThisFrame() && OnSecondaryClick())
                return inputDeps;

            if (applyAction.WasPressedThisFrame())
                OnClick();

            return inputDeps;
        }

        /// <summary>Activates this tool, or closes it when it is already the active one.</summary>
        public void Toggle(string source)
        {
            if (IsActive)
            {
                log.Debug($"{source}: closing {GetType().Name}");
                CloseTool();
            }
            else
            {
                log.Debug($"{source}: activating {GetType().Name}");
                m_ToolSystem.activeTool = this;
            }
        }

        /// <summary>Hands control back to the game's default tool.</summary>
        protected void CloseTool()
        {
            m_ToolSystem.activeTool = m_DefaultToolSystem;
        }

        /// <summary>Called when the tool becomes the active tool, after the vanilla actions are
        /// enabled. Reset selection state and enable the tool's own hotkeys here.</summary>
        protected virtual void OnToolActivated() { }

        /// <summary>Called when the tool stops being the active tool.</summary>
        protected virtual void OnToolDeactivated() { }

        /// <summary>Called every frame the tool is active, after the cursor state is refreshed
        /// and before any click is handled. Hover tests and the tool's own hotkeys go here.</summary>
        protected virtual void OnToolUpdate() { }

        /// <summary>Cancel (Esc) was pressed. Undo the most recent step of the tool's state and
        /// return true; return false when the tool is already in its initial state, which
        /// closes it.</summary>
        protected abstract bool StepBack();

        /// <summary>Left-click.</summary>
        protected abstract void OnClick();

        /// <summary>Right-click. Return true when the click was used; a left-click in the same
        /// frame is then ignored. The default steps back one state and never closes the
        /// tool.</summary>
        protected virtual bool OnSecondaryClick() => StepBack();

        /// <summary>Adds the circles TLMToolOverlaySystem draws on the ground for this tool:
        /// around what it is hovering and around what it has selected. Called every frame the
        /// tool is active.</summary>
        public virtual void CollectRings(List<HoverRing> rings) { }

        /// <summary>Adds this tool's world icons for the given pass. <paramref name="cameraPosition"/>
        /// lets the tool leave out what is too far away to matter. Called every frame by
        /// TLMUISystem: with <see cref="OverlayLevel.Active"/> while the tool is active, with
        /// <see cref="OverlayLevel.Persistent"/> while the tool box is open and it is not. Keep
        /// it cheap: cache anything that needs a search.</summary>
        public virtual void CollectIcons(OverlayLevel level, float3 cameraPosition, List<WorldIcon> icons) { }
    }
}
