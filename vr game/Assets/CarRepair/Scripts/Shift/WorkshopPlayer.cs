using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace CarRepair
{
    [DefaultExecutionOrder(-130)]
    public sealed class WorkshopPlayer : MonoBehaviour
    {
        WorkshopShift shift;
        XROrigin rig;
        WorkshopHandInteractor left, right;
        WorkshopBelt belt;
        internal WorkshopRatchetFeedback SocketFeedback { get; private set; }
        Transform socketHead;
        int seatFrame=-10;
        internal Transform SeatedHead => !Suspended && !PanelOpen && Time.frameCount-seatFrame<=1 ? socketHead : null;
        internal void SeatRatchet(Transform head) { socketHead=head; seatFrame=Time.frameCount; }
        WorkshopJob surfaceJob;
        BoxCollider sedanFootprint;
        Collider workshopFloor;
        readonly RaycastHit[] walkHits=new RaycastHit[48];
        readonly Collider[] walkOverlaps=new Collider[32];
        readonly HashSet<Collider> activeWalkOverlaps=new HashSet<Collider>();
        float walkSpeed;
        const float MinimumWalkStepSquared=1e-12f;
        Quaternion torso;
        Vector3 landing, facing;
        Vector3 seatEyeTarget, seatForwardTarget;
        bool landed, alignedTrackedHead, focused = true, appPaused, headsetOff, snapReady, stickExitArmed;
        float stickExitTimer;
        public bool IsSeatedInCabin { get; private set; }
        public System.Action StickBackExitSeat { get; set; }
        Coroutine transit;
        Material fade;
        GameObject curtain;
        Transform guide, guideLeft, guideRight;
        XRHMD headset;
        ButtonControl presence;
        readonly List<UnityEngine.XR.XRDisplaySubsystem> displays = new List<UnityEngine.XR.XRDisplaySubsystem>();
        bool displayFocused = true;

        public bool LeftHanded { get; set; }
        public bool ToggleGrab { get; set; }
        public bool SmoothTurn { get; set; }
        public bool NaturalDropTools { get; set; } = true;
        public float BeltHeight { get; set; }
        public bool BeltFront { get; set; }
        public bool Haptics { get; set; } = true;
        public Transform Head => rig && rig.Camera ? rig.Camera.transform : null;
        public Transform RatchetTip => belt ? belt.Tip : null;
        public Transform RatchetSlot => belt ? belt.RatchetSlot : null;
        public Transform LampSlot => belt ? belt.LampSlot : null;
        public bool RatchetHeld => belt && belt.RatchetHeld && shift && !shift.Paused && !shift.PanelOpen;
        internal bool RatchetTrigger => belt && belt.TriggerHeld;
        internal Transform RatchetLever => belt ? belt.Lever : null;
        public bool Loosen => belt && belt.Loosen;
        public bool ToolsStowed => belt && belt.Stowed;
        public bool BusyHands => (left && left.HoldsPart) || (right && right.HoldsPart);
        public int TrackingEpoch { get; private set; }
        public Transform LeftHand => left ? left.transform : null;
        public Transform RightHand => right ? right.transform : null;
        public WorkshopHandInteractor RatchetHand => belt ? belt.RatchetHand : null;
        public void SetFirstSedanTools(bool enabled) { if (belt) belt.SetFirstSedanTools(enabled); }
        public void PlaceFirstRatchet(Transform tray) { if (belt) belt.PlaceFirstRatchet(tray); }
        internal void ApplyUpgrades(ShiftRun run) { if (belt) belt.ApplyUpgrades(run); }
        internal void UpdateSedanFootprint(Transform sedan) => sedanFootprint = sedan ? sedan.GetComponent<BoxCollider>() : null;
        internal bool Suspended => !focused || !displayFocused || appPaused || headsetOff || transit != null;
        internal bool PanelOpen => shift.PanelOpen || shift.Paused;
        internal bool MenuVisible => shift.MenuVisible;
        internal bool ServicingFirstSedan => shift.ActiveJob is FirstSedanJob;
        internal bool ViewingStation => alignedTrackedHead && !Suspended && headset != null &&
            headset.isTracked.isPressed && (headset.trackingState.ReadValue() & 3) == 3;

        public void Initialize(WorkshopShift owner)
        {
            shift = owner;
            WorkshopToolSurface.Stationary(owner);
            sedanFootprint=owner.Sedan.GetComponent<BoxCollider>();
            foreach (var box in owner.Cart.root.GetComponentsInChildren<BoxCollider>())
                if (box.name=="Floor_Main") { workshopFloor=box; break; }
            rig = FindObjectOfType<XROrigin>();
            if (!rig || !rig.Camera) { Debug.LogError("Workshop player needs the scene XR Origin and its camera."); return; }
            var locomotion = rig.transform.Find("Locomotion");
            if (locomotion) locomotion.gameObject.SetActive(false);
            var cc = rig.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            foreach (var manager in rig.GetComponentsInChildren<ControllerInputActionManager>(true)) manager.enabled = false;
            foreach (var other in rig.GetComponentsInChildren<XRBaseInteractor>(true))
            {
                if (other is NearFarInteractor pointer)
                {
                    pointer.interactionLayers = 0;
                    pointer.enableNearCasting = false;
                    pointer.enableUIInteraction = false;
                    var visual = pointer.transform.Find("LineVisual");
                    if (visual) visual.gameObject.SetActive(false);
                }
                else other.enabled = false;
            }
            var space = rig.CameraFloorOffsetObject.transform;
            left = MakeHand(space,"Left Controller",true);
            right = MakeHand(space,"Right Controller",false);
            belt = WorkshopProps.Node(transform,"Tool holsters",Vector3.zero).AddComponent<WorkshopBelt>();
            belt.Setup(this);
            SocketFeedback=gameObject.AddComponent<WorkshopRatchetFeedback>();
            CreateCurtain();
            SubsystemManager.GetInstances(displays);
            foreach (var display in displays) display.displayFocusChanged += DisplayFocus;
        }

        WorkshopHandInteractor MakeHand(Transform space,string controllerName,bool isLeft)
        {
            var source = space.Find(controllerName);
            if (!source) { Debug.LogError("Workshop player requires " + controllerName + " inside the XR Origin."); return null; }
            foreach (var child in source.GetComponentsInChildren<Transform>(true))
                if (child.name == controllerName + " Visual" || child.name == "Poke Point Affordances" || child.name == "Teleport Interactor")
                    child.gameObject.SetActive(false);
            var hand = WorkshopProps.Node(space,isLeft ? "Left workshop hand" : "Right workshop hand",Vector3.zero)
                .AddComponent<WorkshopHandInteractor>();
            hand.Setup(this,source,isLeft,source.GetComponentInChildren<NearFarInteractor>(true));
            return hand;
        }

        void CreateCurtain()
        {
            curtain = GameObject.CreatePrimitive(PrimitiveType.Quad);
            curtain.name = "Station transition fade";
            var collider = curtain.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            curtain.transform.SetParent(Head,false);
            float z = Mathf.Max(.22f,rig.Camera.nearClipPlane + .06f);
            curtain.transform.localPosition = Vector3.forward * z;
            curtain.transform.localScale = Vector3.one * Mathf.Max(2f,9f*z);
            fade = new Material(Shader.Find("UI/Default"));
            fade.renderQueue = 3995;
            var renderer = curtain.GetComponent<Renderer>();
            renderer.sharedMaterial = fade;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            curtain.SetActive(false);
        }

        public void Travel(Vector3 floorPoint,Vector3 horizontalForward) =>
            Travel(floorPoint,horizontalForward,null);

        internal void Travel(Vector3 floorPoint,Vector3 horizontalForward,System.Action onAligned)
        {
            if (!Head) return;
            IsSeatedInCabin = false;
            WorkshopGrab.RecallAllDropped();
            landing = floorPoint;
            facing = Vector3.ProjectOnPlane(horizontalForward,Vector3.up).normalized;
            if (facing.sqrMagnitude < .001f) facing = Vector3.forward;
            if (transit != null) StopCoroutine(transit);
            GateInputs();
            if (!landed)
            {
                landed = true;
                Align();
                onAligned?.Invoke();
            }
            else transit = StartCoroutine(Transition(onAligned));
        }

        /// <summary>
        /// Comfortably seats the VR player inside the car's driver/passenger cabin using a brief fade curtain,
        /// aligning the player's actual eye height to the vehicle's natural driver eye point regardless of real height.
        /// </summary>
        public void EnterSeat(Vector3 eyeWorldTarget, Vector3 horizontalForward, System.Action onSeated = null)
        {
            if (!Head) return;
            seatEyeTarget = eyeWorldTarget;
            seatForwardTarget = Vector3.ProjectOnPlane(horizontalForward, Vector3.up).normalized;
            if (seatForwardTarget.sqrMagnitude < .001f) seatForwardTarget = Vector3.forward;
            IsSeatedInCabin = true;
            stickExitArmed = false;
            stickExitTimer = 0f;
            if (transit != null) StopCoroutine(transit);
            GateInputs();
            transit = StartCoroutine(SeatTransition(true, onSeated));
        }

        /// <summary>Exits the seated cabin view back to a clean standing position beside the open door.</summary>
        public void ExitSeat(Vector3 standFloorPos, Vector3 standForward, System.Action onExited = null)
        {
            if (!Head) return;
            landing = standFloorPos;
            facing = Vector3.ProjectOnPlane(standForward, Vector3.up).normalized;
            if (facing.sqrMagnitude < .001f) facing = Vector3.forward;
            IsSeatedInCabin = false;
            if (transit != null) StopCoroutine(transit);
            GateInputs();
            transit = StartCoroutine(SeatTransition(false, onExited));
        }

        public void ClearSeatImmediate() => IsSeatedInCabin = false;

        IEnumerator SeatTransition(bool entering, System.Action onDone)
        {
            curtain.SetActive(true);
            for (float t = 0; t < .09f; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0, 0, 0, Mathf.Clamp01(t / .09f));
                yield return null;
            }
            fade.color = Color.black;
            if (entering) AlignSeated();
            else Align();
            onDone?.Invoke();
            yield return null;
            for (float t = 0; t < .12f; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0, 0, 0, 1f - Mathf.Clamp01(t / .12f));
                yield return null;
            }
            curtain.SetActive(false);
            transit = null;
            GateInputs();
        }

        void AlignSeated()
        {
            if (Vector3.ProjectOnPlane(Head.forward, Vector3.up).sqrMagnitude > .0001f)
                rig.MatchOriginUpCameraForward(Vector3.up, seatForwardTarget);
            rig.MoveCameraToWorldLocation(seatEyeTarget);
            if (!UnityEngine.XR.XRSettings.isDeviceActive)
                Head.rotation = Quaternion.LookRotation((seatForwardTarget + Vector3.down * .22f).normalized, Vector3.up);
            torso = Quaternion.LookRotation(seatForwardTarget, Vector3.up);
            if (belt) belt.Follow(Head, landing.y, torso);
        }

        IEnumerator Transition(System.Action onAligned)
        {
            curtain.SetActive(true);
            for (float t = 0; t < .10f; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0,0,0,Mathf.Clamp01(t/.10f));
                yield return null;
            }
            fade.color = Color.black;
            Align();
            onAligned?.Invoke();
            yield return null;
            for (float t = 0; t < .14f; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0,0,0,1f-Mathf.Clamp01(t/.14f));
                yield return null;
            }
            curtain.SetActive(false);
            transit = null;
            GateInputs();
        }

        void Align()
        {
            // Rotate around the head and keep physical eye height, including in a chair.
            float physicalHeight = rig.CameraInOriginSpaceHeight;
            // Before a floor-tracked pose arrives, keep the desktop preview at eye level.
            // Moving the origin leaves the camera offset at its authored zero.
            bool hasHeadPose = headset != null && headset.isTracked.isPressed &&
                (headset.trackingState.ReadValue() & 3) == 3;
            if (!hasHeadPose && physicalHeight < .05f) physicalHeight = rig.CameraYOffset;
            if (Vector3.ProjectOnPlane(Head.forward,Vector3.up).sqrMagnitude > .0001f)
                rig.MatchOriginUpCameraForward(Vector3.up,facing);
            rig.MoveCameraToWorldLocation(landing + Vector3.up * physicalHeight);
            if (!hasHeadPose && !UnityEngine.XR.XRSettings.isDeviceActive)
            {
                // The desktop camera has no player to look down at the grille. Tracked eyes keep their own pitch.
                var sedan=shift.ActiveJob as SedanMountJob;
                Vector3 look=facing;
                if (shift.Station==ServiceStation.Hood && sedan && !sedan.Opened && sedan.HoodTarget)
                    look=sedan.HoodTarget.position+facing*.29f+Vector3.up*.08f-Head.position;
                Head.rotation=Quaternion.LookRotation(look,Vector3.up);
            }
            torso = Quaternion.LookRotation(facing,Vector3.up);
            if (belt) belt.Follow(Head,landing.y,torso);
        }

        void Update()
        {
            if (!shift || !left || !right) return;
            if (surfaceJob!=shift.ActiveJob)
            {
                surfaceJob=shift.ActiveJob;
                WorkshopToolSurface.Fleet(shift);
            }
            CheckPresence();
            if (landed && !alignedTrackedHead && headset != null && headset.isTracked.isPressed &&
                (headset.trackingState.ReadValue() & 3) == 3)
            {
                alignedTrackedHead = true;
                Align();
                GateInputs();
            }
            if (ViewingStation && Head)
            {
                // Follow real physical body turns with a natural 36-degree shoulder deadzone
                // so the tool belt never freezes across the player's front/hands after turning in real life.
                var headFlat = Vector3.ProjectOnPlane(Head.forward, Vector3.up);
                if (headFlat.sqrMagnitude > .04f)
                {
                    var headYaw = Quaternion.LookRotation(headFlat.normalized, Vector3.up);
                    if (Quaternion.Angle(torso, headYaw) > 36f)
                        torso = Quaternion.Slerp(torso, headYaw, Mathf.Min(1f, Time.unscaledDeltaTime * 6f));
                }
            }
            belt.Follow(Head,landing.y,torso);
            // World-space menu keys also move when the pause menu freezes FixedUpdate.
            Physics.SyncTransforms();
            left.Sample();
            right.Sample();
            if (Suspended) { walkSpeed=0; return; }
            if (left.MenuPressed || (Keyboard.current?.escapeKey.wasPressedThisFrame ?? false))
            { shift.TogglePause(); return; }
            if(MenuVisible && Mouse.current!=null)
            {
                var mouseRay=Head.GetComponent<Camera>().ScreenPointToRay(Mouse.current.position.ReadValue());
                if(WorkshopMenuStyle.Pick(mouseRay,out var button,out _))
                {
                    button.PointAt(Mouse.current.leftButton.isPressed);
                    if(Mouse.current.leftButton.wasPressedThisFrame) { WorkshopAtmosphere.PlayUiClick(); button.Pressed?.Invoke(); return; }
                }
            }
            if (left.PanelPressed || right.PanelPressed)
            {
                if (!shift.CloseInspect()) shift.ToggleMenu();
                return;
            }
            if (left.HelpPressed || right.HelpPressed)
            {
                if (right.HelpPressed && shift.View==WorkshopShift.Page.Receipt) { shift.ReplayReceipt(); return; }
                shift.ShowHint();
                (left.HelpPressed ? left : right).ShowButtonHint();
                return;
            }
            Vector2 axes = right.Stick;
            if (IsSeatedInCabin && !PanelOpen)
            {
                float backY = Mathf.Min(left.Tracked && !left.Gated ? left.Stick.y : 0f,
                                        right.Tracked && !right.Gated ? right.Stick.y : 0f);
                if (backY > -.32f)
                {
                    stickExitArmed = true;
                    stickExitTimer = 0f;
                }
                else if (stickExitArmed && backY < -.70f)
                {
                    stickExitTimer += Time.unscaledDeltaTime;
                    if (stickExitTimer >= .09f)
                    {
                        stickExitArmed = false;
                        stickExitTimer = 0f;
                        StickBackExitSeat?.Invoke();
                        return;
                    }
                }
            }
            bool canWalk = !IsSeatedInCabin && shift.ActiveJob && shift.View == WorkshopShift.Page.Work && shift.Station != ServiceStation.Desk;
            if (canWalk && left.Tracked && !left.Gated && !PanelOpen)
                WalkAroundCar(left.Stick);
            else walkSpeed=0;
            if (!right.Tracked || right.Gated || PanelOpen)
            { snapReady=false; return; }
            if (SmoothTurn)
            {
                float mag = Mathf.Abs(axes.x);
                if (mag > .22f && mag > Mathf.Abs(axes.y) * .9f)
                {
                    float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
                    float speed = 95f * Mathf.Pow(Mathf.InverseLerp(.22f, 1f, Mathf.Min(mag, 1f)), 1.35f);
                    RotateRig(Mathf.Sign(axes.x) * speed * dt);
                }
            }
            else
            {
                if (Mathf.Abs(axes.x) < .24f) snapReady = true;
                if (!snapReady || Mathf.Abs(axes.x) < .58f || Mathf.Abs(axes.x) < Mathf.Abs(axes.y) * 1.15f) return;
                snapReady = false;
                RotateRig(30f * Mathf.Sign(axes.x));
            }
        }

        void RotateRig(float degrees)
        {
            if (!rig || !Head || Mathf.Abs(degrees) < .0001f) return;
            Vector3 pivot = Head.position;
            rig.RotateAroundCameraUsingOriginUp(degrees);
            torso = Quaternion.AngleAxis(degrees, Vector3.up) * torso;
            WorkshopToolContact.OnRigRotated(pivot, degrees);
            if (belt) belt.Follow(Head, landing.y, torso);
            Physics.SyncTransforms();
        }

        void WalkAroundCar(Vector2 stick)
        {
            const float deadZone=.18f;
            float strength=Mathf.Min(stick.magnitude,1f);
            if (strength<=deadZone) { walkSpeed=0; return; }
            var forward=Vector3.ProjectOnPlane(Head.forward,Vector3.up);
            forward=forward.sqrMagnitude<.04f ? torso*Vector3.forward : forward.normalized;
            Vector3 side=Vector3.Cross(Vector3.up,forward);
            Vector2 axis=stick.normalized;
            float dt=Mathf.Min(.05f,Time.unscaledDeltaTime);
            float targetSpeed=1.15f*Mathf.Pow(Mathf.InverseLerp(deadZone,1f,strength),1.45f);
            // Ramp into locomotion, but respond immediately to easing or releasing the stick.
            walkSpeed=Mathf.Min(targetSpeed,walkSpeed+7.5f*dt);
            Vector3 step=(forward*axis.y+side*axis.x)*walkSpeed*dt;
            Vector3 eye=Head.position;
            Vector3 displacement=AllowedWalk(eye,step);
            if (displacement.sqrMagnitude<MinimumWalkStepSquared) return;
            rig.MoveCameraToWorldLocation(eye+displacement);
            landing+=displacement;
            torso=Quaternion.LookRotation(forward,Vector3.up);
        }

        // The sweep starts underneath the tracked head, so seated and room-scale players
        // have the same physical clearance. Tangential travel remains possible at a fender.
        Vector3 AllowedWalk(Vector3 eye,Vector3 step)
        {
            const float radius=.16f, skin=.008f;
            if (workshopFloor)
            {
                var room=workshopFloor.bounds;
                step.x=Mathf.Clamp(step.x,Mathf.Min(0,room.min.x+radius-eye.x),Mathf.Max(0,room.max.x-radius-eye.x));
                step.z=Mathf.Clamp(step.z,Mathf.Min(0,room.min.z+radius-eye.z),Mathf.Max(0,room.max.z-radius-eye.z));
            }
            var lower=new Vector3(eye.x,landing.y+.37f,eye.z);
            var upper=new Vector3(eye.x,Mathf.Max(lower.y,eye.y-.10f),eye.z);
            var moved=Vector3.zero;
            for (int pass=0;pass<2 && step.sqrMagnitude>MinimumWalkStepSquared;pass++)
            {
                var first=shift.ActiveJob as FirstSedanJob;
                var bodyAccess=!first && shift.ActiveJob ? shift.ActiveJob.GetComponent<AshfordBodyAccess>() : null;
                var feet=lower+moved;
                var head=upper+moved;
                if(first) step=first.AllowWalkEscape(feet,head,radius,step);
                else if(bodyAccess) step=bodyAccess.AllowWalkEscape(feet,head,radius,step);
                if(step.sqrMagnitude<=MinimumWalkStepSquared) break;
                // Universal overlap escape: if the player's physical head/body slightly entered ANY
                // solid collider (parts cart, workbench, lift, wall, etc.), block only deeper inward
                // travel and let the player slide along or freely back out — never freeze locomotion.
                activeWalkOverlaps.Clear();
                int overlapCount=Physics.OverlapCapsuleNonAlloc(feet,head,radius,walkOverlaps,
                    (first || bodyAccess) ? ~WorkshopToolSurface.Mask : Physics.AllLayers,QueryTriggerInteraction.Ignore);
                for (int o=0;o<overlapCount;o++)
                {
                    var col=walkOverlaps[o];
                    if (!col || col.isTrigger || col==workshopFloor) continue;
                    if (col.transform.IsChildOf(rig.transform) || col.transform.IsChildOf(shift.transform) ||
                        col.transform.IsChildOf(transform)) continue;
                    if (col.attachedRigidbody && col.attachedRigidbody.TryGetComponent<WorkshopGrab>(out _)) continue;
                    activeWalkOverlaps.Add(col);
                    Vector3 exit;
                    if (col is BoxCollider box && TryWalkEscape(box,feet,head,radius,out exit))
                    {
                        if (Vector3.Dot(step,exit)<-.000001f) step=Vector3.ProjectOnPlane(step,exit);
                    }
                    else
                    {
                        Vector3 mid=(feet+head)*.5f;
                        bool supportsClosest=!(col is MeshCollider meshCol) || meshCol.convex;
                        Vector3 closest=supportsClosest ? col.ClosestPoint(mid) : col.bounds.ClosestPoint(mid);
                        Vector3 away=Vector3.ProjectOnPlane(mid-closest,Vector3.up);
                        if (away.sqrMagnitude<1e-6f) away=Vector3.ProjectOnPlane(mid-col.bounds.center,Vector3.up);
                        if (away.sqrMagnitude>1e-6f)
                        {
                            exit=away.normalized;
                            if (Vector3.Dot(step,exit)<-.000001f) step=Vector3.ProjectOnPlane(step,exit);
                        }
                    }
                }
                if(step.sqrMagnitude<=MinimumWalkStepSquared) break;
                float length=step.magnitude;
                Vector3 direction=step/length;
                float allowed=length;
                Vector3 normal=Vector3.zero;
                void Sweep(int layers,QueryTriggerInteraction triggerMode,bool doorsOnly)
                {
                    int count=Physics.CapsuleCastNonAlloc(lower+moved,upper+moved,radius,direction,walkHits,length+skin,
                        layers,triggerMode);
                    for (int i=0;i<count;i++)
                    {
                        var hit=walkHits[i];
                        var shape=hit.collider;
                        if (!shape || shape==workshopFloor || shape.transform.IsChildOf(rig.transform) ||
                            shape.transform.IsChildOf(shift.transform) || shape.transform.IsChildOf(transform)) continue;
                        if (doorsOnly && ((first && !first.IsDoorWalkProxy(shape)) || (bodyAccess && !bodyAccess.IsDoorWalkProxy(shape)))) continue;
                        if (activeWalkOverlaps.Contains(shape)) continue;
                        // A real sidestep or a moving door can put the tracked capsule inside a
                        // proxy. The escape constraint above handles this contact, not the cast.
                        if(first && (doorsOnly || shape==first.ChassisWalkProxy) &&
                            TryWalkEscape((BoxCollider)shape,feet,head,radius,out _)) continue;
                        if(bodyAccess && (doorsOnly || shape==bodyAccess.ChassisWalkProxy) &&
                            TryWalkEscape((BoxCollider)shape,feet,head,radius,out _)) continue;
                        if (shape.attachedRigidbody && shape.attachedRigidbody.TryGetComponent<WorkshopGrab>(out _)) continue;
                        var horizontal=Vector3.ProjectOnPlane(hit.normal,Vector3.up).normalized;
                        if (horizontal.sqrMagnitude<.01f || Vector3.Dot(horizontal,direction)>-.001f) continue;
                        float safeDistance=Mathf.Max(0,hit.distance-skin);
                        if (safeDistance>=allowed) continue;
                        allowed=safeDistance;
                        normal=horizontal;
                    }
                }
                // Detailed wash/tool meshes must not trap walking; the chassis and
                // swinging door proxies define player clearance independently.
                Sweep((first || bodyAccess) ? ~WorkshopToolSurface.Mask : Physics.AllLayers,QueryTriggerInteraction.Ignore,false);
                if(first || bodyAccess) Sweep(1<<WorkshopToolSurface.Layer,QueryTriggerInteraction.Collide,true);
                moved+=direction*allowed;
                if (normal==Vector3.zero) break;
                step=Vector3.ProjectOnPlane(direction*(length-allowed),normal);
            }
            return moved;
        }

        // The chassis and hinged door proxies are upright boxes. Limit only horizontal
        // input into an existing overlap: no forced displacement of the tracked camera.
        internal static bool TryWalkEscape(BoxCollider shape,Vector3 lower,Vector3 upper,float radius,out Vector3 exit)
        {
            exit=Vector3.zero;
            if(!shape || !shape.enabled || !shape.gameObject.activeInHierarchy) return false;
            var bounds=shape.bounds;
            float verticalGap=Mathf.Max(lower.y-bounds.max.y,bounds.min.y-upper.y,0);
            if(verticalGap>=radius) return false;
            var basis=shape.transform;
            var offset=lower-basis.TransformPoint(shape.center);
            var scale=basis.lossyScale;
            var half=shape.size*.5f;
            float x=Vector3.Dot(offset,basis.right), z=Vector3.Dot(offset,basis.forward);
            float width=Mathf.Abs(half.x*scale.x), length=Mathf.Abs(half.z*scale.z);
            float dx=x-Mathf.Clamp(x,-width,width), dz=z-Mathf.Clamp(z,-length,length);
            float separation=dx*dx+dz*dz+verticalGap*verticalGap;
            if(separation>=radius*radius) return false;
            if(dx*dx+dz*dz>1e-8f)
                exit=(basis.right*dx+basis.forward*dz).normalized;
            else
                exit=width-Mathf.Abs(x)<=length-Mathf.Abs(z) ? basis.right*Mathf.Sign(x) : basis.forward*Mathf.Sign(z);
            return true;
        }

        void CheckPresence()
        {
            var current = InputSystem.GetDevice<XRHMD>();
            if (headset != current)
            {
                headset = current;
                presence = current?.TryGetChildControl<ButtonControl>("userPresence");
            }
            // OpenXR runtimes without a presence control report removal via XR subsystem focus / tracking.
            bool off = alignedTrackedHead && (current == null || !current.isTracked.isPressed || (presence != null && !presence.isPressed));
            var physical = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
            if (alignedTrackedHead && physical.TryGetFeatureValue(UnityEngine.XR.CommonUsages.userPresence,out bool worn))
                off |= !worn;
            if (headsetOff == off) return;
            headsetOff = off;
            SystemTransition();
        }

        void OnApplicationFocus(bool value)
        {
            if (focused == value) return;
            focused = value;
            SystemTransition();
        }

        void DisplayFocus(bool value)
        {
            if (displayFocused == value) return;
            displayFocused = value;
            SystemTransition();
        }

        void OnApplicationPause(bool value)
        {
            if (appPaused == value) return;
            appPaused = value;
            SystemTransition();
        }

        void SystemTransition()
        {
            if (shift && (!focused || !displayFocused || appPaused || headsetOff) && !shift.Paused) shift.TogglePause();
            GateInputs();
        }

        public void GateInputs()
        {
            TrackingEpoch++;
            snapReady = false;
            walkSpeed=0;
            if (left) left.Gate();
            if (right) right.Gate();
        }

        internal void TrackingChanged() => TrackingEpoch++;
        public bool HandOperational(Transform hand)
        {
            if (!hand || !shift || shift.Paused || PanelOpen || Suspended) return false;
            var interactor = hand.GetComponentInParent<WorkshopHandInteractor>();
            return interactor && interactor.Tracked && !interactor.Gated;
        }

        internal bool Accepts(IXRInteractable candidate)
        {
            if (!(candidate is Behaviour behaviour) || !behaviour.isActiveAndEnabled) return false;
            if (PanelOpen) return candidate is WorkshopPushButton && shift.IsPanelControl(candidate.transform);
            // At the holster the handle is the only target. Reverse a held tool with the free index finger.
            if (IsToolSwitch(candidate) && !RatchetHeld) return false;
            return candidate is XRSimpleInteractable || candidate is XRGrabInteractable;
        }

        internal bool IsBeltTool(IXRSelectInteractable target) => belt && belt.IsTool(target);
        internal bool IsToolSwitch(IXRInteractable target) => belt && belt.IsSwitch(target);
        public void RecallTools() { WorkshopGrab.RecallAllDropped(); if (belt) belt.Recall(); }
        public void CueRatchet() { if (belt) belt.CueRatchet(); }
        public void ResetTools() { WorkshopGrab.RecallAllDropped(); if (belt) belt.ResetTools(); GateInputs(); }

        internal float FloorHeight => workshopFloor ? workshopFloor.bounds.max.y : landing.y;

        internal bool TryKeepDroppedToolSafe(Vector3 position, out Vector3 safePos)
        {
            safePos = position;
            bool corrected = false;
            float minY = FloorHeight + .028f;
            if (safePos.y < minY)
            {
                safePos.y = minY;
                corrected = true;
            }
            if (workshopFloor)
            {
                var room = workshopFloor.bounds;
                float cx = Mathf.Clamp(safePos.x, room.min.x + .25f, room.max.x - .25f);
                float cz = Mathf.Clamp(safePos.z, room.min.z + .25f, room.max.z - .25f);
                if (cx != safePos.x || cz != safePos.z)
                {
                    safePos.x = cx;
                    safePos.z = cz;
                    corrected = true;
                }
            }
            var carBox = (shift && shift.ActiveJob is FirstSedanJob first && first.ChassisWalkProxy)
                ? first.ChassisWalkProxy
                : sedanFootprint;
            if (carBox && carBox.enabled && carBox.gameObject.activeInHierarchy)
            {
                var b = carBox.bounds;
                // Only eject if a dropped tool rolled underneath or inside the lower car body where the player cannot reach.
                if (safePos.x > b.min.x + .06f && safePos.x < b.max.x - .06f &&
                    safePos.z > b.min.z + .06f && safePos.z < b.max.z - .06f &&
                    safePos.y < b.min.y + .55f)
                {
                    float dLeft = Mathf.Abs(safePos.x - b.min.x);
                    float dRight = Mathf.Abs(b.max.x - safePos.x);
                    float dFront = Mathf.Abs(b.max.z - safePos.z);
                    float dBack = Mathf.Abs(safePos.z - b.min.z);
                    float minD = Mathf.Min(Mathf.Min(dLeft, dRight), Mathf.Min(dFront, dBack));
                    if (minD == dLeft) safePos.x = b.min.x - .22f;
                    else if (minD == dRight) safePos.x = b.max.x + .22f;
                    else if (minD == dFront) safePos.z = b.max.z + .22f;
                    else safePos.z = b.min.z - .22f;
                    safePos.y = Mathf.Max(safePos.y, FloorHeight + .14f);
                    corrected = true;
                }
            }
            return corrected;
        }

        internal Vector3 WaistPosition(float height)
        {
            // Follow the player's actual head XZ across all 3 vehicles so room-scale steps
            // never leave the tool belt stranded beside the cart or lift; FitPocket keeps it clear of benches/cars.
            return new Vector3(Head.position.x,height,Head.position.z);
        }

        readonly RaycastHit[] pocketHits=new RaycastHit[48];
        readonly Collider[] pocketContacts=new Collider[48];
        // Encloses the webbing below the grip and the socket of the upright stowed ratchet.
        static readonly Vector3 PocketHalfSize=new Vector3(.044f,.135f,.086f);
        internal Vector3 FitPocket(Vector3 desired)
        {
            desired=FitFenderPocket(desired);
            Vector3 forward=torso*Vector3.forward;
            Vector3 centerOffset=Vector3.up*.05f+forward*.018f;
            Vector3 center=desired+centerOffset;
            const float run=.42f;
            Vector3 from=center-forward*run;
            bool backfaces=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            try
            {
                int n=Physics.BoxCastNonAlloc(from,PocketHalfSize,forward,pocketHits,torso,run,
                    WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide);
                float clearance=run;
                for(int i=0;i<n;i++)
                {
                    var hit=pocketHits[i];
                    if(WorkshopToolSurface.Contains(hit.collider) && hit.distance>.0001f)
                        clearance=Mathf.Min(clearance,Mathf.Max(0,hit.distance-.004f));
                }
                Vector3 safe=desired-forward*(run-clearance);
                // A cast can start inside a surface when the hood or the lift has moved.
                for(int i=0;i<=8;i++)
                {
                    Vector3 candidate=safe-forward*(.05f*i);
                    int count=Physics.OverlapBoxNonAlloc(candidate+centerOffset,PocketHalfSize,pocketContacts,
                        torso,WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide);
                    bool blocked=false;
                    for(int j=0;j<count;j++) if(WorkshopToolSurface.Contains(pocketContacts[j])) { blocked=true; break; }
                    if(!blocked) return candidate;
                }
                return safe;
            }
            finally { Physics.queriesHitBackfaces=backfaces; }
        }

        Vector3 FitFenderPocket(Vector3 pocket)
        {
            if (shift.ActiveJob is FirstSedanJob || !sedanFootprint || !shift.Sedan.gameObject.activeInHierarchy || shift.Station!=ServiceStation.Hood ||
                Mathf.Abs(facing.x)<.65f) return pocket;
            var bounds=sedanFootprint.bounds;
            bool rightSide=landing.x>bounds.center.x;
            // A high or front-mounted holster must still clear the sheet metal. Only the pocket moves.
            float safeX=rightSide ? bounds.max.x+.078f : bounds.min.x-.078f;
            pocket.x=rightSide ? Mathf.Max(pocket.x,safeX) : Mathf.Min(pocket.x,safeX);
            return pocket;
        }

        /// <summary>A pair of Touch controllers, centered on a unit-scale anchor, facing its local -Z.</summary>
        public void ShowControllerGuide(Transform parent,bool innerFace)
        {
            if (!parent) { HideControllerGuide(); return; }
            if (!guide)
            {
                guide = WorkshopProps.Node(parent,"Quest Touch control guide",Vector3.zero).transform;
                guideLeft = WorkshopControllerGuide.BuildHand(guide,true,true);
                guideRight = WorkshopControllerGuide.BuildHand(guide,false,true);
            }
            if (guide.parent != parent) guide.SetParent(parent,false);
            guide.localPosition = Vector3.zero;
            guide.localRotation = Quaternion.identity;
            guideLeft.localPosition = new Vector3(-.040f,0,0);
            guideRight.localPosition = new Vector3(.040f,0,0);
            float yaw = innerFace ? 70 : 4;
            guideLeft.localRotation = Quaternion.Euler(-5,yaw,0);
            guideRight.localRotation = Quaternion.Euler(-5,-yaw,0);
            WorkshopMenuStyle.MarkLayer(guide);
            guide.gameObject.SetActive(true);
        }

        public void HideControllerGuide() { if (guide) guide.gameObject.SetActive(false); }

        public void Pulse(Transform at,float amplitude,float seconds)
        {
            if (!Haptics || !at || !right || !left) return;
            var hand = at.GetComponentInParent<WorkshopHandInteractor>();
            if (!hand)
            {
                float l = left.Tracked ? Vector3.SqrMagnitude(left.transform.position-at.position) : float.MaxValue;
                float r = right.Tracked ? Vector3.SqrMagnitude(right.transform.position-at.position) : float.MaxValue;
                hand = l < r ? left : right;
            }
            hand.Pulse(amplitude,seconds);
        }

        void OnDestroy()
        {
            foreach (var display in displays) display.displayFocusChanged -= DisplayFocus;
            if (left) Destroy(left.gameObject);
            if (right) Destroy(right.gameObject);
            if (curtain) Destroy(curtain);
            if (fade) Destroy(fade);
            if (guide) Destroy(guide.gameObject);
        }
    }
}
